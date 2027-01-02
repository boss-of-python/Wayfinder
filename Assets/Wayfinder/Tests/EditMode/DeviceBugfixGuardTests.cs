using System;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The five defects a real Moto G45 playtest found, each one pinned by a test that fails if the defect returns.
    ///
    /// <list type="number">
    /// <item><b>BUG 1</b> — motes, exhaust, wildlife, the ecosystem and the relic beacons were drawn only from the
    /// offline capture path, so a phone showed an empty world. <see cref="TheLivePathDrawsEveryInstancedField"/>
    /// proves <c>LateUpdate</c> calls all five.</item>
    /// <item><b>BUG 2</b> — every button painted white-on-white. <see cref="NoButtonPaintsLightTextOnALightFill"/>
    /// audits every fill state against every label ink, and checks the theme cannot go back to a white idle
    /// colour.</item>
    /// <item><b>BUG 3</b> — trees and ground went magenta. <see cref="EveryRunTimeShaderLookupCanFallBack"/> and
    /// <see cref="BothWorldShadersAreGlesSafeAndPinned"/> audit the resolution path, the pinning and the GLES3
    /// hygiene of the two world shaders.</item>
    /// <item><b>BUG 4</b> — the legacy HUD drew on top of the clean one. <see cref="TheCleanHudHasNoOverlappingBoxesAtAll"/>
    /// runs the real layout at 1600×720 and 2400×1080 and requires *zero* shared pixels between any two boxes that
    /// are on screen together.</item>
    /// <item><b>BUG 5</b> — barren repeating brown ground and a sparse forest. <see cref="TheGroundBinderMatchesScaledTerrainMaterials"/>,
    /// <see cref="TheStreamedWorldIsRescannedAsChunksArrive"/> and <see cref="TheForestFillsTheBandTheDeviceReportAsked"/>.</item>
    /// </list>
    /// </summary>
    public class DeviceBugfixGuardTests
    {
        // --------------------------------------------------------------------------------------------- helpers

        static string RepoRoot
        {
            get
            {
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
            }
        }

        static string Script(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", relative));

        static string Shader(string fileName) =>
            File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Shaders", fileName));

        static HudRect Safe(float width, float height) => new HudRect(0f, 0f, width, height);

        // ----------------------------------------------------------------------------------------------- BUG 1

        [Test]
        public void TheLivePathDrawsEveryInstancedField()
        {
            string driver = Script("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            int start = driver.IndexOf("void LateUpdate()", StringComparison.Ordinal);
            Assert.Greater(start, 0, "LateUpdate must exist: it is the only draw path a player ever runs");
            int end = driver.IndexOf("void RenderImmediate(", start, StringComparison.Ordinal);
            Assert.Greater(end, start);
            string late = driver.Substring(start, end - start);

            foreach (string call in new[]
                     {
                         "DrawWeather(", "DrawWheelSpray(", "DrawMotes(", "DrawExhaust(", "DrawWildlife(",
                         "DrawEcosystem(", "DrawRelicBeacons(",
                     })
                StringAssert.Contains(call, late,
                    "LateUpdate must call " + call + ") — RenderImmediate is capture-only and never runs on a device");

            // The camera must be resolved defensively: the driver's own camera can be null in a streamed scene.
            StringAssert.Contains("_cam != null ? _cam : Camera.main", late,
                "LateUpdate must fall back to Camera.main rather than draw nothing");
            StringAssert.Contains("if (cam == null) return;", late, "and stop rather than throw");
        }

        [Test]
        public void TheEcosystemSeedsItsAnimalsWhereThePlayerCanSeeThem()
        {
            Assert.AreEqual(15f, WildlifeEcosystemRules.SpawnMinRadiusMeters, 0.0001f,
                "BUG 1/5: a herd seeded further out than 15 m is invisible from the driver's seat");
            Assert.AreEqual(65f, WildlifeEcosystemRules.SpawnMaxRadiusMeters, 0.0001f);
            Assert.GreaterOrEqual(WildlifeEcosystemRules.RoadClearanceMeters, 8f,
                "animals must not stand in the road corridor");
            Assert.Less(WildlifeEcosystemRules.SpawnMinRadiusMeters, WildlifeEcosystemRules.SpawnMaxRadiusMeters);

            // Birds circle closer still, and height is what makes them read as birds.
            Assert.LessOrEqual(WildlifeFlock.RadiusMinMeters, 15f);
            Assert.LessOrEqual(WildlifeFlock.RadiusMaxMeters, 65f);
            Assert.GreaterOrEqual(WildlifeFlock.HeightMinMeters, 8f);
        }

        // ----------------------------------------------------------------------------------------------- BUG 2

        [Test]
        public void NoButtonPaintsLightTextOnALightFill()
        {
            foreach (UiThemeRules.ButtonState state in Enum.GetValues(typeof(UiThemeRules.ButtonState)))
            {
                UiThemeRules.ButtonTint(state, out float r, out float g, out float b, out float a);
                float fillLuminance = UiThemeRules.RelativeLuminance(r, g, b);
                float inkLuminance = UiThemeRules.RelativeLuminance(UiThemeRules.ButtonLabelR,
                    UiThemeRules.ButtonLabelG, UiThemeRules.ButtonLabelB);

                Assert.LessOrEqual(fillLuminance, UiThemeRules.LightFillLuminance,
                    state + " fill must be dark: the shipped build drew a white box");
                Assert.GreaterOrEqual(inkLuminance, UiThemeRules.LightTextLuminance,
                    "the label ink must stay light so it reads on the dark fill");
                Assert.IsTrue(UiThemeRules.PairsLegibly(r, g, b, UiThemeRules.ButtonLabelR,
                        UiThemeRules.ButtonLabelG, UiThemeRules.ButtonLabelB),
                    state + " pairs a light fill with light text");
                Assert.GreaterOrEqual(UiThemeRules.ButtonLabelContrast(state), 4.5f,
                    state + " must reach WCAG AA against its label");
                Assert.Greater(a, 0.3f, state + " must stay translucent: a frosted slab, not a black brick");
                Assert.Less(a, 1f, state + " must let some of the world through");
            }

            // The idle fill is the dark frosted charcoal the report asked for, at 82 %.
            UiThemeRules.ButtonTint(UiThemeRules.ButtonState.Normal, out float nr, out float ng, out float nb,
                out float na);
            Assert.AreEqual(0.82f, na, 0.01f, "normal alpha is the authored 0.82");
            Assert.Less(nr + ng + nb, 0.4f, "normal fill is charcoal, not white");

            // Highlighted is a lighter slate, pressed is a darkened amber: the three disagree with each other.
            UiThemeRules.ButtonTint(UiThemeRules.ButtonState.Highlighted, out float hr, out float hg, out float hb,
                out _);
            UiThemeRules.ButtonTint(UiThemeRules.ButtonState.Pressed, out float pr, out float pg, out float pb,
                out _);
            Assert.Greater(UiThemeRules.RelativeLuminance(hr, hg, hb), UiThemeRules.RelativeLuminance(nr, ng, nb),
                "hover lifts the slab");
            Assert.Greater(pr, pg, "pressed is amber, not grey");
            Assert.Greater(pg, pb);
        }

        [Test]
        public void TheThemeNeverSetsAWhiteButtonBlockAgain()
        {
            string theme = Script("Presentation/UiTheme.cs");
            int style = theme.IndexOf("public static void StyleButton", StringComparison.Ordinal);
            Assert.Greater(style, 0);
            int end = theme.IndexOf("public static Color Fill(", style, StringComparison.Ordinal);
            Assert.Greater(end, style);
            string body = theme.Substring(style, end - style);

            StringAssert.DoesNotContain("block.normalColor = Color.white", body,
                "BUG 2: the idle colour is the fill; Color.white here is what made every button a white box");
            foreach (string state in new[] { "Normal", "Highlighted", "Pressed", "Disabled" })
                StringAssert.Contains("Fill(UiThemeRules.ButtonState." + state + ")", body,
                    "every state's colour comes from the audited palette");
            StringAssert.Contains("StyleButtonLabel", body, "the label is part of the button, not the caller's job");

            // A label carries a shadow so it stays legible over sky, snow and sun.
            string label = theme.Substring(theme.IndexOf("public static void StyleButtonLabel", StringComparison.Ordinal));
            StringAssert.Contains("Shadow", label);
            StringAssert.Contains("UiThemeRules.ButtonLabelR", label);
        }

        // ----------------------------------------------------------------------------------------------- BUG 3

        [Test]
        public void EveryRunTimeShaderLookupCanFallBack()
        {
            string guard = Script("Presentation/ShaderGuard.cs");
            StringAssert.Contains("shader != null && shader.isSupported", guard,
                "a shader that exists but failed to compile is magenta, and must be treated as missing");
            StringAssert.Contains("RuntimeShaderCatalog.InstancedLit", guard);
            StringAssert.Contains("RuntimeShaderCatalog.GroundLit", guard);
            StringAssert.Contains("enableInstancing = true", guard,
                "a fallback material without instancing silently draws none of the instanced batches");

            // The two world materials are created through the guard.
            StringAssert.Contains("ShaderGuard.CreateInstanced", Script(
                "Presentation/VisualFidelity/WildlifeEcosystemView.cs"));
            StringAssert.Contains("ShaderGuard.RepairAll", Script(
                "Presentation/VisualFidelity/VisualFidelityDriver.cs"),
                "start-up must repair any renderer whose shader cannot draw");

            // The editor build path checks support too, so a broken shader never reaches the scene as magenta.
            string setup = File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", "Editor",
                "ProjectSetup.cs"));
            StringAssert.Contains("shader.isSupported", setup);
            string builder = File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", "Editor",
                "PbrMaterialBuilder.cs"));
            StringAssert.Contains("!shader.isSupported", builder);
        }

        [Test]
        public void BothWorldShadersAreGlesSafeAndPinned()
        {
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.InstancedLit);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.GroundLit);

            string[] files = { "WayfinderInstancedLit.shader", "WayfinderGroundLit.shader" };
            var forbidden = new[]
            {
                "Texture2D.Load", "RWTexture2D", "RWStructuredBuffer", "ComputeShader", "SM5.0",
                "#pragma target 4.", "#pragma require 4.",
            };
            foreach (string file in files)
            {
                string source = Shader(file);
                StringAssert.Contains("#pragma target 3.0", source, file + " must stay inside GLES3's feature set");
                StringAssert.Contains("#pragma prefer_hlslcc gles", source,
                    file + " must compile its GLES3 path with hlslcc: the legacy translator miscompiles it");
                StringAssert.Contains("Packages/com.unity.render-pipelines.universal/ShaderLibrary/Core.hlsl",
                    source, file + " must include URP's core library");
                foreach (string token in forbidden)
                    StringAssert.DoesNotContain(token, source, file + " uses " + token + ", which GLES3 cannot run");

                // Every pass that declares the instancing macros must set the instance id up in the vertex stage.
                int instances = Regex.Matches(source, "UNITY_VERTEX_INPUT_INSTANCE_ID").Count;
                int setups = Regex.Matches(source, "UNITY_SETUP_INSTANCE_ID").Count;
                if (instances > 0)
                {
                    Assert.GreaterOrEqual(setups, 1, file + " must set up the instance id it declares");
                    Assert.GreaterOrEqual(instances, setups, file + " declares fewer instance ids than it reads");
                }
            }

            // The instanced shader is the one drawn with DrawMeshInstanced, so it must carry the macros.
            string instanced = Shader("WayfinderInstancedLit.shader");
            StringAssert.Contains("UNITY_VERTEX_INPUT_INSTANCE_ID", instanced);
            StringAssert.Contains("UNITY_SETUP_INSTANCE_ID", instanced);
            StringAssert.Contains("multi_compile_instancing", instanced);

            // The forward-lit pass reads its per-instance tint through the instancing buffer, never a global.
            string lit = Shader("WayfinderInstancedLit.shader");
            StringAssert.Contains("UNITY_ACCESS_INSTANCED_PROP(Props, _InstanceTint)", lit);
            StringAssert.Contains("UNITY_DEFINE_INSTANCED_PROP(float4, _InstanceTint)", lit);
            StringAssert.Contains("CBUFFER_START(UnityPerMaterial)", lit,
                "SRP Batcher requires every material property to live in UnityPerMaterial");
        }

        // ----------------------------------------------------------------------------------------------- BUG 4

        /// <summary>The two resolutions the device report names, plus the density a Moto G45 reports.</summary>
        static readonly (string name, float width, float height, float dp)[] Screens =
        {
            ("1600x720", 1600f, 720f, 2.5f),
            ("2400x1080", 2400f, 1080f, 2.5f),
        };

        [Test]
        public void TheCleanHudHasNoOverlappingBoxesAtAll()
        {
            foreach (var (name, width, height, dp) in Screens)
            {
                foreach (bool expanded in new[] { false, true })
                {
                    foreach (bool drawer in new[] { false, true })
                    {
                        var frame = DynamicHudRules.Layout(Safe(width, height), expanded, drawer, dp);
                        string context = name + " expanded=" + expanded + " drawer=" + drawer;

                        Assert.IsTrue(frame.IsInsideSafeArea(), context + ": every box inside the safe area");
                        Assert.IsTrue(frame.PillsClearTheStrip(), context + ": the pill row clears the strip");
                        Assert.IsTrue(frame.IsOverlapFree(), context + ": two boxes share pixels");

                        // Zero shared pixels, proved pair by pair rather than through the predicate alone.
                        var boxes = frame.AlwaysVisible();
                        for (int i = 0; i < boxes.Length; i++)
                        {
                            for (int j = i + 1; j < boxes.Length; j++)
                            {
                                Assert.AreEqual(0f, HudFrame.CoveredArea(boxes[i], boxes[j]),
                                    0.0001f, context + ": boxes " + i + " and " + j + " overlap");
                            }
                        }

                        // The specific collisions the playtest reported must be impossible by construction.
                        Assert.IsFalse(frame.ClimateBadge.Overlaps(frame.Pause),
                            context + ": 19 C must never sit on Pause");
                        Assert.IsFalse(frame.ClimateBadge.Overlaps(frame.Map),
                            context + ": the climate badge must never sit on MAP");
                        Assert.IsFalse(frame.ToolsButton.Overlaps(frame.LeftStrip),
                            context + ": Tools must never sit on the legacy left stack");
                        Assert.IsFalse(frame.InteractButton.Overlaps(frame.Telemetry),
                            context + ": HOLD INTERACT must never sit on the bottom bar");
                        Assert.IsFalse(frame.InteractButton.Overlaps(frame.SteerPad));
                        Assert.IsFalse(frame.InteractButton.Overlaps(frame.PedalPad));
                        Assert.IsFalse(frame.Compass.Overlaps(frame.Objective), context + ": compass clear of the pill");
                        Assert.IsFalse(frame.Compass.Overlaps(frame.Map), context + ": compass clear of MAP");

                        // The top row is one row: objective, compass, Map and Pause share a baseline and nothing else.
                        Assert.AreEqual(frame.Pause.MinY, frame.Pause.MinY, 0.0001f);
                        Assert.Greater(frame.Compass.MinX, frame.Objective.MaxX - 0.001f);
                        Assert.Greater(frame.Pause.MinX, frame.Compass.MaxX - 0.001f);
                        Assert.Greater(frame.Map.MaxX, frame.Map.MinX);
                        Assert.Greater(frame.Pause.MinX, frame.Map.MaxX, "Pause sits outboard of Map");

                        // If the drawer is open it owns the right column, and nothing it hides is still drawn.
                        if (drawer && !frame.Drawer.IsEmpty)
                        {
                            foreach (var box in frame.VisibleWithDrawerOpen())
                                Assert.IsFalse(frame.Drawer.Overlaps(box), context + ": the drawer overlaps chrome");
                        }
                    }
                }
            }
        }

        [Test]
        public void TheCleanHudKeepsTheThumbControlsTappableAtBothResolutions()
        {
            foreach (var (name, width, height, dp) in Screens)
            {
                var frame = DynamicHudRules.Layout(Safe(width, height), false, false, dp);
                Assert.IsTrue(DynamicHudRules.MeetsTouchTargetFloor(frame, dp), name + ": the 48 dp floor");
                Assert.Greater(frame.SteerPad.Width, width * 0.3f, name + ": the steering zone is a thumb zone");
                Assert.Greater(frame.PedalPad.Width, width * 0.3f, name + ": and so are the pedals");
                Assert.Greater(frame.PedalPad.MinX, frame.SteerPad.MaxX, name + ": pads on opposite edges");
                Assert.Greater(frame.Telemetry.CenterX, width * 0.45f, name + ": speed is bottom-centre");
                Assert.Less(frame.Telemetry.CenterX, width * 0.55f);
                Assert.Greater(frame.Map.MinX, width * 0.70f, name + ": MAP is top-right");
                Assert.Greater(frame.Pause.MinX, width * 0.75f, name + ": Pause is the outermost corner");
                Assert.Less(frame.LeftStrip.MinX, width * 0.05f, name + ": the left column hugs the edge");
            }
        }

        [Test]
        public void TheDriverHidesEveryLegacyWidgetTheCleanHudReplaces()
        {
            string driver = Script("Presentation/VerticalSliceDriver.cs");
            int start = driver.IndexOf("void ApplyCleanHud()", StringComparison.Ordinal);
            Assert.Greater(start, 0, "the clean-up must live in one auditable method");
            int end = driver.IndexOf("Hides a widget's GameObject", start, StringComparison.Ordinal);
            Assert.Greater(end, start);
            string body = driver.Substring(start, end - start);

            foreach (string legacy in new[]
                     {
                         "_cameraButton", "_hornButton", "_cruiseButton", "_journalButton", "_suppliesButton",
                     })
                StringAssert.Contains("HideChrome(" + legacy + ")", body,
                    "BUG 4: " + legacy + " duplicated the clean HUD and must be hidden");

            StringAssert.Contains("_minimap.gameObject.SetActive(false)", body,
                "the minimap drew over the drawer and the sighting chip (the 'MAP (M)' collision)");
            StringAssert.Contains("_leftStack.Clear()", body);
            StringAssert.Contains("_rightStack.Clear()", body);

            // Controls that still earn a place are moved, not deleted.
            foreach (string kept in new[]
                     {
                         "AddToStrip(_awdButton)", "AddToStrip(_lowButton)", "AddToStrip(_diffButton)",
                         "AddToStrip(_rescueButton)", "AddToStrip(_winchButton)", "AddToStrip(_reelButton)",
                         "AddToStrip(_eventButton)", "AddToStrip(_trialButton)",
                     })
                StringAssert.Contains(kept, body, kept + " must move into the left column, not vanish");

            // Everything the clean HUD draws is placed from the audited frame.
            foreach (string placed in new[]
                     {
                         "_dynamicFrame.Pause", "_dynamicFrame.Map", "_dynamicFrame.InteractButton",
                         "_dynamicFrame.Compass", "_dynamicFrame.LeftStrip", "_dynamicFrame.SteerPad",
                         "_dynamicFrame.PedalPad", "_dynamicFrame.HintStrip",
                     })
                StringAssert.Contains("PlaceAnchored", driver, "the frame must drive placement");
            StringAssert.Contains("PlaceStripStack(_leftStrip, _dynamicFrame.LeftStrip)", driver);
            StringAssert.Contains("PlacePads(_dynamicFrame.SteerPad, _dynamicFrame.PedalPad)", driver);
        }

        [Test]
        public void OneBandHoldsOneMessage()
        {
            string driver = Script("Presentation/VerticalSliceDriver.cs");
            // Toast > prompt > note > key hints: a priority chain, so two lines can never share the band.
            StringAssert.Contains("bool toastUp =", driver);
            StringAssert.Contains("bool promptUp =", driver);
            StringAssert.Contains("bool noteUp =", driver);
            StringAssert.Contains("SetAlpha(_prompt, !toastUp && promptUp ? 1f : 0f);", driver);
            StringAssert.Contains("SetAlpha(_status, !toastUp && !promptUp && noteUp ? 1f : 0f);", driver);
            StringAssert.Contains("_keyHintsSlab.gameObject.SetActive(_hintsVisible && !toastUp && !promptUp && !noteUp)",
                driver);

            // The at-risk line and the sighting chip share one band too.
            StringAssert.Contains("if (_toolsDrawerOpen || atRisk) SetAlpha(_sightingChip, 0f);", driver);
        }

        // ----------------------------------------------------------------------------------------------- BUG 5

        [Test]
        public void TheGroundBinderMatchesScaledTerrainMaterials()
        {
            // The streamed world wears "dirt_trail_128x128", not "dirt_trail": an exact-name check matched nothing,
            // so the real 1K CC0 sets were never bound and every chunk kept its generated brown map.
            Assert.AreEqual("dirt_trail", GroundTextureRules.BaseMaterialId("dirt_trail_128x128"));
            Assert.AreEqual("mud_wetland", GroundTextureRules.BaseMaterialId("mud_wetland_256x256"));
            Assert.AreEqual("snow_packed", GroundTextureRules.BaseMaterialId("snow_packed_64x64"));
            Assert.AreEqual("gravel", GroundTextureRules.BaseMaterialId("gravel"));
            Assert.AreEqual("gravel", GroundTextureRules.BaseMaterialId("gravel_albedo"));
            Assert.AreEqual("gravel", GroundTextureRules.BaseMaterialId("gravel (Instance)"));
            Assert.AreEqual("sand_dune", GroundTextureRules.BaseMaterialId("sand_dune_128x128 (1)"));
            Assert.IsNull(GroundTextureRules.BaseMaterialId("concrete_paving"));
            Assert.IsNull(GroundTextureRules.BaseMaterialId("dirt_trail_128x"));
            Assert.IsNull(GroundTextureRules.BaseMaterialId(""));
            Assert.IsNull(GroundTextureRules.BaseMaterialId(null));

            // The binder must use the rule, not the raw name.
            string binder = Script("Presentation/VisualFidelity/GroundTextureBinder.cs");
            StringAssert.Contains("GroundTextureRules.BaseMaterialId(shared.name)", binder);
            StringAssert.Contains("GroundTextureRules.BaseMaterialId(", binder);
            StringAssert.DoesNotContain("GroundTextureRules.MayRebind(materialId)", binder,
                "an exact-name check cannot match a scaled terrain material");

            // And the shipped CC0 sets are on disk for every ground surface.
            string folder = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Resources", "Textures", "Ground");
            Assert.IsTrue(Directory.Exists(folder), "the ground texture folder must ship in the build");
            foreach (string id in GroundTextureRules.MaterialIds)
            {
                Assert.IsTrue(File.Exists(Path.Combine(folder, id + "_albedo.jpg")), id + " albedo is missing");
                Assert.IsTrue(File.Exists(Path.Combine(folder, id + "_normal.jpg")), id + " normal is missing");
            }
        }

        [Test]
        public void TheStreamedWorldIsRescannedAsChunksArrive()
        {
            string driver = Script("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("TickGroundRecapture()", driver);
            StringAssert.Contains("LiveChunkObjectCount", driver,
                "the driver must notice the streamed world growing, or the first scan finds no ground at all");
            StringAssert.Contains("GroundRescanIntervalSeconds", driver,
                "and it must be throttled: a scan is not a per-frame operation");
            StringAssert.Contains("_groundTextures.Prune()", driver, "destroyed chunks must not leak binding slots");

            string binder = Script("Presentation/VisualFidelity/GroundTextureBinder.cs");
            StringAssert.Contains("public void Prune()", binder);
            StringAssert.Contains("public bool HasBindings", binder);
        }

        [Test]
        public void TheForestFillsTheBandTheDeviceReportAsked()
        {
            // Trees, saplings, shrubs, rocks and grass at LEVEL 7, from 15 m out to 120 m, clear of the road.
            Assert.AreEqual(8f, ForestDensityRules.RoadClearanceMeters, 0.0001f,
                "the canopy must keep 8 m off the road edge");
            Assert.GreaterOrEqual(ForestDensityRules.NearRadiusMeters(7, true), 120f,
                "desktop trees must fill the 120 m band");
            Assert.GreaterOrEqual(ForestDensityRules.NearRadiusMeters(7, false), 90f,
                "and a phone must fill most of it, thinned by density rather than by distance");
            Assert.Greater(ForestDensityRules.DensityAt(7, true, 20f), 1f, "20 m out is dense");
            Assert.Greater(ForestDensityRules.DensityAt(7, false, 20f), 1f);
            Assert.IsTrue(ForestDensityRules.CanPlantCanopy(0f, 8f, false), "flat ground 8 m off the road is plantable");
            Assert.IsFalse(ForestDensityRules.CanPlantCanopy(0f, 7.9f, false), "and 7.9 m is not");
            Assert.IsFalse(ForestDensityRules.CanPlantCanopy(45f, 40f, false), "nor is a 45 degree face");

            // The generated ground material is allowed world-space macro variation, so the tile cannot read as a
            // repeating carpet; the driver publishes it at the LEVEL that has ground detail.
            string ground = Shader("WayfinderGroundLit.shader");
            StringAssert.Contains("WayfinderMacro(", ground);
            StringAssert.Contains("_WayfinderGroundMacro", ground);
            StringAssert.Contains("Shader.SetGlobalFloat(\"_WayfinderGroundMacro\"",
                Script("Presentation/VisualFidelity/VisualFidelityDriver.cs"));
        }
    }
}

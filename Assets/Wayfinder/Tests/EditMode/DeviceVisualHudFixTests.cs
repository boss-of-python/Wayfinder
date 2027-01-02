using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The six device defects in the final Moto G45 report, each pinned by a test that fails if the defect returns.
    ///
    /// <list type="number">
    /// <item><b>FIX 1</b> — animals and birds invisible: the herd is planted on the real (raycast) ground, and the
    /// opening herd and flock are placed where the camera can actually see them.</item>
    /// <item><b>FIX 2</b> — Photo Mode opened the pause menu: it has its own screen now, and its strings exist in
    /// both languages.</item>
    /// <item><b>FIX 3</b> — magenta trees on Android: every lit surface resolves to stock URP Lit on a device.</item>
    /// <item><b>FIX 4</b> — white cones and black tail quads: cones are night-only and never opaque; lamp quads are
    /// translucent and hidden when dark.</item>
    /// <item><b>FIX 5</b> — an overlapped HUD: the minimap is opt-in, the toast has one band under the top bar, and
    /// nothing overlaps at 16:9, 20:9 or 19.5:9-with-notch.</item>
    /// <item><b>FIX 6</b> — a bare spawn: the spawn ring plants a real forest 12–90 m out, clear of the road.</item>
    /// </list>
    /// </summary>
    public sealed class DeviceVisualHudFixTests
    {
        static readonly (float width, float height, float notch)[] Screens =
        {
            (1280f, 720f, 0f),        // 16:9 desktop reference
            (1600f, 720f, 0f),        // 20:9 phone
            (2532f, 1170f, 84f),      // 19.5:9 with a notch
        };

        // ------------------------------------------------------------------ FIX 1: invisible wildlife

        [Test]
        public void GroundSnap_TrustsTheVisibleSurfaceAndFallsBackOnlyWhenNothingIsHit()
        {
            Assert.AreEqual(12.5f, GroundSnapRules.Resolve(true, 12.5f, 3f), 0.0001f,
                "A raycast hit is the ground the player can see; the analytic field must never win.");
            Assert.AreEqual(3f, GroundSnapRules.Resolve(false, 0f, 3f), 0.0001f,
                "With no hit the analytic height is the fallback, never zero.");
            Assert.AreEqual(0f, GroundSnapRules.Resolve(true, float.NaN, 0f), 0.0001f,
                "A NaN hit is not a surface.");
            Assert.IsFalse(GroundSnapRules.IsPlausible(40f, 1f), "A 39 m divergence is not the same surface.");
            Assert.IsTrue(GroundSnapRules.IsPlausible(1.4f, 1f));
            Assert.Greater(GroundSnapRules.ProbeHeightMeters, 100f, "The probe must start above every peak.");
        }

        [Test]
        public void GroundSnap_ReprobesOnlyAfterTheAnimalHasMoved()
        {
            Assert.IsTrue(GroundSnapRules.NeedsReprobe(false, 0f, 0f, 0f, 0f), "A new animal always probes.");
            Assert.IsFalse(GroundSnapRules.NeedsReprobe(true, 10f, 10f, 10.2f, 10.2f),
                "A grazing animal must not raycast every frame.");
            Assert.IsTrue(GroundSnapRules.NeedsReprobe(true, 10f, 10f, 12f, 10f));
            Assert.AreEqual(1.5f + 0.3f + 0.015f, GroundSnapRules.SurfaceY(1.5f, 0.3f), 0.0001f,
                "A splash ring sits on the water column above the probed bed.");
        }

        [Test]
        public void ForegroundHerd_StandsAheadLeftAndRightOfTheLaneWithinTheDocumentedBand()
        {
            const float heading = 0f;      // 0 rad = +X; PI/2 = +Z (the yaw convention ChaseCameraBehaviour uses)
            int left = 0, right = 0;
            for (int slot = 0; slot < WildlifeEcosystemRules.ForegroundHerdSize; slot++)
            {
                WildlifeEcosystemRules.ForegroundSlot(slot, heading, out float x, out float z, 500f, 500f);
                float dx = x - 500f;
                float dz = z - 500f;
                float radius = (float)Math.Sqrt(dx * dx + dz * dz);
                Assert.GreaterOrEqual(radius, WildlifeEcosystemRules.ForegroundMinMeters - 0.01f);
                Assert.LessOrEqual(radius, WildlifeEcosystemRules.ForegroundMaxMeters + 0.01f);
                Assert.Greater(dx, 0f, "Every foreground deer is *ahead* of the rig.");
                float bearing = Math.Abs((float)(Math.Atan2(dz, dx) * 180.0 / Math.PI));
                Assert.GreaterOrEqual(bearing, WildlifeEcosystemRules.ForegroundMinBearingDegrees - 0.01f);
                Assert.LessOrEqual(bearing, WildlifeEcosystemRules.ForegroundMaxBearingDegrees + 0.01f);
                Assert.GreaterOrEqual(Math.Abs(dz), 8f, "Lateral offset keeps the deer off the 8 m road.");
                if (dz < 0f) left++;
                else right++;
            }
            Assert.AreEqual(2, left, "Two deer on the left of the lane.");
            Assert.AreEqual(2, right, "Two deer on the right of the lane.");
            Assert.AreEqual(LandAnimalKind.Deer, WildlifeEcosystemRules.ForegroundKind(0));
        }

        [Test]
        public void ForegroundHerd_IsDeterministicAndHonoursTheRoadKeepOut()
        {
            WildlifeEcosystemRules.ForegroundSlot(1, 0.7f, out float ax, out float az, 10f, 10f);
            WildlifeEcosystemRules.ForegroundSlot(1, 0.7f, out float bx, out float bz, 10f, 10f);
            Assert.AreEqual(ax, bx);
            Assert.AreEqual(az, bz);

            Assert.IsFalse(WildlifeEcosystemRules.ForegroundSlotIsUsable(0.5f, 0.5f, (x, z) => 1f),
                "Nothing may be planted inside the road keep-out.");
            Assert.IsTrue(WildlifeEcosystemRules.ForegroundSlotIsUsable(100f, 100f, (x, z) => 40f));
            Assert.IsTrue(WildlifeEcosystemRules.ForegroundSlotIsUsable(100f, 100f, null),
                "Without route data the placement is allowed but the caller must say so.");
        }

        [Test]
        public void LandAnimalPool_PlantsTheOpeningHerdClearOfAnEightMetreRoad()
        {
            var pool = new LandAnimalPool { CapacityLimit = WildlifeEcosystemRules.LandAnimalsMobile };
            pool.RoadDistanceMeters = (x, z) => Math.Abs(x - 500f);   // a road running north-south at x = 500
            pool.Reset(481516UL, WorldBiome.Forest, WetlandWaterState.LowWater, 500f, 500f, 0f);

            Assert.Greater(pool.Count, 0, "A forest start fields a herd.");
            int deer = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                Assert.IsTrue(pool.TryGet(i, out var animal));
                Assert.GreaterOrEqual(Math.Abs(animal.X - 500f), WildlifeEcosystemRules.ForegroundRoadClearanceMeters,
                    "No animal stands on the road.");
                if (animal.Kind == LandAnimalKind.Deer) deer++;
            }
            Assert.GreaterOrEqual(deer, 3, "Three to four deer must be visible from the driver's seat.");
        }

        [Test]
        public void LandAnimalPool_WithoutAHeadingKeepsTheOldRingBehaviour()
        {
            var pool = new LandAnimalPool { CapacityLimit = WildlifeEcosystemRules.LandAnimalsMobile };
            pool.Reset(481516UL, WorldBiome.Forest, WetlandWaterState.LowWater, 500f, 500f);
            Assert.Greater(pool.Count, 0);
            for (int i = 0; i < pool.Count; i++)
            {
                Assert.IsTrue(pool.TryGet(i, out var animal));
                float dx = animal.X - 500f, dz = animal.Z - 500f;
                float radius = (float)Math.Sqrt(dx * dx + dz * dz);
                Assert.GreaterOrEqual(radius, WildlifeEcosystemRules.SpawnMinRadiusMeters - 0.01f);
            }
        }

        [Test]
        public void WildlifeFlock_KeepsSixToEightBirdsOverheadWithinTheCameraView()
        {
            var flock = new WildlifeFlock { CapacityLimit = 14 };
            flock.Reset(481516UL, WorldBiome.Forest, night: false, 500f, 500f);
            int circling = 0;
            for (int i = 0; i < flock.Count; i++)
            {
                Assert.IsTrue(flock.TryGet(i, out var bird));
                if (bird.Kind != WildlifeKind.CirclingBird) continue;
                circling++;
                Assert.GreaterOrEqual(bird.HeightMeters, WildlifeFlock.HeightMinMeters - 0.01f);
                Assert.LessOrEqual(bird.HeightMeters, WildlifeFlock.HeightMaxMeters + 0.01f);
                float dx = bird.X - 500f, dz = bird.Z - 500f;
                float radius = (float)Math.Sqrt(dx * dx + dz * dz);
                Assert.GreaterOrEqual(radius, WildlifeFlock.RadiusMinMeters - 0.01f);
                Assert.LessOrEqual(radius, WildlifeFlock.RadiusMaxMeters + 0.01f);
            }
            Assert.GreaterOrEqual(circling, 6, "Six to eight birds circle overhead at the spawn.");
            Assert.LessOrEqual(circling, 8);
            Assert.AreEqual(12f, WildlifeFlock.HeightMinMeters);
            Assert.AreEqual(24f, WildlifeFlock.HeightMaxMeters);
        }

        // ------------------------------------------------------------------ FIX 2: photo mode

        [Test]
        public void PhotoMode_IsItsOwnScreenAndNeverThePauseMenu()
        {
            Assert.IsTrue(Enum.IsDefined(typeof(ScreenFlowController.Screen), "PhotoMode"),
                "Photo mode needs its own screen; pushing PauseMenu is what opened the pause sheet on the phone.");
            Assert.AreNotEqual(ScreenFlowController.Screen.PauseMenu, PhotoModeModalScreen(),
                "Photo mode must not push the pause menu.");
            Assert.AreEqual(AppState.PhotoMode,
                ScreenFlowController.AppStateOf(ScreenFlowController.Screen.PhotoMode),
                "Photo mode is a paused, chromeless state — not a menu and not driving.");
        }

        /// <summary>The screen photo mode pushes, read from the controller source so the constant cannot drift.</summary>
        static ScreenFlowController.Screen PhotoModeModalScreen()
        {
            string source = ReadScript("Presentation/PhotoModeController.cs");
            var match = Regex.Match(source,
                @"ModalScreen\s*=\s*ScreenFlowController\.Screen\.(\w+)");
            Assert.IsTrue(match.Success, "PhotoModeController must declare the screen it pushes.");
            return (ScreenFlowController.Screen)Enum.Parse(typeof(ScreenFlowController.Screen),
                match.Groups[1].Value);
        }

        [Test]
        public void PhotoMode_SourceStillPushesItsOwnScreenAndNotThePauseMenu()
        {
            string source = ReadScript("Presentation/PhotoModeController.cs");
            StringAssert.DoesNotMatch(@"PushModal\(\s*ScreenFlowController\.Screen\.PauseMenu", source,
                "The pause menu is exactly what BUG 2 reported.");
            StringAssert.Contains("PushModal(ModalScreen", source);
            StringAssert.Contains("SetUiHidden", source);
            StringAssert.Contains("ToggleUiHidden", source);

            string driver = ReadScript("Presentation/VerticalSliceDriver.cs");
            var photoSlot = System.Array.Find(driver.Split('\n'),
                line => line.Contains("DrawerSlot(\"photo\""));
            Assert.IsNotNull(photoSlot, "The drawer must keep a photo slot.");
            StringAssert.Contains("EnterPhotoMode", photoSlot,
                "The drawer slot must enter photo mode, not paint the overlay on top of the driving HUD.");
        }

        [Test]
        public void PhotoMode_KeysExistInBothLanguages()
        {
            var en = LoadLoc("loc_en.json");
            var es = LoadLoc("loc_es.json");
            string[] keys =
            {
                "photo.title", "photo.time.real", "photo.time.dawn", "photo.time.noon", "photo.time.golden",
                "photo.time.night", "photo.hide.ui", "photo.exit", "photo.zoom.in", "photo.zoom.out"
            };
            foreach (string key in keys)
            {
                Assert.IsTrue(en.ContainsKey(key), "loc_en is missing '" + key + "'");
                Assert.IsTrue(es.ContainsKey(key), "loc_es is missing '" + key + "'");
            }
        }

        [Test]
        public void PhotoMode_LightingLabelsFollowTheFivePresets()
        {
            string source = ReadScript("Presentation/VerticalSliceDriver.cs");
            foreach (string key in new[] { "photo.time.real", "photo.time.dawn", "photo.time.noon",
                         "photo.time.golden", "photo.time.night" })
            {
                StringAssert.Contains(key, source, "The lighting cycle must offer " + key + ".");
            }
        }

        // ------------------------------------------------------------------ FIX 3/4: shaders, cones, lamps

        [Test]
        public void ShaderPolicy_UsesStockLitOnAndroidPlayersOnly()
        {
            Assert.IsTrue(ShaderPolicy.PreferStockLit(false, true), "An Android player must not trust a custom lit shader.");
            Assert.IsFalse(ShaderPolicy.PreferStockLit(true, true), "The editor keeps the authored look.");
            Assert.IsFalse(ShaderPolicy.PreferStockLit(false, false), "Desktop keeps the authored look.");
            Assert.AreEqual(RuntimeShaderCatalog.UrpLit, ShaderPolicy.InstancedLitName(true));
            Assert.AreEqual(RuntimeShaderCatalog.InstancedLit, ShaderPolicy.InstancedLitName(false));
            Assert.AreEqual(RuntimeShaderCatalog.UrpLit, ShaderPolicy.GroundLitName(true));
            Assert.IsTrue(ShaderPolicy.IsWayfinderLitShader(RuntimeShaderCatalog.InstancedLit));
            Assert.IsTrue(ShaderPolicy.IsWayfinderLitShader(RuntimeShaderCatalog.GroundLit));
            Assert.IsFalse(ShaderPolicy.IsWayfinderLitShader(RuntimeShaderCatalog.UrpLit));
        }

        [Test]
        public void Cones_AreNightOnlyAndNeverFallBackToAnOpaqueShader()
        {
            Assert.IsFalse(ShaderPolicy.ConeAllowed(false, true, 45f), "No cones with the sun up.");
            Assert.IsFalse(ShaderPolicy.ConeAllowed(false, true, 6f), "No cones in the first hour of daylight.");
            Assert.IsTrue(ShaderPolicy.ConeAllowed(false, true, -12f), "Cones at night on a desktop.");
            Assert.IsFalse(ShaderPolicy.ConeAllowed(true, false, -12f),
                "On Android an unusable soft cone means *no* cone: a stock lit cone is the white blob.");
            Assert.IsTrue(ShaderPolicy.ConeAllowed(true, true, -12f));
            Assert.IsFalse(ShaderPolicy.LampsWanted(30f), "Lamp quads are a night-time effect (BUG 4).");
            Assert.IsTrue(ShaderPolicy.LampsWanted(-5f));
        }

        [Test]
        public void ConeView_NeverResolvesAStockShaderAsItsFallback()
        {
            string source = ReadScript("Presentation/VisualFidelity/VolumetricConeView.cs");
            StringAssert.DoesNotContain("Resolve(", source,
                "The cone material is the authored shader or nothing: no fallback material, ever.");
            StringAssert.Contains("ShaderGuard.IsUsable", source);
            StringAssert.Contains("ConeAllowedNow", source);
            StringAssert.Contains("if (!ShaderGuard.IsUsable(shader))", source,
                "The material may only be built once the shader has been proved usable.");
        }

        [Test]
        public void LampQuads_AreTranslucentAndHiddenWhenDark()
        {
            Assert.LessOrEqual(PresentationConstants.MaxQuadAlpha, 0.9f, "An opaque lamp quad is a flat square.");
            string view = ReadScript("Presentation/VehicleEffectsView.cs");
            StringAssert.Contains("SetQuadLit", view, "A dark lamp must be hidden, not tinted black.");
            Assert.LessOrEqual(PresentationConstants.MaxPuffAlpha, 0.15f);
            Assert.LessOrEqual(PresentationConstants.MaxPuffScaleMeters, 0.30f);
        }

        // ------------------------------------------------------------------ FIX 5: clean HUD

        [Test]
        public void Minimap_IsHiddenByDefaultAndClearOfTheChromeOnEveryAspect()
        {
            Assert.IsFalse(MinimapRules.VisibleByDefault, "No permanent map in the corner (BUG 5).");
            Assert.IsTrue(MinimapRules.TapOpensFullMap);
            foreach (var screen in Screens)
            {
                var frame = Frame(screen.width, screen.height, screen.notch, drawerOpen: false);
                var minimap = MinimapRules.Rect(frame, open: true);
                Assert.Greater(minimap.Width, 0f, "The MAP button must have somewhere to put the minimap.");
                Assert.IsTrue(minimap.IsInside(frame.Safe));
                Assert.IsTrue(MinimapRules.IsClear(frame, minimap),
                    $"The minimap overlaps HUD chrome at {screen.width}x{screen.height}.");
                Assert.IsTrue(MinimapRules.Rect(frame, open: false).IsEmpty, "Closed means nothing on screen.");
                Assert.IsTrue(MinimapRules.Rect(Frame(screen.width, screen.height, screen.notch, true), true).IsEmpty,
                    "The tools drawer owns the right column; no minimap may be drawn under it.");
            }
        }

        [Test]
        public void Toast_HasOneBandUnderTheTopBarOnEveryAspect()
        {
            Assert.AreEqual(5f, DynamicHudRules.ToastSeconds, "A notice stays up for five seconds (BUG 5).");
            Assert.AreEqual(2, DynamicHudRules.MaxToastLines);
            foreach (var screen in Screens)
            {
                var frame = Frame(screen.width, screen.height, screen.notch, drawerOpen: false);
                Assert.Greater(frame.Toast.Width, 0f, "There must be one notice band under the top bar.");
                Assert.IsTrue(frame.Toast.IsInside(frame.Safe));
                Assert.IsFalse(frame.Toast.Overlaps(frame.Objective));
                Assert.IsFalse(frame.Toast.Overlaps(frame.Compass));
                Assert.IsFalse(frame.Toast.Overlaps(frame.ClimateBadge));
                Assert.IsFalse(frame.Toast.Overlaps(frame.SightingChip));
                Assert.IsFalse(frame.Toast.Overlaps(frame.Map));
                Assert.IsFalse(frame.Toast.Overlaps(frame.Pause));
                Assert.IsFalse(frame.Toast.Overlaps(frame.Telemetry));
                Assert.IsFalse(frame.Toast.Overlaps(frame.ToolsButton));
                Assert.IsFalse(frame.Toast.Overlaps(frame.InteractButton));
                Assert.Greater(frame.Toast.MinY, frame.SteerPad.MaxY, "The notice is in the top half, not on the pads.");
                Assert.IsTrue(Frame(screen.width, screen.height, screen.notch, true).Toast.IsEmpty,
                    "The drawer takes the band; a notice cannot be read through a menu.");
            }
        }

        [Test]
        public void HudChrome_IsStillOverlapFreeWithTheNewBands()
        {
            foreach (var screen in Screens)
            {
                foreach (bool drawer in new[] { false, true })
                {
                    var frame = Frame(screen.width, screen.height, screen.notch, drawer);
                    Assert.IsTrue(frame.IsOverlapFree(),
                        $"HUD boxes overlap at {screen.width}x{screen.height} (drawer {drawer}).");
                    Assert.IsTrue(frame.IsInsideSafeArea());
                    Assert.IsTrue(frame.PillsClearTheStrip());
                    Assert.GreaterOrEqual(frame.UnobstructedCentreFraction(HudState.Full),
                        DynamicHudRules.MinimumUnobstructedViewport,
                        $"The centre viewport is obstructed at {screen.width}x{screen.height}.");
                }
            }
        }

        [Test]
        public void Minimap_And_ToastYieldTheChromeTheyShare()
        {
            string driver = ReadScript("Presentation/VerticalSliceDriver.cs");
            StringAssert.Contains("_minimapOpen ? 0f : 1f", driver,
                "The context pills must be cleared while the minimap is up (BUG 5).");
            StringAssert.Contains("if (_minimapOpen) SetAlpha(_sightingChip, 0f);", driver,
                "The sighting chip yields the column to the minimap.");
            StringAssert.Contains("DynamicHudRules.ToastSeconds", driver, "One toast, five seconds.");
        }

        [Test]
        public void ContextPills_AreStrictlyInactiveUntilTheirSignalIsRelevant()
        {
            var context = new HudContext(0f, winchAvailable: false, interactAvailable: false, towAvailable: false,
                lowFuel: false, lowCondition: false, atRisk: false, toolsDrawerOpen: false,
                objectiveExpanded: false, alertActive: false, hudTapped: false,
                new HudRect(0f, 0f, 1280f, 720f));
            var state = DynamicHudRules.Evaluate(context, DynamicHudRules.FadeSeconds);
            Assert.IsFalse(state.AnyPillVisible, "No pill may be visible without a reason.");

            var inRange = new HudContext(0f, true, true, true, true, true, false, false, false, false, false,
                new HudRect(0f, 0f, 1280f, 720f));
            var live = DynamicHudRules.Evaluate(inRange, DynamicHudRules.FadeSeconds);
            Assert.IsTrue(live.AnyPillVisible, "A relevant pill must appear.");
        }

        [Test]
        public void ProvingGround_HasNoControlOverTheTruckOrTheSpeedBar()
        {
            string source = ReadScript("Presentation/ProvingGroundDriver.cs");
            StringAssert.Contains("ShaderGuard.RepairScene()", source,
                "The proving ground must run the magenta audit too (BUG 3).");
            var matches = Regex.Matches(source, @"new Vector2\((0?\.\d+)f,\s*(0?\.\d+)f\),\s*new Vector2\((0?\.\d+)f,\s*(0?\.\d+)f\)");
            foreach (Match match in matches)
            {
                float minY = float.Parse(match.Groups[2].Value);
                float maxY = float.Parse(match.Groups[4].Value);
                Assert.IsTrue(minY <= 0.11f || minY >= 0.68f,
                    "A control at y " + minY + "–" + maxY + " sits over the truck; move it out of the windscreen.");
            }
        }

        // ------------------------------------------------------------------ FIX 6: a real forest at spawn

        [Test]
        public void SpawnForest_PlantsARealRingClearOfTheRoad()
        {
            int trees = SpawnForestRules.TreeCountFor(level: 4, mobile: true);
            Assert.GreaterOrEqual(trees, SpawnForestRules.MinimumTrees);
            var placements = SpawnForestRules.Plan(1000f, 2400f, 481516UL, trees,
                roadDistance: (x, z) => Math.Abs(x - 1000f),        // a road running north-south
                groundY: (x, z) => 12f);
            int inRing = SpawnForestRules.TreesInRing(placements, 1000f, 2400f);
            Assert.GreaterOrEqual(inRing, SpawnForestRules.MinimumTrees - 2,
                "The spawn ring must actually contain a forest.");
            foreach (var placement in placements)
            {
                if (placement.Kind != ForestSceneryKind.Pine) continue;
                Assert.GreaterOrEqual(Math.Abs(placement.X - 1000f), SpawnForestRules.RoadClearanceMeters - 0.01f,
                    "No pine may stand in the road.");
                Assert.AreEqual(12f, placement.Y, 0.01f, "Trees sit flush on the probed ground.");
            }
            Assert.AreEqual(0, SpawnForestRules.TreeCountFor(0, true), "LEVEL 0 plants nothing.");
            Assert.AreEqual(SpawnForestRules.ClearRadiusMeters, 12f);
        }

        [Test]
        public void SpawnForest_IsDeterministicAndSpaced()
        {
            var a = SpawnForestRules.Plan(100f, 100f, 77UL, 40, null, null);
            var b = SpawnForestRules.Plan(100f, 100f, 77UL, 40, null, null);
            Assert.AreEqual(a.Count, b.Count);
            for (int i = 0; i < a.Count; i++)
            {
                Assert.AreEqual(a[i].X, b[i].X, 0.0001f);
                Assert.AreEqual(a[i].Z, b[i].Z, 0.0001f);
            }
            for (int i = 0; i < a.Count; i++)
            {
                for (int j = i + 1; j < a.Count; j++)
                {
                    float dx = a[i].X - a[j].X, dz = a[i].Z - a[j].Z;
                    Assert.GreaterOrEqual((float)Math.Sqrt(dx * dx + dz * dz),
                        SpawnForestRules.MinimumSpacingMeters - 0.01f, "Two spawn trees share a spot.");
                }
            }
        }

        [Test]
        public void Scenery_And_DriversUseTheSpawnGroveAndTheRepair()
        {
            string builder = ReadFile("Scripts/Editor/SceneBuilder.cs");
            StringAssert.Contains("spawnGrove = true", builder);
            StringAssert.Contains("spawnGroveCentre", builder, "Both VerticalSlice and WorldShell set the grove.");
            StringAssert.Contains("SpawnForestRules.ClearRadiusMeters", builder,
                "The spawn keep-out is the grove's clear radius, not a 42 m hole.");
            Assert.GreaterOrEqual(Regex.Matches(builder, "spawnGroveCentre").Count, 2);

            string view = ReadScript("Presentation/VisualFidelity/ForestSceneryView.cs");
            StringAssert.Contains("SpawnForestRules.Plan(", view);
            StringAssert.Contains("SpawnGroveTrees", view);

            string slice = ReadScript("Presentation/VerticalSliceDriver.cs");
            StringAssert.Contains("ShaderGuard.RepairScene()", slice);
        }

        // ------------------------------------------------------------------ helpers

        static HudFrame Frame(float width, float height, float notch, bool drawerOpen)
        {
            var insets = notch > 0f ? new HudInsets(0f, 24f, notch, 24f) : new HudInsets(0f, 0f, 0f, 0f);
            var safe = new HudRect(0f, 0f, width - insets.Left - insets.Right, height - insets.Bottom - insets.Top);
            return DynamicHudRules.Layout(safe, false, drawerOpen, 2.5f);
        }

        static string ReadScript(string relative)
        {
            string path = Path.Combine(SourceRoot(), "Scripts", relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(path), "Missing script: " + path);
            return File.ReadAllText(path);
        }

        static string ReadFile(string relative)
        {
            string path = Path.Combine(SourceRoot(), relative.Replace('/', Path.DirectorySeparatorChar));
            Assert.IsTrue(File.Exists(path), "Missing file: " + path);
            return File.ReadAllText(path);
        }

        /// <summary>The <c>Assets/Wayfinder</c> directory, found from the test assembly's location.</summary>
        static string SourceRoot()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null)
            {
                string candidate = Path.Combine(dir.FullName, "Assets", "Wayfinder");
                if (Directory.Exists(candidate)) return candidate;
                dir = dir.Parent;
            }
            // The headless runner executes from the repository root, so fall back to the relative path.
            return Path.Combine("Assets", "Wayfinder");
        }

        static Dictionary<string, string> LoadLoc(string file)
        {
            string path = Path.Combine(SourceRoot(), "Content", file);
            var json = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(path));
            var map = new Dictionary<string, string>();
            foreach (var pair in json)
                if (!pair.Key.StartsWith("_", StringComparison.Ordinal))
                    map[pair.Key] = pair.Value.ToString();
            return map;
        }

        /// <summary>Constants that live in Unity-only files, read from source so a headless test can assert them.</summary>
        static class PresentationConstants
        {
            public static float MaxQuadAlpha => UnityFloat("Presentation/VisualFidelity/VehicleLightRig.cs", "MaxQuadAlpha");
            public static float MaxPuffAlpha => UnityFloat("Presentation/VehicleEffectsView.cs", "MaxPuffAlpha");
            public static float MaxPuffScaleMeters => UnityFloat("Presentation/VehicleEffectsView.cs", "MaxPuffScaleMeters");

            static float UnityFloat(string relative, string constant)
            {
                string source = ReadScript(relative);
                var match = Regex.Match(source, constant + @"\s*=\s*([0-9.]+)f");
                Assert.IsTrue(match.Success, "Constant " + constant + " is missing from " + relative + ".");
                return float.Parse(match.Groups[1].Value, System.Globalization.CultureInfo.InvariantCulture);
            }
        }
    }
}

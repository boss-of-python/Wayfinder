using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The photoreal pass, pinned by numbers instead of by eye.
    ///
    /// <para>
    /// "Looks like real life" is not testable; the six things that actually produce it are. This suite asserts
    /// them: the ground sets on disk really are 1024 px CC0 maps that the manifest vouches for, every surface's
    /// texel density sits in one physical band, normal strength follows authored relief, smoothness follows the
    /// dry/wet roughness pair, metalness is exactly 0 or 1, contact discs are sized and opaqued per surface, and
    /// the binders that apply all of it can never bind an unsupported shader (the magenta regression).
    /// </para>
    /// </summary>
    public sealed class PhotorealVisualGuardTests
    {
        // ------------------------------------------------------------------ the committed art

        [Test]
        public void EveryGroundSurfaceHasARealBaseColourAndNormalMapOnDisk()
        {
            string folder = TextureFolder();
            foreach (string id in GroundTextureRules.MaterialIds)
            {
                foreach (string slot in new[] { "albedo", "normal" })
                {
                    string path = Path.Combine(folder, id + "_" + slot + ".jpg");
                    Assert.IsTrue(File.Exists(path), "Missing committed ground map: " + path);
                    var (width, height) = JpegSize(path);
                    Assert.LessOrEqual(width, GroundTextureRules.MaxTexturePixels,
                        id + " " + slot + " is wider than the mobile cap");
                    Assert.LessOrEqual(height, GroundTextureRules.MaxTexturePixels,
                        id + " " + slot + " is taller than the mobile cap");
                    Assert.GreaterOrEqual(width, 512, id + " " + slot + " is too small to read as a real surface");
                }
            }
        }

        [Test]
        public void EveryCommittedTextureHasACc0ManifestRowWithItsHash()
        {
            string folder = TextureFolder();
            var rows = new Dictionary<string, string[]>();
            foreach (string line in File.ReadAllLines(Path.Combine(RepoRoot(), "Docs", "ASSET_MANIFEST.csv")))
            {
                if (line.Length == 0 || line.StartsWith("asset_id", StringComparison.Ordinal)) continue;
                var cells = line.Split(',');
                if (cells.Length < 6) continue;
                rows[cells[0]] = cells;
            }

            int verified = 0;
            foreach (string file in Directory.GetFiles(folder, "*.jpg"))
            {
                string stem = Path.GetFileNameWithoutExtension(file);
                string slot = "tex." + stem;
                Assert.IsTrue(rows.ContainsKey(slot), "No manifest row for " + stem + " (LEGAL-01).");
                var row = rows[slot];
                Assert.AreEqual("CC0 1.0", row[4], stem + " is not CC0 1.0.");
                StringAssert.StartsWith("https://", row[3], stem + " has no absolute source URL.");
                StringAssert.Contains("sha256", row[5].ToLowerInvariant(), stem + " has no recorded hash.");
                Match hash = Regex.Match(row[5], "[0-9a-f]{64}");
                Assert.IsTrue(hash.Success, stem + " has no 64-character SHA-256 in its provenance cell.");
                verified++;
            }
            Assert.GreaterOrEqual(verified, GroundTextureRules.MaterialIds.Length * 2,
                "Both maps of every surface must be committed and vouched for.");
        }

        // ------------------------------------------------------------------ texel density

        [Test]
        public void EveryCataloguedSurfaceKeepsTheWorldsTexelDensityInsideItsBand()
        {
            int checkedSurfaces = 0;
            foreach (var definition in PbrCatalog.All)
            {
                // The 1K committed set is what a ground surface wears; walls and the hero vehicle use the
                // generator's own resolution, so this asserts the authored tile sizes instead.
                float density = SurfaceTextureRules.TexelsPerMeter(definition, 1024);
                if (!GroundTextureRules.IsGroundMaterial(GroundTextureRules.BaseMaterialId(definition.Id) ??
                                                        definition.Id))
                {
                    Assert.Greater(density, 0f, definition.Id + " has no tile size");
                    continue;
                }
                Assert.IsTrue(SurfaceTextureRules.IsTexelDensityCoherent(definition, 1024),
                    definition.Id + " would be " + density.ToString("0") +
                    " texels/m at 1024 px, outside the authored band");
                checkedSurfaces++;
            }
            Assert.GreaterOrEqual(checkedSurfaces, GroundTextureRules.MaterialIds.Length,
                "Every committed ground surface must be catalogued.");
        }

        [Test]
        public void TilingKeepsTheRealFeatureSizeOnAMesh()
        {
            var gravel = PbrCatalog.ById("gravel");
            Assert.IsNotNull(gravel);
            // A 10 m road: the tile is 1.2 m, so 8.33 repeats — that is the texel density staying put.
            float tiling = SurfaceTextureRules.TilingFor(gravel, 10f);
            Assert.AreEqual(10f / gravel.TileWorldSizeMeters, tiling, 0.001f);
            Assert.AreEqual(1f, SurfaceTextureRules.TilingFor(null, 10f), 0.001f);
            Assert.AreEqual(1f, SurfaceTextureRules.TilingFor(gravel, 0f), 0.001f, "A zero-size mesh cannot divide by zero.");
            Assert.AreEqual(4f, SurfaceTextureRules.TileMetersForDensity(1024), 0.0001f,
                "1024 px at 256 texels/m is a 4 m tile.");
        }

        // ------------------------------------------------------------------ relief and specular

        [Test]
        public void NormalStrengthFollowsAuthoredReliefWithinItsClamp()
        {
            var gravel = PbrCatalog.ById("gravel");       // 12 mm of relief
            var snow = PbrCatalog.ById("snow_packed");    // 4 mm
            Assert.IsNotNull(gravel);
            Assert.IsNotNull(snow);
            float gravelScale = SurfaceTextureRules.NormalStrengthFor(gravel);
            float snowScale = SurfaceTextureRules.NormalStrengthFor(snow);
            Assert.Greater(gravelScale, snowScale, "Deeper relief must read rougher than packed snow.");
            foreach (var definition in PbrCatalog.All)
            {
                float scale = SurfaceTextureRules.NormalStrengthFor(definition);
                Assert.GreaterOrEqual(scale, SurfaceTextureRules.MinimumBumpScale);
                Assert.LessOrEqual(scale, SurfaceTextureRules.MaximumBumpScale);
            }
            Assert.AreEqual(1f, SurfaceTextureRules.NormalStrengthFor(null), 0.0001f,
                "An unknown surface stays neutral rather than being flattened to the floor.");
        }

        [Test]
        public void SmoothnessFollowsTheDryAndWetRoughnessPair()
        {
            var gravel = PbrCatalog.ById("gravel");
            Assert.IsNotNull(gravel);
            float dry = SurfaceTextureRules.SmoothnessFor(gravel, 0f);
            float wet = SurfaceTextureRules.SmoothnessFor(gravel, 1f);
            Assert.AreEqual(1f - gravel.RoughnessDry, dry, 0.0001f);
            Assert.AreEqual(1f - gravel.RoughnessWet, wet, 0.0001f);
            Assert.Greater(wet, dry, "Rain makes a surface glossier, never duller.");
            Assert.LessOrEqual(wet, SurfaceTextureRules.MaximumSmoothness, "Nothing is a mirror on a phone.");

            foreach (var definition in PbrCatalog.All)
            {
                float metallic = SurfaceTextureRules.MetallicFor(definition);
                Assert.IsTrue(metallic == 0f || metallic == 1f, definition.Id + " has a plastic metalness value.");
                Assert.IsTrue(SurfaceTextureRules.IsPlausibleAlbedo(
                        SurfaceTextureRules.KindOf(definition.Id), definition.BaseAlbedoLinear.Mean),
                    definition.Id + " has an implausible albedo for its surface kind.");
            }
        }

        [Test]
        public void SurfaceKindsCoverTheCatalogTheWayTheShaderDoes()
        {
            Assert.AreEqual(SurfaceKind.Road, SurfaceTextureRules.KindOf("asphalt_broken"));
            Assert.AreEqual(SurfaceKind.Road, SurfaceTextureRules.KindOf("gravel_128x128"),
                "A scaled terrain material must resolve to its base surface.");
            Assert.AreEqual(SurfaceKind.Rock, SurfaceTextureRules.KindOf("granite_rock"));
            Assert.AreEqual(SurfaceKind.VehiclePaint, SurfaceTextureRules.KindOf("vehicle_paint_hero"));
            Assert.AreEqual(SurfaceKind.Ground, SurfaceTextureRules.KindOf(null));
            Assert.IsTrue(SurfaceTextureRules.UsesNormalMap(SurfaceKind.Rock));
            Assert.IsFalse(SurfaceTextureRules.UsesNormalMap(SurfaceKind.Foliage),
                "Foliage cards are cut out of an albedo, not normal-mapped.");
            Assert.IsTrue(SurfaceTextureRules.UsesAlphaClip(SurfaceKind.Foliage));
        }

        // ------------------------------------------------------------------ contact grounding

        [Test]
        public void ContactDiscsAreSizedAndOpaquedPerSurface()
        {
            float pine = SurfaceTextureRules.ContactShadowRadiusFor(SurfaceKind.Bark, 1f);
            float rock = SurfaceTextureRules.ContactShadowRadiusFor(SurfaceKind.Rock, 1f);
            Assert.Greater(pine, rock, "A pine's shade pool is wider than a boulder's.");
            Assert.AreEqual(pine * 1.5f, SurfaceTextureRules.ContactShadowRadiusFor(SurfaceKind.Bark, 1.5f), 0.0001f,
                "The disc scales with the instance.");
            Assert.AreEqual(SurfaceTextureRules.ContactShadowRadiusFor(SurfaceKind.Rock, 1f),
                SurfaceTextureRules.ContactShadowRadiusFor(SurfaceKind.Rock, 0f), 0.0001f,
                "A zero scale falls back to 1, never to a zero-radius disc.");

            float rockOpacity = SurfaceTextureRules.ContactShadowOpacityFor(SurfaceKind.Rock);
            float foliageOpacity = SurfaceTextureRules.ContactShadowOpacityFor(SurfaceKind.Foliage);
            Assert.Greater(rockOpacity, foliageOpacity);
            Assert.LessOrEqual(rockOpacity, 0.5f, "A contact disc is shade, not a black hole.");
            Assert.Greater(SurfaceTextureRules.ContactShadowLiftMeters, 0f, "It must clear the terrain.");
            Assert.Less(SurfaceTextureRules.ContactShadowLiftMeters, 0.05f, "And never float.");
            Assert.AreEqual(1f, SurfaceTextureRules.ClusterShadeFor(100f, 100f), 0.0001f);
            Assert.Less(SurfaceTextureRules.ClusterShadeFor(0f, 100f), 1f, "The inside of a grove is dimmer.");
        }

        [Test]
        public void ForestScenery_DrawsInstancedContactShadowsAndFreesThem()
        {
            string view = ReadScript("Presentation/VisualFidelity/ForestSceneryView.cs");
            StringAssert.Contains("DrawContactShadows(", view);
            StringAssert.Contains("SurfaceTextureRules.ContactShadowRadiusFor", view,
                "The disc size must come from the physical rule, not a magic number.");
            StringAssert.Contains("ShaderGuard.Resolve(", view,
                "The contact-shadow material must resolve through the guard (no magenta discs).");
            StringAssert.Contains("enableInstancing = true", view);
            StringAssert.Contains("void OnDestroy()", view);
            StringAssert.Contains("Destroy(_contactShadowMaterial)", view);
        }

        [Test]
        public void WeatherStreaks_FreesItsOwnMaterialAndKeepsTheSharedMeshCache()
        {
            string view = ReadScript("Presentation/VisualFidelity/WeatherStreaksView.cs");
            StringAssert.Contains("void OnDestroy()", view);
            StringAssert.Contains("Destroy(_material)", view);
            // UnitBox() is a shared static cache: destroying it would break every other user of the mesh.
            Assert.IsFalse(view.Contains("Destroy(_mesh)"), "the shared unit-box mesh must never be destroyed");
        }

        [Test]
        public void VisualFidelityDriver_ReleasesItsSkyMaterialOnlyAfterHandingBackTheOriginal()
        {
            string driver = ReadScript("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("void ReleaseDriverSkybox()", driver);
            StringAssert.Contains("Destroy(_skyboxMaterial)", driver);
            StringAssert.Contains("ReleaseDriverSkybox();", driver);
            // The skybox must be swapped away before the material is destroyed, or RenderSettings dangles.
            int swap = driver.IndexOf("RenderSettings.skybox = _captured ? _origSkybox : null;", StringComparison.Ordinal);
            int destroy = driver.IndexOf("Destroy(_skyboxMaterial);", StringComparison.Ordinal);
            Assert.Greater(swap, 0, "ReleaseDriverSkybox must restore the captured skybox");
            Assert.Greater(destroy, swap, "the skybox must be restored before the material is destroyed");
            StringAssert.Contains("ReleaseDriverSkybox();\n        }", driver.Substring(driver.IndexOf("void OnDestroy()", StringComparison.Ordinal)));
        }

        [Test]
        public void GroundBinder_AppliesThePhysicalValuesAndNeverAnUnsupportedShader()
        {
            string binder = ReadScript("Presentation/VisualFidelity/GroundTextureBinder.cs");
            StringAssert.Contains("SurfaceTextureRules.NormalStrengthFor", binder);
            StringAssert.Contains("SurfaceTextureRules.SmoothnessFor", binder);
            StringAssert.Contains("SurfaceTextureRules.MetallicFor", binder);
            StringAssert.Contains("BumpScaleProperty", binder);
            StringAssert.Contains("Wetness01", binder);
            StringAssert.DoesNotContain("new Material(", binder,
                "The binder edits renderer instances; it must never build a material from a raw shader.");

            string driver = ReadScript("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("_groundTextures.Wetness01", driver,
                "Live weather must reach the smoothness blend.");
        }

        // ------------------------------------------------------------------ docs

        [Test]
        public void TheLicenceAndReferencePagesExistAndNameTheRules()
        {
            string licences = ReadFile("Docs/ASSET_LICENSES.md");
            StringAssert.Contains("CC0 1.0", licences);
            StringAssert.Contains("ASSET_MANIFEST.csv", licences);
            StringAssert.Contains("check_ground_textures.py", licences);

            string reference = ReadFile("Docs/VISUAL_REFERENCE.md");
            StringAssert.Contains("SurfaceTextureRules.TexelsPerMeter", reference);
            StringAssert.Contains("ContactShadowRadiusFor", reference);
            StringAssert.Contains("DaylightExitDegrees", reference);

            string readme = ReadFile("Assets/Wayfinder/Resources/Textures/Ground/README.txt");
            StringAssert.DoesNotContain("holds only a README", readme,
                "The folder ships the eight sets now; the readme must say so.");
            StringAssert.Contains("1024", readme);
        }

        // ------------------------------------------------------------------ helpers

        static string RepoRoot()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            return Directory.GetCurrentDirectory();
        }

        static string TextureFolder() =>
            Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Resources", "Textures", "Ground");

        static string ReadScript(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                relative.Replace('/', Path.DirectorySeparatorChar)));

        static string ReadFile(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot(), relative.Replace('/', Path.DirectorySeparatorChar)));

        /// <summary>Reads a JPEG's pixel dimensions from its start-of-frame marker — no image library needed.</summary>
        static (int width, int height) JpegSize(string path)
        {
            var bytes = File.ReadAllBytes(path);
            Assert.Greater(bytes.Length, 4, path + " is empty");
            Assert.AreEqual(0xFF, bytes[0], path + " is not a JPEG");
            Assert.AreEqual(0xD8, bytes[1], path + " is not a JPEG");
            int i = 2;
            while (i + 9 < bytes.Length)
            {
                if (bytes[i] != 0xFF)
                {
                    i++;
                    continue;
                }
                byte marker = bytes[i + 1];
                if (marker == 0xD8 || marker == 0xD9 || (marker >= 0xD0 && marker <= 0xD7))
                {
                    i += 2;
                    continue;
                }
                int length = bytes[i + 2] << 8 | bytes[i + 3];
                // SOF0..SOF3 (baseline + progressive Huffman) carry the dimensions.
                if (marker >= 0xC0 && marker <= 0xC3)
                {
                    int height = bytes[i + 5] << 8 | bytes[i + 6];
                    int width = bytes[i + 7] << 8 | bytes[i + 8];
                    return (width, height);
                }
                i += 2 + length;
            }
            Assert.Fail(path + " has no start-of-frame marker");
            return (0, 0);
        }
    }
}

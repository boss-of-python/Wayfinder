using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase G2: the ground-texture slot table, the LEVEL gate that protects the pixel-parity baseline, and
    /// the ownership rule for the binder. The engine half cannot run headlessly (Resources.Load throws in the
    /// stubs), so the wiring is checked by reading the sources — the same approach the audio lifetime test uses.
    /// </summary>
    public class GroundTextureRulesTests
    {
        [Test]
        public void Slots_AreNamedPerMapAndNeverLeaveTheGroundFolder()
        {
            var seen = new HashSet<string>();
            foreach (string slot in GroundTextureRules.AllSlots)
            {
                Assert.IsTrue(seen.Add(slot), "duplicate slot " + slot);
                StringAssert.StartsWith("Textures/Ground/", GroundTextureRules.ResourcePath(
                    slot, GroundTextureMap.Albedo).Length > 0
                    ? GroundTextureRules.ResourcePath(slot.Substring(0, slot.LastIndexOf('_')), GroundTextureMap.Albedo)
                    : string.Empty);
            }

            Assert.AreEqual(GroundTextureRules.MaterialIds.Length * 3, GroundTextureRules.AllSlots.Length);
            Assert.AreEqual(24, GroundTextureRules.AllSlots.Length, "8 ground surfaces x 3 maps");
            Assert.AreEqual("mud_wetland_albedo", GroundTextureRules.SlotName("mud_wetland", GroundTextureMap.Albedo));
            Assert.AreEqual("mud_wetland_normal", GroundTextureRules.SlotName("mud_wetland", GroundTextureMap.Normal));
            Assert.AreEqual("mud_wetland_roughness", GroundTextureRules.SlotName("mud_wetland", GroundTextureMap.Roughness));
            Assert.AreEqual("Textures/Ground/gravel_normal", GroundTextureRules.ResourcePath("gravel", GroundTextureMap.Normal));
            Assert.AreEqual("Textures/Ground", GroundTextureRules.ResourcePath(null, GroundTextureMap.Albedo));
            Assert.AreEqual(string.Empty, GroundTextureRules.SlotName(null, GroundTextureMap.Normal));
        }

        [Test]
        public void Slots_CoverExactlyTheGroundShaderSurfaces()
        {
            CollectionAssert.AreEquivalent(PbrGroundShaderRules.GroundSurfaceIds, GroundTextureRules.MaterialIds);
            foreach (string id in PbrGroundShaderRules.NeverGroundSurfaceIds)
            {
                Assert.IsFalse(GroundTextureRules.IsGroundMaterial(id), id + " must never accept a ground texture");
                Assert.IsFalse(GroundTextureRules.MayRebind(id));
            }
            Assert.IsFalse(GroundTextureRules.IsGroundMaterial(null));
            Assert.IsFalse(GroundTextureRules.IsGroundMaterial(""));
            Assert.IsFalse(GroundTextureRules.IsGroundMaterial("not_a_surface"));
            Assert.IsTrue(GroundTextureRules.IsGroundMaterial("snow_packed"));
        }

        [Test]
        public void EverySlotNamesARealPbrMaterial()
        {
            // A slot that names no authored material would be a file nobody could ever see.
            foreach (string id in GroundTextureRules.MaterialIds)
            {
                var definition = PbrCatalog.ById(id);
                Assert.IsNotNull(definition, id + " is in the slot table but not in PbrCatalog");
                Assert.IsTrue(PbrCatalog.IsGroundSurface(id));
                Assert.Greater(definition.TileWorldSizeMeters, 0f);
            }
        }

        [Test]
        public void LevelZeroAndOneNeverBindARealTexture()
        {
            // The pixel-parity contract: a texture dropped into Resources must not change the baseline.
            Assert.IsFalse(GroundTextureRules.ShouldBindRealTextures(0));
            Assert.IsFalse(GroundTextureRules.ShouldBindRealTextures(1));
            for (int level = GroundTextureRules.FirstLevelThatMayBind; level <= VisualFidelity.MaxLevel; level++)
                Assert.IsTrue(GroundTextureRules.ShouldBindRealTextures(level), "LEVEL " + level + " should allow real maps");
            Assert.AreEqual(2, GroundTextureRules.FirstLevelThatMayBind);
        }

        [Test]
        public void TheMobileCapIs1024PixelsOnEitherAxis()
        {
            Assert.AreEqual(1024, GroundTextureRules.MaxTexturePixels);
            Assert.IsTrue(GroundTextureRules.IsAcceptableSize(1024, 1024));
            Assert.IsTrue(GroundTextureRules.IsAcceptableSize(1024, 512));
            Assert.IsTrue(GroundTextureRules.IsAcceptableSize(512, 1024));
            Assert.IsFalse(GroundTextureRules.IsAcceptableSize(2048, 1024));
            Assert.IsFalse(GroundTextureRules.IsAcceptableSize(1024, 2048));
            Assert.IsFalse(GroundTextureRules.IsAcceptableSize(0, 512));
            Assert.IsFalse(GroundTextureRules.IsAcceptableSize(-1, -1));
        }

        static string RepoRoot
        {
            get
            {
                foreach (string start in new[] { Directory.GetCurrentDirectory(), System.AppContext.BaseDirectory })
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

        static string Read(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", relative));

        [Test]
        public void TheBinderNeverDestroysALoadedTexture()
        {
            string binder = Read("Presentation/VisualFidelity/GroundTextureBinder.cs");
            // Only the material instance this class created may be destroyed.
            foreach (Match match in Regex.Matches(binder, @"Destroy\s*\(\s*(\w+)\s*\)"))
                Assert.AreEqual("binding.Instance", match.Groups[1].Value,
                    "the binder may only destroy its own material instance, not a Resources texture");

            StringAssert.DoesNotContain("sharedMaterial.SetTexture", binder,
                "the shared material must never be edited; rebinds go through renderer.material");
            StringAssert.Contains("binding.Renderer.material", binder, "a rebind must take Unity's own instance");
            StringAssert.Contains("GroundTextureRules.ShouldBindRealTextures", binder);
        }

        [Test]
        public void TheCatalogCachesLoadedTexturesAndNeverFreesThem()
        {
            string catalog = Read("Presentation/VisualFidelity/GroundTextureCatalog.cs");
            StringAssert.Contains("Resources.Load<Texture2D>", catalog);
            StringAssert.Contains("GroundTextureRules.ResourcePath", catalog);
            StringAssert.DoesNotContain("Destroy(", catalog);
            StringAssert.Contains("ClearCache", catalog);
        }

        [Test]
        public void TheDriverBindsGroundTexturesAndTearsThemDown()
        {
            string driver = Read("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("ApplyGroundTextures(profile)", driver, "the binder must run with the LEVEL profile");
            StringAssert.Contains("_groundTextures.Apply(", driver);
            StringAssert.Contains("void OnDestroy()", driver);
            StringAssert.Contains("_groundTextures.Dispose()", driver, "teardown must free the instances it made");
            StringAssert.Contains("FindObjectsInactive.Exclude", driver);
        }

        [Test]
        public void EveryShippedGroundMapIsAVerifiedCc0File()
        {
            // Until Phase M5 the folder was README-only and this test asserted that. The verified 1K CC0 set now
            // ships (PR #88, fetched by Tools/Art/populate_polyhaven_1k.py), so the rule it protects moved: every
            // file here must be a real ground slot's map, and every one must have a manifest row that records the
            // CC0 licence and a pinned SHA-256. `check_ground_textures.py` enforces the same thing plus pixels.
            string folder = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Resources", "Textures", "Ground");
            Assert.IsTrue(Directory.Exists(folder), "Resources/Textures/Ground must exist");
            var files = Directory.GetFiles(folder);
            Assert.IsTrue(files.Length >= 1, "the folder must at least carry its README");

            var slots = new HashSet<string>(GroundTextureRules.AllSlots);
            string manifest = File.ReadAllText(Path.Combine(RepoRoot, "Docs", "ASSET_MANIFEST.csv"));
            foreach (string file in files)
            {
                string name = Path.GetFileName(file);
                if (name == "README.txt") continue;
                string extension = Path.GetExtension(name).ToLowerInvariant();
                Assert.Contains(extension, new[] { ".jpg", ".jpeg", ".png", ".tga" },
                    name + " is not an image a ground slot can use");
                string slot = Path.GetFileNameWithoutExtension(name);
                Assert.IsTrue(slots.Contains(slot), name + " is not one of the ground slots");

                string row = null;
                foreach (string line in manifest.Split('\n'))
                    if (line.StartsWith("tex." + slot + ",", System.StringComparison.Ordinal)) row = line;
                Assert.IsNotNull(row, "no 'tex." + slot + "' row in Docs/ASSET_MANIFEST.csv");
                StringAssert.Contains("CC0 1.0", row, slot + " is not recorded as CC0 1.0");
                Assert.IsTrue(Regex.IsMatch(row, "[0-9a-f]{64}"), slot + " records no pinned SHA-256");
            }
        }
    }
}

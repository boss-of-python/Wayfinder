using System;
using System.IO;
using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// ISS-015: the greybox helper that used to paint props, tyres, wheels and cargo with flat colours now maps every
    /// colour onto a catalogued PBR material. These guards pin that mapping so a future colour can never fall
    /// through to an unknown id, and check the editor script still routes through the rule.
    /// </summary>
    public class Iss015GreyboxPbrTests
    {
        static string RepoRoot()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder"))) return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("repository root not found");
        }

        [Test]
        public void EveryColourInTheGridResolvesToACataloguedPbrMaterial()
        {
            int checkedCount = 0;
            for (int ri = 0; ri <= 5; ri++)
            for (int gi = 0; gi <= 5; gi++)
            for (int bi = 0; bi <= 5; bi++)
            {
                string id = GreyboxPbrRules.IdForGreybox(ri / 5f, gi / 5f, bi / 5f);
                Assert.IsNotNull(PbrCatalog.ById(id), "no catalogue entry for " + id);
                checkedCount++;
            }
            Assert.AreEqual(216, checkedCount);
        }

        [Test]
        public void KnownSceneColoursMapToTheExpectedSurfaces()
        {
            Assert.AreEqual("mud_wetland", GreyboxPbrRules.IdForGreybox(.05f, .15f, .06f), "deep green reads as wetland mud");
            Assert.AreEqual("dirt_trail", GreyboxPbrRules.IdForGreybox(.62f, .49f, .28f), "cargo reads as dry earth");
            Assert.AreEqual("sand_dune", GreyboxPbrRules.IdForGreybox(.70f, .64f, .30f), "pale warm yellow reads as sand");
            Assert.AreEqual("sand_dune", GreyboxPbrRules.IdForGreybox(.80f, .70f, .20f),
                "strong warm yellow (.80,.70,.20) must reach sand, not the brownish dirt rule");
            Assert.AreEqual("dirt_trail", GreyboxPbrRules.IdForGreybox(.62f, .49f, .28f), "cargo brown stays dirt, not sand");
            Assert.AreEqual("dirt_trail", GreyboxPbrRules.IdForGreybox(.45f, .30f, .15f), "saddle brown stays dirt");
            Assert.AreEqual("painted_metal", GreyboxPbrRules.IdForGreybox(.10f, .15f, .35f), "dark blue reads as painted metal");
            Assert.AreEqual("snow_packed", GreyboxPbrRules.IdForGreybox(.95f, .95f, .95f), "near white reads as packed snow");
        }

        [Test]
        public void DarkTyreGreyResolvesToMatteRubberNotMetal()
        {
            Assert.AreEqual("rubber_tyre", GreyboxPbrRules.IdForGreybox(.11f, .12f, .13f),
                "tyre grey (.11,.12,.13) must be rubber, not painted metal");
            Assert.AreEqual("rubber_tyre", GreyboxPbrRules.IdForGreybox(.10f, .11f, .12f), "wheel grey is rubber too");
            var rubber = PbrCatalog.ById("rubber_tyre");
            Assert.IsNotNull(rubber);
            Assert.AreEqual(0f, rubber.MetalnessInput, 1e-6f, "rubber is non-metallic");
            Assert.GreaterOrEqual(rubber.RoughnessDry, 0.6f, "rubber is matte");
            Assert.AreNotEqual("painted_metal", GreyboxPbrRules.IdForGreybox(.11f, .12f, .13f));
        }

        [Test]
        public void BadInputsNeverEscapeTheCatalogue()
        {
            string nan = GreyboxPbrRules.IdForGreybox(float.NaN, float.NaN, float.NaN);
            string huge = GreyboxPbrRules.IdForGreybox(9f, -4f, 2f);
            Assert.IsNotNull(PbrCatalog.ById(nan));
            Assert.IsNotNull(PbrCatalog.ById(huge));
        }

        [Test]
        public void PbrCatalogValidatesCleanly()
        {
            Assert.AreEqual(0, PbrCatalog.Validate().Count, "the PBR catalogue must pass its own validation");
        }

        [Test]
        public void SceneBuilderRoutesGreyboxColoursThroughTheRule()
        {
            string source = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Editor", "SceneBuilder.cs"));
            Assert.IsTrue(source.Contains("GreyboxPbrRules.IdForGreybox"),
                "SceneBuilder must use the catalogued colour mapping");
        }
        /// <summary>
        /// Teardown and allocation guard (source-level): the per-frame wildlife and weather views own created meshes and
        /// materials, so each must declare OnDestroy, and none may pull LINQ into its runtime path.
        /// </summary>
        [Test]
        public void ViewsThatCreateResourcesTearThemDownAndAvoidLinq()
        {
            foreach (string name in new[] { "WildlifeEcosystemView.cs", "WildlifeView.cs", "WeatherStreaksView.cs" })
            {
                string source = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                    "Presentation", "VisualFidelity", name));
                Assert.IsTrue(source.Contains("void OnDestroy()"), name + " must tear down its meshes and materials");
                Assert.IsFalse(source.Contains("System.Linq"), name + " must not use LINQ on the runtime path");
            }
        }
    }
}

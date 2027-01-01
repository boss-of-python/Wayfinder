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
    /// Guards the two ways a shader can work in the editor and break only on device
    /// (KI-060 and its extension):
    ///   1. a name resolved with <c>Shader.Find</c> at run time that is not pinned into
    ///      <c>GraphicsSettings.m_AlwaysIncludedShaders</c> is stripped from the build;
    ///   2. a material fed to <c>Graphics.DrawMeshInstanced</c> without
    ///      <c>enableInstancing</c> throws every frame.
    ///
    /// Both are checked by reading the source, because neither can fail in the
    /// editor or in a stub type-check — the first has to be read off the build's
    /// always-included list and the second only throws under a real player loop.
    /// </summary>
    public class RuntimeShaderCoverageTests
    {
        /// <summary>
        /// Repository root, found the same way the content locator does it so the test
        /// works both under the headless runner and inside Unity's Test Runner.
        /// </summary>
        static string RepoRoot
        {
            get
            {
#if UNITY_5_3_OR_NEWER
                string content = Path.GetFullPath(Path.Combine(UnityEngine.Application.dataPath, "Wayfinder", "Content"));
                return Path.GetFullPath(Path.Combine(content, "..", "..", ".."));
#else
                foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
                {
                    var dir = new DirectoryInfo(start);
                    while (dir != null)
                    {
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Content")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root (Assets/Wayfinder/Content) not found");
#endif
            }
        }

        static IEnumerable<string> RuntimeSources()
        {
            string scripts = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts");
            foreach (var file in Directory.GetFiles(scripts, "*.cs", SearchOption.AllDirectories))
            {
                // Editor-only code runs in the editor, where every shader exists.
                if (file.Replace('\\', '/').Contains("/Editor/")) continue;
                if (file.Contains("/Tests/")) continue;
                yield return file;
            }
        }

        [Test]
        public void EveryRuntimeShaderNameIsInThePinCatalog()
        {
            var pattern = new Regex("Shader\\.Find\\(\\s*\"([^\"]+)\"\\s*\\)");
            var missing = new List<string>();
            int found = 0;
            foreach (var file in RuntimeSources())
            {
                foreach (Match m in pattern.Matches(File.ReadAllText(file)))
                {
                    found++;
                    string name = m.Groups[1].Value;
                    if (RuntimeShaderCatalog.Contains(name)) continue;
                    missing.Add(Path.GetFileName(file) + ": " + name);
                }
            }
            Assert.Greater(found, 0, "the scan must actually see the Shader.Find call sites");
            CollectionAssert.IsEmpty(missing,
                "add these to RuntimeShaderCatalog (Pinned, or Optional if they may legitimately be absent): " +
                string.Join(", ", missing));
        }

        [Test]
        public void CatalogPinsTheShadersTheVisualLadderNeeds()
        {
            // LEVEL 7 cones, LEVEL 8 weather, LEVEL 1 scatter, LEVEL 4-8 ground.
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.WeatherStreaks);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.SoftCone);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.InstancedLit);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.GroundLit);
            // Skybox, contact shadow, lamp lenses and wheel spray all resolve Unlit by name.
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.ProceduralSkybox);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.UrpUnlit);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.UrpSimpleLit);
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.SpritesDefault);
            CollectionAssert.DoesNotContain(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.Standard);
            CollectionAssert.Contains(RuntimeShaderCatalog.Optional, RuntimeShaderCatalog.Standard);
        }

        [Test]
        public void EveryPinnedWayfinderShaderExistsOnDisk()
        {
            string shaders = Path.Combine(RepoRoot, "Assets", "Wayfinder", "Shaders");
            // Asset file names are not derived from shader names in this project
            // (SoftCone.shader declares Wayfinder/SoftCone), so the pairs are explicit.
            var files = new[]
            {
                (Name: RuntimeShaderCatalog.SoftCone, File: "SoftCone.shader"),
                (Name: RuntimeShaderCatalog.WeatherStreaks, File: "WeatherStreaks.shader"),
                (Name: RuntimeShaderCatalog.InstancedLit, File: "WayfinderInstancedLit.shader"),
                (Name: RuntimeShaderCatalog.GroundLit, File: "WayfinderGroundLit.shader"),
                (Name: RuntimeShaderCatalog.Sky, File: "WayfinderSky.shader"),
            };
            foreach (var pair in files)
            {
                string file = Path.Combine(shaders, pair.File);
                Assert.IsTrue(File.Exists(file), "missing shader asset for " + pair.Name);
                StringAssert.Contains("Shader \"" + pair.Name + "\"", File.ReadAllText(file),
                    "the shader name inside the file must match the pinned name");
            }
        }

        [Test]
        public void GroundShaderConsumesTheWetnessRippleAndFogInputs()
        {
            string text = File.ReadAllText(
                Path.Combine(RepoRoot, "Assets", "Wayfinder", "Shaders", "WayfinderGroundLit.shader"));

            // Globals published by the driver / weather view (WetGroundApplication, WeatherStreaksView).
            foreach (var global in new[]
                     {
                         WetGroundApplication.WetnessGlobal, WetGroundApplication.DarkenGlobal,
                         WetGroundApplication.DampRoughnessGlobal, WetGroundApplication.PuddleRoughnessGlobal,
                         "_WayfinderRippleStrength",
                     })
                StringAssert.Contains(global, text, "the ground shader must consume " + global);

            // The shared height fog include, not a copy of the formula.
            StringAssert.Contains("WayfinderHeightFog.hlsl", text);
            StringAssert.Contains("ApplyWayfinderHeightFog", text);
        }

        [Test]
        public void GroundShaderIsOnlyGivenToGroundSurfaces()
        {
            foreach (var id in PbrGroundShaderRules.GroundSurfaceIds)
            {
                Assert.IsTrue(PbrGroundShaderRules.IsGroundSurface(id), id);
                Assert.IsTrue(PbrGroundShaderRules.UseGroundShader(id), id);
                Assert.IsNotNull(PbrCatalog.ById(id), "ground id must exist in the PBR catalog: " + id);
            }
            foreach (var id in PbrGroundShaderRules.NeverGroundSurfaceIds)
            {
                Assert.IsFalse(PbrGroundShaderRules.UseGroundShader(id), id + " must stay on stock URP Lit");
                Assert.IsNotNull(PbrCatalog.ById(id), "catalog id missing: " + id);
            }
            // Every catalog entry is classified one way or the other.
            foreach (var def in PbrCatalog.All)
                Assert.IsTrue(PbrGroundShaderRules.IsGroundSurface(def.Id) ||
                              PbrGroundShaderRules.IsNeverGroundSurface(def.Id),
                    "unclassified surface: " + def.Id);
        }

        [Test]
        public void EveryDrawMeshInstancedCallSiteUsesAnInstancedMaterial()
        {
            foreach (var file in RuntimeSources())
            {
                string text = File.ReadAllText(file);
                if (!text.Contains("Graphics.DrawMeshInstanced")) continue;
                string name = Path.GetFileName(file);

                // The material must be created/obtained on a path that sets enableInstancing,
                // or guarded at the call site. Both spellings are accepted, neither is
                // silently ignored.
                bool setsInstancing = text.Contains("enableInstancing");
                bool guarded = text.Contains("InstancingReady") || text.Contains("ensureInstancing");
                Assert.IsTrue(setsInstancing || guarded,
                    name + " calls Graphics.DrawMeshInstanced but never enables/guards instancing");
            }
        }
    }
}

using System.IO;
using System.Linq;
using NUnit.Framework;
using Wayfinder.Presentation;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase H5's zero-warning pass, pinned so it cannot quietly regress.
    ///
    /// <para>
    /// Two warning classes lived in this repository and both were invisible to the C# gates: three localized
    /// strings that the content validator could not see being used (because the call site went through
    /// constants), and a `CS0108` in <c>WorldStreamer</c> where a private helper shadowed
    /// <c>Object.DestroyObject</c> and every real Unity compile complained. The validator and the compiler are
    /// the real gates; these tests state the *intent* next to them.
    /// </para>
    /// </summary>
    public class ZeroWarningCleanupTests
    {
        static string RepoRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder")))
                dir = dir.Parent;
            Assert.IsNotNull(dir, "repository root not found from " + Directory.GetCurrentDirectory());
            return dir.FullName;
        }

        static string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray()));

        [Test]
        public void EveryCameraModeLabelIsALiteralLocGetOfTheRuleConstant()
        {
            // The validator only sees literal Loc.Get("key") calls, so the driver spells the keys out. This pins
            // the literals to CameraModeRules so a rename cannot make the HUD fall back to English.
            string driver = Read("Assets", "Wayfinder", "Scripts", "Presentation", "VerticalSliceDriver.cs");
            StringAssert.Contains("Loc.Get(\"hud.camera.chase\"", driver);
            StringAssert.Contains("Loc.Get(\"hud.camera.cinematic\"", driver);
            StringAssert.Contains("Loc.Get(\"hud.camera.hood\"", driver);

            Assert.AreEqual("hud.camera.chase", CameraModeRules.ChaseLabelKey);
            Assert.AreEqual("hud.camera.cinematic", CameraModeRules.CinematicLabelKey);
            Assert.AreEqual("hud.camera.hood", CameraModeRules.HoodLabelKey);
            // …and each constant's own spelling appears in the driver verbatim.
            foreach (var key in new[] { CameraModeRules.ChaseLabelKey, CameraModeRules.CinematicLabelKey, CameraModeRules.HoodLabelKey })
                StringAssert.Contains("\"" + key + "\"", driver, "the driver must spell '" + key + "' literally");
        }

        [Test]
        public void TheCameraLabelsAreTranslatedInBothLanguages()
        {
            foreach (string language in new[] { "en", "es" })
            {
                string json = Read("Assets", "Wayfinder", "Content", "loc_" + language + ".json");
                foreach (var key in new[] { "hud.camera.chase", "hud.camera.cinematic", "hud.camera.hood" })
                    StringAssert.Contains("\"" + key + "\"", json, "loc_" + language + " needs " + key);
            }
        }

        [Test]
        public void WorldStreamerDoesNotShadowObjectDestroyObject()
        {
            // CS0108: `static void DestroyObject(Object)` hid the inherited member. The helper is now
            // ReleaseUnityObject and the call site uses it; the behavioural contract is unchanged.
            string streamer = Read("Assets", "Wayfinder", "Scripts", "Platform", "WorldStreamer.cs");
            StringAssert.DoesNotContain("static void DestroyObject(", streamer);
            StringAssert.Contains("static void ReleaseUnityObject(UnityEngine.Object target)", streamer);
            StringAssert.Contains("ReleaseUnityObject(filter.sharedMesh)", streamer);
            StringAssert.Contains("if (Application.isPlaying) Destroy(target);", streamer);
            StringAssert.Contains("else DestroyImmediate(target);", streamer);
        }

        [Test]
        public void TheBuildWorkflowIsReferencedByItsLivePath()
        {
            // The old Build.yaml is disabled at the repository level; every *active* reference must name the
            // live workflow, while historical entries keep their original wording.
            string prWorkflow = Read(".github", "workflows", "android-cloud-build.yml");
            StringAssert.DoesNotContain(".github/workflows/Build.yaml keeps", prWorkflow);
            StringAssert.Contains("Build-Dual.yaml", prWorkflow);

            string map = Read("Docs", "REQUIREMENT_MAP.md");
            StringAssert.Contains("Build-Dual.yaml", map);
        }
    }
}

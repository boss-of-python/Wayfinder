using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.Simulation;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The engineering audit that followed the Phase E work: A1 (chunk mesh leak), A2 (props with no
    /// colliders), A5 (suspension travel ignored the wheel centre), A7 (two APK workflows) and A8 (stale
    /// status text). A3/A4/A6 are deliberately untouched — see Docs/IMPLEMENTATION_STATUS.md.
    /// </summary>
    public class StreamingAndRigAuditTests
    {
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
                        if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                            return dir.FullName;
                        dir = dir.Parent;
                    }
                }
                throw new DirectoryNotFoundException("repository root not found");
#endif
            }
        }

        static string Read(params string[] parts) =>
            File.ReadAllText(Path.Combine(new[] { RepoRoot }.Concat(parts).ToArray()));

        static string Script(string relative) => Read("Assets", "Wayfinder", "Scripts", relative);

        static StreamingAssetDefinition Asset(string id) => Content.StreamingAssets[id];

        // ---------------------------------------------------------------- A1: chunk mesh leak

        [Test]
        public void UnloadingAChunkDestroysItsMeshAndNeverUsesDestroyImmediateInPlayMode_A1()
        {
            string streamer = Script("Platform/WorldStreamer.cs");
            var despawn = Regex.Match(streamer, @"void DespawnChunk\(int cx, int cz\)[\s\S]*?\n        \}");
            Assert.IsTrue(despawn.Success, "DespawnChunk must exist");

            Assert.IsTrue(despawn.Value.Contains("MeshFilter"), "the per-chunk heightfield mesh must be found");
            Assert.IsTrue(despawn.Value.Contains("sharedMesh"),
                "the mesh must be released, not just the GameObject");
            Assert.IsTrue(despawn.Value.Contains("DestroyObject") || despawn.Value.Contains("Destroy("),
                "the mesh must be destroyed explicitly (A1)");
            Assert.IsFalse(Regex.IsMatch(despawn.Value, @"^\s*DestroyImmediate\(go\);", RegexOptions.Multiline) &&
                           !despawn.Value.Contains("Application.isPlaying"),
                "play mode must use Destroy, not DestroyImmediate (A1)");
            Assert.IsTrue(streamer.Contains("Application.isPlaying"),
                "the streamer must branch on play mode when destroying objects");
        }

        // ---------------------------------------------------------------- A2: solid props

        [Test]
        public void TallTreesRocksAndStructuresAreSolidWhileSmallPropsAreNot_A2()
        {
            // Real catalog entries, not invented ones.
            Assert.IsTrue(ScatterColliderRules.IsSolid(Asset("env.tree.forest_pine")), "an 8.5 m pine must stop a rig");
            Assert.IsTrue(ScatterColliderRules.IsSolid(Asset("env.rock.basalt_column_cluster")), "a basalt cluster is a wall");
            Assert.IsTrue(ScatterColliderRules.IsSolid(Asset("env.hub.home_garage")), "structures are always solid");
            Assert.IsTrue(ScatterColliderRules.IsSolid(Asset("env.landmark.watchtower")));
            Assert.IsTrue(ScatterColliderRules.IsSolid(Asset("env.hub.field_camp")));

            Assert.IsFalse(ScatterColliderRules.IsSolid(Asset("env.wetlands.reed_cluster")),
                "reeds and scrub must stay drivable, or the wetlands become impassable");
            Assert.IsFalse(ScatterColliderRules.IsSolid(Asset("env.canyon.route_signpost")));
            Assert.IsFalse(ScatterColliderRules.IsSolidCategory("prop"));
            Assert.IsFalse(ScatterColliderRules.IsSolid("tree", 1.5f), "a sapling is not an obstacle");
            Assert.IsTrue(ScatterColliderRules.IsSolid("rock", 2f));
            Assert.IsFalse(ScatterColliderRules.IsSolid(null, 0f));
            Assert.AreEqual(0f, ScatterColliderRules.HeightMeters(null), 0.001f);
        }

        [Test]
        public void TheColliderBudgetIsBoundedAndEnforced_A2()
        {
            var pine = Asset("env.tree.forest_pine");
            Assert.Greater(ScatterColliderRules.MaxSolidCollidersPerChunk, 0);
            Assert.LessOrEqual(ScatterColliderRules.MaxSolidCollidersPerChunk, 64,
                "a 256 m chunk must not carry hundreds of colliders on a phone");
            Assert.IsTrue(ScatterColliderRules.ShouldAttachCollider(pine, 0));
            Assert.IsFalse(ScatterColliderRules.ShouldAttachCollider(
                pine, ScatterColliderRules.MaxSolidCollidersPerChunk), "the budget must be enforced");
        }

        [Test]
        public void TheStreamerConsultsTheColliderRuleForScatterAndMicroPlaces_A2()
        {
            string streamer = Script("Platform/WorldStreamer.cs");
            Assert.IsTrue(streamer.Contains("ScatterColliderRules.ShouldAttachCollider"),
                "scatter colliders must go through the tested rule");
            Assert.GreaterOrEqual(Regex.Matches(streamer, "ScatterColliderRules.ShouldAttachCollider").Count, 2,
                "the scatter loop and the set-piece loop must both use it");
            Assert.IsTrue(streamer.Contains("_solidCollidersInChunk = 0"),
                "the budget is per chunk and must reset with the chunk");
        }

        // ---------------------------------------------------------------- A5: suspension centre

        [Test]
        public void SuspensionTravelIncludesTheWheelCentreOffset_A5()
        {
            // A wheel whose centre sits 0.25 m above the object origin (a clearance upgrade), radius 0.4 m,
            // 0.3 m of travel, hanging at full droop: the contact point is radius + travel below the centre.
            const float centreY = 0.25f, radius = 0.4f, travel = 0.3f;
            float restHitY = centreY - radius - travel;          // -0.45
            float extension = SuspensionMath.ExtensionMeters(restHitY, centreY, radius);
            Assert.AreEqual(travel, extension, 0.001f, "at rest the wheel is at full droop");
            Assert.AreEqual(0f, SuspensionMath.Compression01(restHitY, centreY, radius, travel), 0.001f,
                "full droop is zero compression");

            // The old formula ignored the centre, so the same resting wheel read nearly compressed.
            float oldFormula = -restHitY - radius;   // 0.05 m instead of the true 0.30 m
            Assert.AreEqual(0.05f, oldFormula, 0.001f);
            Assert.AreEqual(centreY, extension - oldFormula, 0.001f,
                "the old formula dropped exactly the wheel-centre offset (A5)");
            Assert.AreNotEqual(extension, oldFormula, "A5: the two formulas must not agree here");

            // A hit at the wheel centre means the suspension is buried: full travel, clamped to 1.
            Assert.AreEqual(-radius, SuspensionMath.ExtensionMeters(centreY, centreY, radius), 0.001f);
            Assert.AreEqual(travel, SuspensionMath.CompressionMeters(-radius, travel), 0.001f);
            Assert.AreEqual(1f, SuspensionMath.Compression01(centreY, centreY, radius, travel), 0.001f);
        }

        [Test]
        public void CompressionIsClampedAndNeverNaN_A5()
        {
            // Centre 0, radius 0.4, travel 0.3: full droop at -0.7, buried at 0.
            Assert.AreEqual(0f, SuspensionMath.Compression01(-0.7f, 0f, 0.4f, 0.3f), 0.001f, "full droop");
            Assert.AreEqual(1f, SuspensionMath.Compression01(5f, 0f, 0.4f, 0.3f), 0.001f, "clamped to full travel");

            float mid = SuspensionMath.Compression01(-0.5f, 0f, 0.4f, 0.3f);
            Assert.That(mid, Is.InRange(0f, 1f));
            Assert.AreEqual(2f / 3f, mid, 0.01f, "0.1 m extension of 0.3 m travel leaves two thirds compressed");

            Assert.AreEqual(0.15f, SuspensionMath.CompressionMeters(0.15f, 0.3f), 0.001f);
            Assert.AreEqual(0f, SuspensionMath.CompressionMeters(0.15f, 0f), 0.001f,
                "a zero travel must not divide by zero");
            Assert.IsFalse(float.IsNaN(SuspensionMath.Compression01(0f, 0f, 0f, 0f)));
        }

        // ---------------------------------------------------------------- A7: one APK workflow

        [Test]
        public void OnlyOneWorkflowBuildsAnApkOnEveryPush_A7()
        {
            string workflows = Path.Combine(RepoRoot, ".github", "workflows");
            var pushers = new List<string>();
            foreach (string file in Directory.GetFiles(workflows, "*.yml").Concat(Directory.GetFiles(workflows, "*.yaml")))
            {
                string text = File.ReadAllText(file);
                bool buildsApk = text.Contains("buildMethod") || text.Contains("Build Android") ||
                                 text.Contains("Wayfinder-dev.apk");
                bool pushTriggered = Regex.IsMatch(text, @"(?m)^\s{0,4}push:");
                bool mainOnly = Regex.IsMatch(text, @"(?m)^\s{4,8}-\s+(main|master)\s*$");
                if (buildsApk && pushTriggered && mainOnly && text.Contains("- 'arena/**'"))
                    pushers.Add(Path.GetFileName(file));
                if (buildsApk && pushTriggered && mainOnly && !text.Contains("pull_request:"))
                    pushers.Add(Path.GetFileName(file));
            }

            Assert.LessOrEqual(pushers.Distinct().Count(), 1,
                "two workflows building an APK on every push to main wastes runners (A7): " +
                string.Join(", ", pushers.Distinct()));
        }

        // ---------------------------------------------------------------- A8: stale status text

        [Test]
        public void NoSourceHeaderStillClaimsTheCodeIsUncompiled_A8()
        {
            var offenders = new List<string>();
            foreach (string file in Directory.GetFiles(
                         Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts"), "*.cs", SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                if (text.Contains("uncompiled/unverified in Unity", StringComparison.Ordinal))
                    offenders.Add(Path.GetFileName(file));
            }

            CollectionAssert.IsEmpty(offenders,
                "these files still say they are uncompiled, but the 12-assembly type check and the CI APK " +
                "build compile them (A8): " + string.Join(", ", offenders));
        }

        [Test]
        public void TheKnownIssuesNoLongerClaimTheStreamingHostIsMissing_A8()
        {
            string issues = Read("Docs", "KNOWN_ISSUES.md");
            Assert.IsTrue(issues.Contains("WorldStreamer.cs"),
                "KI-037 must name the host that now exists");
            Assert.IsFalse(issues.Contains("does not exist. Addressables handle release"),
                "KI-037's stale 'does not exist' wording must be gone");
        }
    }
}

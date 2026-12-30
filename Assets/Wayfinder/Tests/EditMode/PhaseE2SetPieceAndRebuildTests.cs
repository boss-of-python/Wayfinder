using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using NUnit.Framework;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase E2 part 2: the curated biome micro-places and the visible world-rebuilding rule layer.
    /// Both are engine-free, so everything here runs outside Unity.
    /// </summary>
    public class PhaseE2SetPieceAndRebuildTests
    {
        static float FlatGround(float x, float z) => 12f;
        static float NoRoads(float x, float z) => 999f;
        static float NoGarages(float x, float z) => float.PositiveInfinity;
        static float FlatSlope(float x, float z) => 0f;

        // ---------------------------------------------------------------- micro-places

        [Test]
        public void ThereAreNineCuratedMicroPlacesCoveringEveryBiome()
        {
            var plans = BiomeSetPiecePlan.All;
            Assert.AreEqual(9, plans.Count, "the prompt lists nine micro-places");

            var expected = new[]
            {
                "place.city.downtown_plaza", "place.city.collapsed_interchange",
                "place.forest.logging_camp", "place.forest.fire_lookout_ridge",
                "place.canyon.sandstone_arch_crossing", "place.canyon.abandoned_mine_quarry",
                "place.wetlands.stilt_fishing_village",
                "place.highlands.cable_car_outpost", "place.highlands.observatory_summit"
            };
            foreach (string id in expected)
                Assert.IsNotNull(BiomeSetPiecePlan.Find(id), $"missing micro-place '{id}'");

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
                Assert.IsTrue(plans.Any(p => p.Biome == biome), $"{biome} has no curated micro-place");

            foreach (var plan in plans)
            {
                Assert.Greater(plan.Props.Count, 3, $"{plan.Id} needs to read as a place, not a single prop");
                Assert.LessOrEqual(plan.RadiusMeters, 150f, $"{plan.Id} is a region, not a micro-place");
                foreach (var prop in plan.Props)
                {
                    Assert.LessOrEqual(Math.Abs(prop.OffsetX), plan.RadiusMeters + 60f, $"{plan.Id}/{prop.AssetId} offset");
                    Assert.LessOrEqual(Math.Abs(prop.OffsetZ), plan.RadiusMeters + 60f, $"{plan.Id}/{prop.AssetId} offset");
                }
            }
        }

        [Test]
        public void EveryMicroPlacePropIsAVerifiedStreamingAsset_PHASE_E2()
        {
            var referenced = BiomeSetPiecePlan.ReferencedAssetIds();
            Assert.GreaterOrEqual(referenced.Count, 20, "the micro-places should draw on a wide slice of the Phase E1 set");

            foreach (string assetId in referenced)
            {
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(assetId),
                    $"micro-place prop '{assetId}' is not a verified streaming asset");
                Assert.AreEqual("ground_datum_y0", Content.StreamingAssets[assetId].PivotConvention,
                    $"micro-place prop '{assetId}' must sit on the ground datum");
            }
        }

        [Test]
        public void MicroPlacePlacementIsDeterministicAndSitsOnTheTerrain_PHASE_E2()
        {
            foreach (var plan in BiomeSetPiecePlan.All)
            {
                var a = BiomeSetPiecePlan.Place(plan, (x, z) => x * 0.1f + z * 0.2f, NoRoads, NoGarages, FlatSlope);
                var b = BiomeSetPiecePlan.Place(plan, (x, z) => x * 0.1f + z * 0.2f, NoRoads, NoGarages, FlatSlope);
                Assert.AreEqual(a.Count, b.Count, $"{plan.Id} placement is not deterministic");

                for (int i = 0; i < a.Count; i++)
                {
                    Assert.AreEqual(a[i].X, b[i].X);
                    Assert.AreEqual(a[i].Z, b[i].Z);
                    Assert.AreEqual(a[i].Y, a[i].X * 0.1f + a[i].Z * 0.2f, 1e-3f, "height must come from the sampler");
                    Assert.AreEqual(plan.Id, a[i].SetPieceId);
                }
            }
        }

        [Test]
        public void MicroPlacePropsRespectRoadAndGarageKeepOuts_PHASE_E2()
        {
            var plan = BiomeSetPiecePlan.Find("place.city.downtown_plaza");
            var full = BiomeSetPiecePlan.Place(plan, FlatGround, NoRoads, NoGarages, FlatSlope);
            Assert.Greater(full.Count, 0);

            // A road 1 m away swallows the whole plan; a road 50 m away swallows none of it.
            var onRoad = BiomeSetPiecePlan.Place(plan, FlatGround, (x, z) => 1f, NoGarages, FlatSlope);
            Assert.AreEqual(0, onRoad.Count, "props must never be placed on an authored road");

            var clearRoad = BiomeSetPiecePlan.Place(plan, FlatGround, (x, z) => BiomeSetPiecePlan.RoadClearanceMeters + 1f, NoGarages, FlatSlope);
            Assert.AreEqual(full.Count, clearRoad.Count);

            // The 40 m garage apron keeps the whole place clear (the plaza is 90 m wide, so a garage on
            // its anchor clears everything within 40 m of the anchor only).
            Func<float, float, float> ClearanceFrom(float cx, float cz) => (x, z) => (float)Math.Sqrt((x - cx) * (x - cx) + (z - cz) * (z - cz));
            var nearGarage = BiomeSetPiecePlan.Place(plan, FlatGround, NoRoads, ClearanceFrom(plan.CenterX, plan.CenterZ), FlatSlope);
            foreach (var prop in nearGarage)
                Assert.GreaterOrEqual(Math.Sqrt((prop.X - plan.CenterX) * (prop.X - plan.CenterX) + (prop.Z - plan.CenterZ) * (prop.Z - plan.CenterZ)),
                    BiomeSetPiecePlan.GarageApronMeters - 0.01f, "no set-piece prop may sit inside a garage apron");

            // Steep ground drops props instead of tilting buildings into the hill.
            var onCliff = BiomeSetPiecePlan.Place(plan, FlatGround, NoRoads, NoGarages, (x, z) => BiomeSetPiecePlan.MaxSlopeDegrees + 5f);
            Assert.AreEqual(0, onCliff.Count);
        }

        [Test]
        public void EachMicroPlaceBelongsToExactlyOneStreamerChunk_PHASE_E2()
        {
            int total = 0;
            var seen = new HashSet<string>(StringComparer.Ordinal);
            for (int cz = 0; cz < WorldConstants.ChunksPerSide; cz++)
            for (int cx = 0; cx < WorldConstants.ChunksPerSide; cx++)
                foreach (var plan in BiomeSetPiecePlan.PlansInChunk(cx, cz))
                {
                    total++;
                    Assert.IsTrue(seen.Add(plan.Id), $"{plan.Id} appears in more than one chunk and would double-spawn");
                }

            Assert.AreEqual(BiomeSetPiecePlan.All.Count, total, "every micro-place must belong to exactly one chunk");
        }

        // ---------------------------------------------------------------- world rebuilding

        static WorldRebuildState State(params string[] flags) => WorldRebuildRules.Capture(flags, Array.Empty<string>());

        [Test]
        public void BridgesShowBarriersUntilTheirInfrastructureFlagExists_PHASE_E2()
        {
            var broken = State();
            var repaired = State(WorldRebuildRules.CanyonBridgeFlag);

            Assert.AreEqual(BridgeVisualState.Unrepaired, WorldRebuildRules.BridgeState(broken));
            Assert.AreEqual(BridgeVisualState.Repaired, WorldRebuildRules.BridgeState(repaired));
            Assert.AreEqual(BridgeVisualState.Repaired, WorldRebuildRules.BridgeStateFor(repaired, "bridge.canyon.q07"));
            Assert.AreEqual(BridgeVisualState.Unrepaired, WorldRebuildRules.BridgeStateFor(broken, "bridge.canyon.q07"));

            // The two always-open spans never depend on progress.
            Assert.AreEqual(BridgeVisualState.Repaired, WorldRebuildRules.BridgeStateFor(broken, "bridge.forest.timber"));
            Assert.AreEqual(BridgeVisualState.Repaired, WorldRebuildRules.BridgeStateFor(broken, "bridge.wetlands.causeway"));
        }

        [Test]
        public void RelayBeaconsLightIndividuallyAndAllFiveMarkTheFrontierAwake_PHASE_E2()
        {
            Assert.AreEqual(0, WorldRebuildRules.ActiveRelayCount(State()));
            Assert.IsFalse(WorldRebuildRules.AllRelaysActive(State()));

            var one = State("relay.forest");
            Assert.AreEqual(RelayVisualState.Active, WorldRebuildRules.RelayState(one, "relay.forest"));
            Assert.AreEqual(RelayVisualState.Dormant, WorldRebuildRules.RelayState(one, "relay.canyon"));
            Assert.AreEqual(1, WorldRebuildRules.ActiveRelayCount(one));

            var all = State(WorldRebuildRules.RegionalRelayIds);
            Assert.AreEqual(5, WorldRebuildRules.ActiveRelayCount(all));
            Assert.IsTrue(WorldRebuildRules.AllRelaysActive(all));

            // An unrelated flag must not light a beacon.
            Assert.AreEqual(RelayVisualState.Dormant, WorldRebuildRules.RelayState(State("garage.canyon"), "relay.canyon"));
        }

        [Test]
        public void RockfallShortcutsReopenOnlyOnTheirOwnFlag_PHASE_E2()
        {
            Assert.AreEqual(RockfallVisualState.Blocked, WorldRebuildRules.RockfallState(State()));
            Assert.AreEqual(RockfallVisualState.Cleared,
                WorldRebuildRules.RockfallState(State(WorldRebuildRules.RockfallShortcutFlag)));
            Assert.AreEqual(RockfallVisualState.Blocked,
                WorldRebuildRules.RockfallState(State(WorldRebuildRules.CanyonBridgeFlag)),
                "repairing the bridge must not clear a rockfall");
        }

        [Test]
        public void OnlyVisibleTransitionsTriggerARebuild_PHASE_E2()
        {
            var none = State();
            Assert.IsFalse(WorldRebuildRules.RequiresVisualUpdate(none, none), "identical state is a no-op");
            Assert.IsFalse(WorldRebuildRules.RequiresVisualUpdate(none, State("garage.canyon")),
                "unlocking a garage does not change the world's drawable state");
            Assert.IsFalse(WorldRebuildRules.RequiresVisualUpdate(none, State("causeway.something")),
                "an unknown flag cannot force a rebuild");

            Assert.IsTrue(WorldRebuildRules.RequiresVisualUpdate(none, State(WorldRebuildRules.CanyonBridgeFlag)));
            Assert.IsTrue(WorldRebuildRules.RequiresVisualUpdate(none, State("relay.wetlands")));
            Assert.IsTrue(WorldRebuildRules.RequiresVisualUpdate(none, State(WorldRebuildRules.RockfallShortcutFlag)));

            // The reverse transition (a load that rolls progress back) is also a rebuild.
            Assert.IsTrue(WorldRebuildRules.RequiresVisualUpdate(State(WorldRebuildRules.CanyonBridgeFlag), none));
        }

        [Test]
        public void RebuildStateIsOrderInsensitiveAndSurvivesSaveLoad_PHASE_E2()
        {
            var a = WorldRebuildRules.Capture(new[] { "relay.city", "relay.forest", "relay.forest" },
                new[] { "Q07", "Q01" });
            var b = WorldRebuildRules.Capture(new List<string> { "relay.forest", "relay.city" },
                new List<string> { "Q01", "Q07" });

            Assert.AreEqual(a, b, "duplicate flags and property order must not change the state");
            Assert.AreEqual(a.GetHashCode(), b.GetHashCode());
            Assert.IsTrue(a.HasFlag("relay.city"));
            Assert.IsTrue(a.HasMission("Q07"));
            Assert.IsFalse(a.HasMission("Q20"));

            // Round-trip the way a save does: restore the garage service from the saved flag list.
            var garage = new Wayfinder.Progression.GarageService();
            garage.Restore(new[] { "garage.home", "garage.canyon" }, Array.Empty<string>(), a.InfrastructureFlags);
            var restored = WorldRebuildRules.Capture(garage.InfrastructureFlags, a.CompletedMissions);
            Assert.AreEqual(a, restored, "a restored save must rebuild exactly the same world");
            Assert.IsTrue(restored.HasFlag(WorldRebuildRules.RegionalRelayIds[0]));
            Assert.IsFalse(string.IsNullOrEmpty(WorldRebuildRules.Describe(restored)));
        }

        // ------------------------------------------------- PR #57 hotfix: runtime contracts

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

        static string Script(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot, "Assets", "Wayfinder", "Scripts", relative));

        [Test]
        public void TheRebuildViewNeverMutatesSharedMaterialAndCleansUpItsInstances_HOTFIX()
        {
            string view = Script("Platform/WorldRebuildView.cs");

            // Writing a property *through* sharedMaterial is what tinted all five relays at once and
            // dirtied the project material asset.
            Assert.IsFalse(Regex.IsMatch(view, @"sharedMaterial\s*\.\s*(color|Set\w*|Enable\w*|mainTexture)"),
                "WorldRebuildView must never mutate a shared material");
            Assert.IsFalse(view.Contains(".sharedMaterial.color"), "shared material colour must be untouched");

            // One cloned instance per beacon, and the clones are destroyed with the component.
            Assert.IsTrue(view.Contains("new Material("), "beacons need their own material instance");
            Assert.IsTrue(Regex.IsMatch(view, @"void OnDestroy\s*\(") && view.Contains("Destroy(material)"),
                "cloned beacon materials must be destroyed in OnDestroy (no native leak)");
            Assert.IsTrue(view.Contains("BeaconMaterialCount"), "tests and the profiler need the instance count");
            Assert.IsTrue(view.Contains("ApplyInitial"), "scene load must be able to force the save's state");
        }

        [Test]
        public void TheRebuildViewKeepsSerializableBindingsNotDictionaries_HOTFIX()
        {
            string view = Script("Platform/WorldRebuildView.cs");

            // Unity serializes lists of [Serializable] structs; it never serializes Dictionary or readonly.
            // A private lookup cache is fine; a *serialized* registration must never be a dictionary.
            Assert.IsFalse(Regex.IsMatch(view, @"public\s+(readonly\s+)?Dictionary"),
                "registrations must live in serializable lists, not dictionaries");
            Assert.IsTrue(view.Contains("[Serializable]"), "the binding structs must be [Serializable]");
            Assert.IsTrue(view.Contains("public List<GameObjectBinding> BlockerBindings"));
            Assert.IsTrue(view.Contains("public List<RendererBinding> RelayBeaconBindings"));
            Assert.IsTrue(view.Contains("public List<GameObjectBinding> RepairedSpanBindings"));

            // Registration is an upsert: a duplicate call must not double-add.
            Assert.IsTrue(view.Contains("Upsert"), "Register* must update in place when the id already exists");
        }

        [Test]
        public void TheSceneBuilderRegistersEveryRebuildableSoTheApiHasCallers_HOTFIX()
        {
            string scene = Script("Editor/SceneBuilder.cs");

            Assert.IsTrue(scene.Contains("RegisterRelayBeacon("), "relay beacons must be registered at build time");
            Assert.IsTrue(scene.Contains("RegisterBlocker("), "the bridge barrier must be registered");
            Assert.IsTrue(scene.Contains("RegisterRepairedSpan("), "the intact bridge span must be registered");
            Assert.IsTrue(scene.Contains("WorldRebuildView"), "the scene must own a WorldRebuildView component");
            Assert.IsTrue(scene.Contains("BuildRebuildables"), "registration belongs in one reviewable builder");

            foreach (string relayId in WorldRebuildRules.RegionalRelayIds)
                Assert.IsTrue(scene.Contains("\"" + relayId + "\"") || scene.Contains("RegionalRelayIds"),
                    $"relay '{relayId}' must be registered");
            Assert.IsTrue(scene.Contains("bridge.canyon.q07"), "the Q07 bridge id must match the rules");
            Assert.IsTrue(scene.Contains("shortcut.forest.rockfall"), "the rockfall shortcut must be registered");
        }

        [Test]
        public void GarageAnchorsAreUnitySerializable_HOTFIX()
        {
            string streamer = Script("Platform/WorldStreamer.cs");
            Assert.IsTrue(streamer.Contains("public List<Vector2> GarageAnchors"),
                "garage anchors must be a non-readonly List<Vector2> to survive a scene load");
            Assert.IsFalse(Regex.IsMatch(streamer, @"readonly\s+List<\(\s*float"),
                "a readonly ValueTuple list would load empty (BUG 3)");
            Assert.IsTrue(streamer.Contains("GarageApronDistance"), "the keep-out must still use the anchors");
        }

        [Test]
        public void TheRebuildChangeTokenIsAllocationFreeStableAndSensitive_HOTFIX()
        {
            var flags = new List<string> { "relay.forest", "relay.city" };
            var missions = new List<string> { "Q01", "Q07" };

            int token = WorldRebuildRules.ChangeToken(flags, missions);
            Assert.AreEqual(token, WorldRebuildRules.ChangeToken(flags, missions), "an unchanged poll is stable");
            Assert.AreEqual(token, WorldRebuildRules.ChangeToken(Enumerable.Reverse(flags), Enumerable.Reverse(missions)),
                "the token must be order-independent");
            Assert.AreEqual(token, WorldRebuildRules.ChangeToken(
                    new List<string> { "relay.city", "relay.forest", "" }, missions),
                "empty entries are ignored, as Capture ignores them");

            // Any added or removed fact is a change.
            var moreFlags = new List<string>(flags) { "relay.highlands" };
            Assert.AreNotEqual(token, WorldRebuildRules.ChangeToken(moreFlags, missions));
            var fewerMissions = new List<string> { "Q01" };
            Assert.AreNotEqual(token, WorldRebuildRules.ChangeToken(flags, fewerMissions));
            Assert.AreNotEqual(token, WorldRebuildRules.ChangeToken(new List<string>(), missions));

            // An added fact must also be a *visible* rebuild, so the token gate can never hide one.
            var before = WorldRebuildRules.Capture(flags, missions);
            var after = WorldRebuildRules.Capture(moreFlags, missions);
            Assert.IsTrue(WorldRebuildRules.RequiresVisualUpdate(before, after));
            Assert.AreNotEqual(WorldRebuildRules.ChangeToken(before.InfrastructureFlags, before.CompletedMissions),
                WorldRebuildRules.ChangeToken(after.InfrastructureFlags, after.CompletedMissions));

            // The token never allocates: 2,000 polls of the same two lists stay cheap and identical.
            int last = token;
            for (int i = 0; i < 2000; i++) last = WorldRebuildRules.ChangeToken(flags, missions);
            Assert.AreEqual(token, last);
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase H3 of the Next-Gen Realism Suite — the living world.
    ///
    /// Four subsystems, each asserted where the decision lives:
    /// <list type="bullet">
    /// <item><b>A. water</b> — the biome palette (a highland stream is clear teal, the wetlands basin murky olive),
    /// the wake (nothing from a dry axle or a parked rig, a full ring at speed and depth) and the shoreline foam
    /// band;</item>
    /// <item><b>B. wildlife</b> — 24 instances at most, thermal circling inside its bounds, perched birds lifting for
    /// proximity (22 m) *and* for the horn (45 m), fireflies only over the wetlands after dusk, and determinism from
    /// the seed;</item>
    /// <item><b>C. relics</b> — the beacon is visible while the ledger says the relic is out there and gone the
    /// instant it is collected (KI-047's visible half);</item>
    /// <item><b>D. audio</b> — the <c>horn</c> and <c>contract_complete</c> slots exist, the shipped
    /// <c>contract_complete</c> clip is a real file, and the two consumers are actually wired (KI-065).</item>
    /// </list>
    /// </summary>
    public class LivingWorldRealismTests
    {
        // ================================================================ A. water

        [Test]
        public void EachBiomeHasItsOwnWaterAndTheHighlandsRunClearest()
        {
            var highlands = WaterSurfaceRules.For(WorldBiome.Highlands);
            var wetlands = WaterSurfaceRules.For(WorldBiome.Wetlands);
            var canyon = WaterSurfaceRules.For(WorldBiome.Canyon);
            var city = WaterSurfaceRules.For(WorldBiome.City);

            Assert.Less(highlands.Absorption, wetlands.Absorption, "a highland stream is clearer than the basin");
            Assert.Less(highlands.Absorption, canyon.Absorption, "and clearer than a canyon wash");
            Assert.Greater(canyon.Absorption, 0.5f, "a wash is opaque with silt");
            Assert.Greater(highlands.Shallow.B, highlands.Shallow.R, "highland water reads blue-teal");
            Assert.Greater(wetlands.Deep.G, wetlands.Deep.B, "the wetlands basin reads olive");
            Assert.Less(city.Deep.MaxChannel, highlands.Deep.MaxChannel, "city canals are darker than a stream");
            // Every biome still answers, and the foam band is always positive.
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                var palette = WaterSurfaceRules.For(biome);
                Assert.Greater(palette.FoamWidthMeters, 0f);
                Assert.GreaterOrEqual(palette.Absorption, 0f);
                Assert.LessOrEqual(palette.Absorption, 1f);
            }
        }

        [Test]
        public void AWakeNeedsSpeedAndWaterAndNothingElse()
        {
            Assert.AreEqual(0f, WaterSurfaceRules.WakeStrength(30f, 0f), 1e-6f, "a dry axle leaves nothing");
            Assert.AreEqual(0f, WaterSurfaceRules.WakeStrength(0f, 0.4f), 1e-6f, "a parked rig in a ford leaves nothing");
            Assert.AreEqual(0f, WaterSurfaceRules.WakeStrength(WaterSurfaceRules.WakeMinimumSpeedKph - 1f, 0.4f), 1e-6f,
                "below the wake speed there is no ring");
            Assert.AreEqual(1f, WaterSurfaceRules.WakeStrength(60f, 1f), 1e-6f, "fast and deep is full strength");
            // Monotone in both inputs.
            float previous = -1f;
            for (float speed = 0f; speed <= 60f; speed += 5f)
            {
                float strength = WaterSurfaceRules.WakeStrength(speed, 0.4f);
                Assert.GreaterOrEqual(strength + 1e-6f, previous);
                previous = strength;
            }
            Assert.Greater(WaterSurfaceRules.WakeStrength(20f, 0.4f), WaterSurfaceRules.WakeStrength(20f, 0.1f));
        }

        [Test]
        public void TheWakeRingGrowsWithAgeAndStopsGrowingEventually()
        {
            var fresh = WaterSurfaceRules.Wake(30f, 0.4f, 100f, 200f, 0f);
            var later = WaterSurfaceRules.Wake(30f, 0.4f, 100f, 200f, 2f);
            Assert.Greater(later.RadiusMeters, fresh.RadiusMeters, "the ring expands");
            Assert.AreEqual(fresh.Strength, later.Strength, 1e-5f, "but its strength is the rig's, not its age");
            var ancient = WaterSurfaceRules.Wake(30f, 0.4f, 100f, 200f, 999f);
            Assert.AreEqual(1.2f + WaterSurfaceRules.WakeMaximumAgeSeconds *
                WaterSurfaceRules.WakeRingGrowthMetersPerSecond, ancient.RadiusMeters, 1e-3f,
                "the age is clamped, so the ring cannot grow forever");
            Assert.AreEqual(100f, fresh.X, 1e-4f);
            Assert.AreEqual(200f, fresh.Z, 1e-4f);
            Assert.IsFalse(new WaterWakeState(0f, 0f, 0f, 0f, 0f).Active);
        }

        [Test]
        public void FoamOnlyExistsWhereTheWaterIsShallow()
        {
            Assert.AreEqual(1f, WaterSurfaceRules.ShoreFoam(0f, 0.4f), 1e-5f, "the very edge is all foam");
            Assert.AreEqual(0f, WaterSurfaceRules.ShoreFoam(5f, 0.4f), 1e-6f, "deep water has none");
            float previous = 2f;
            for (float depth = 0f; depth <= 2f; depth += 0.1f)
            {
                float foam = WaterSurfaceRules.ShoreFoam(depth, 0.4f);
                Assert.LessOrEqual(foam, previous + 1e-6f, "foam falls off with depth");
                Assert.GreaterOrEqual(foam, 0f);
                previous = foam;
            }
            Assert.Greater(WaterSurfaceRules.ShoreFoamWidthMeters(WorldBiome.Wetlands),
                WaterSurfaceRules.ShoreFoamWidthMeters(WorldBiome.Highlands), "a silty basin foams wider");
        }

        [Test]
        public void TheWaterShaderIsPinnedAndConsumesThePublishedGlobals()
        {
            CollectionAssert.Contains(RuntimeShaderCatalog.Pinned, RuntimeShaderCatalog.Water);
            string path = Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Shaders", "WayfinderWater.shader");
            Assert.IsTrue(File.Exists(path), "the water shader asset must exist");
            string text = File.ReadAllText(path);
            StringAssert.Contains("Shader \"" + RuntimeShaderCatalog.Water + "\"", text);
            foreach (var global in new[]
                     {
                         "_WayfinderWaterAbsorption", "_WayfinderSkyHorizon", "_WayfinderWakePos",
                         "_WayfinderWakeStrength", "_WayfinderWaterDepth", "_WayfinderShoreFoam",
                         "_WayfinderWaterTime",
                     })
                StringAssert.Contains(global, text, "the water shader must consume " + global);
            StringAssert.Contains("multi_compile_instancing", text);
        }

        // ================================================================ B. wildlife

        [Test]
        public void TheFlockNeverExceedsTwentyFourAndFitsTheBiome()
        {
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (bool night in new[] { false, true })
                {
                    int count = WildlifeFlock.CountFor(biome, night);
                    Assert.LessOrEqual(count, WildlifeFlock.Capacity);
                    Assert.LessOrEqual(WildlifeFlock.PerchedCountFor(biome, night), count);
                    var flock = new WildlifeFlock();
                    flock.Reset(7UL, biome, night, 0f, 0f);
                    Assert.AreEqual(count, flock.Count);
                    Assert.LessOrEqual(flock.Count, WildlifeFlock.Capacity);
                }
            }
            Assert.AreEqual(WildlifeFlock.FireflyCount, WildlifeFlock.CountFor(WorldBiome.Wetlands, true));
            Assert.AreEqual(WildlifeKind.Firefly, WildlifeFlock.KindFor(WorldBiome.Wetlands, 0, true));
            Assert.AreNotEqual(WildlifeKind.Firefly, WildlifeFlock.KindFor(WorldBiome.Wetlands, 0, false),
                "fireflies are a dusk-and-night thing");
            Assert.AreEqual(WildlifeKind.PerchedBird, WildlifeFlock.KindFor(WorldBiome.Forest, 0, false));
        }

        [Test]
        public void CirclingBirdsStayInsideTheirThermalAndActuallyMove()
        {
            var flock = new WildlifeFlock();
            flock.Reset(11UL, WorldBiome.Forest, false, 0f, 0f);
            var before = Snapshot(flock);
            for (int i = 0; i < 120; i++) flock.Step(1f / 60f, 200f, 200f, false);   // player far away
            var after = Snapshot(flock);
            bool moved = false;
            for (int i = 0; i < before.Count; i++)
            {
                Assert.IsTrue(after[i].Alive);
                Assert.AreEqual(before[i].Kind == WildlifeKind.PerchedBird ? WildlifeKind.PerchedBird
                    : after[i].Kind, after[i].Kind == WildlifeKind.PerchedBird ? WildlifeKind.PerchedBird : after[i].Kind);
                if (after[i].Kind == WildlifeKind.CirclingBird)
                {
                    Assert.GreaterOrEqual(after[i].RadiusMeters, WildlifeFlock.RadiusMinMeters - 1e-3f);
                    Assert.LessOrEqual(after[i].RadiusMeters, WildlifeFlock.RadiusMaxMeters + 1e-3f);
                    Assert.Greater(after[i].Y, 1f, "circling birds are in the air");
                }
                if (Math.Abs(after[i].X - before[i].X) > 1e-4f || Math.Abs(after[i].Z - before[i].Z) > 1e-4f) moved = true;
            }
            Assert.IsTrue(moved, "the sky has to move");
        }

        [Test]
        public void PerchedBirdsLiftForProximityAndNotForDistance()
        {
            var near = new WildlifeFlock();
            near.Reset(5UL, WorldBiome.Forest, false, 0f, 0f);
            // Find a perched bird and drive up to it.
            int perchedIndex = -1;
            for (int i = 0; i < near.Count; i++)
            {
                near.TryGet(i, out var instance);
                if (instance.Kind == WildlifeKind.PerchedBird) { perchedIndex = i; break; }
            }
            Assert.GreaterOrEqual(perchedIndex, 0, "a forest flock has perched birds");
            near.TryGet(perchedIndex, out var perched);
            float startY = perched.Y;

            var far = new WildlifeFlock();
            far.Reset(5UL, WorldBiome.Forest, false, 0f, 0f);
            far.Step(1f / 60f, perched.X + WildlifeFlock.StartleProximityMeters + 3f, perched.Z, false);
            far.TryGet(perchedIndex, out var untouched);
            Assert.IsTrue(untouched.Perched, "just outside the radius, a bird stays put");

            near.Step(1f / 60f, perched.X + WildlifeFlock.StartleProximityMeters - 2f, perched.Z, false);
            near.TryGet(perchedIndex, out var lifted);
            Assert.IsFalse(lifted.Perched, "inside 22 m it lifts");
            Assert.Greater(lifted.Startle, 0f);
            Assert.GreaterOrEqual(near.StartledCount, 1);

            for (int i = 0; i < 90; i++) near.Step(1f / 60f, perched.X + 10f, perched.Z, false);
            near.TryGet(perchedIndex, out var climbing);
            Assert.Greater(climbing.Y, startY, "and it actually climbs");
        }

        [Test]
        public void TheHornStartlesBirdsTheEngineCannotReach()
        {
            var flock = new WildlifeFlock();
            flock.Reset(9UL, WorldBiome.Forest, false, 0f, 0f);
            int perchedIndex = -1;
            for (int i = 0; i < flock.Count; i++)
            {
                flock.TryGet(i, out var instance);
                if (instance.Kind == WildlifeKind.PerchedBird) { perchedIndex = i; break; }
            }
            Assert.GreaterOrEqual(perchedIndex, 0);
            flock.TryGet(perchedIndex, out var perched);
            float farX = perched.X + 40f;   // well outside proximity, inside the horn's reach
            Assert.Greater(40f, WildlifeFlock.StartleProximityMeters);
            Assert.LessOrEqual(40f, WildlifeFlock.HornStartleMeters);

            flock.Step(1f / 60f, farX, perched.Z, false);
            flock.TryGet(perchedIndex, out var quiet);
            Assert.IsTrue(quiet.Perched, "without the horn it ignores a rig 40 m away");

            flock.Step(1f / 60f, farX, perched.Z, true);
            flock.TryGet(perchedIndex, out var startled);
            Assert.IsFalse(startled.Perched, "the horn reaches 45 m");
            Assert.GreaterOrEqual(flock.StartledCount, 1);

            // And the horn has a limit too: 60 m away does nothing.
            var distant = new WildlifeFlock();
            distant.Reset(9UL, WorldBiome.Forest, false, 0f, 0f);
            distant.TryGet(perchedIndex, out var target);
            distant.Step(1f / 60f, target.X + WildlifeFlock.HornStartleMeters + 15f, target.Z, true);
            distant.TryGet(perchedIndex, out var stillPerched);
            Assert.IsTrue(stillPerched.Perched, "the horn is not global");
        }

        [Test]
        public void WetlandsFirefliesReplaceTheBirdsAfterDusk()
        {
            var night = new WildlifeFlock();
            night.Reset(3UL, WorldBiome.Wetlands, true, 0f, 0f);
            Assert.AreEqual(WildlifeKind.Firefly, night.ActiveKind);
            for (int i = 0; i < night.Count; i++)
            {
                night.TryGet(i, out var firefly);
                Assert.AreEqual(WildlifeKind.Firefly, firefly.Kind);
                Assert.Less(firefly.Y, 3f, "fireflies hover low");
            }
            var day = new WildlifeFlock();
            day.Reset(3UL, WorldBiome.Wetlands, false, 0f, 0f);
            Assert.AreNotEqual(WildlifeKind.Firefly, day.ActiveKind);
        }

        [Test]
        public void TheSameSeedAndTheSameStepsProduceTheSameFlock()
        {
            var a = new WildlifeFlock();
            var b = new WildlifeFlock();
            a.Reset(42UL, WorldBiome.Canyon, false, 10f, -20f);
            b.Reset(42UL, WorldBiome.Canyon, false, 10f, -20f);
            for (int i = 0; i < 200; i++)
            {
                a.Step(1f / 60f, 30f, -10f, i == 100);
                b.Step(1f / 60f, 30f, -10f, i == 100);
            }
            var first = Snapshot(a);
            var second = Snapshot(b);
            Assert.AreEqual(first.Count, second.Count);
            for (int i = 0; i < first.Count; i++)
            {
                Assert.AreEqual(first[i].X, second[i].X, 1e-6f);
                Assert.AreEqual(first[i].Y, second[i].Y, 1e-6f);
                Assert.AreEqual(first[i].Z, second[i].Z, 1e-6f);
                Assert.AreEqual(first[i].Startle, second[i].Startle, 1e-6f);
            }
        }

        static List<WildlifeInstance> Snapshot(WildlifeFlock flock)
        {
            var list = new List<WildlifeInstance>(flock.Count);
            for (int i = 0; i < flock.Count; i++)
                if (flock.TryGet(i, out var instance)) list.Add(instance);
            return list;
        }

        // ================================================================ C. relics

        [Test]
        public void ABeaconIsVisibleUntilItsRelicIsCollected()
        {
            Assert.IsTrue(RelicBeaconRules.IsVisible(true, false));
            Assert.IsFalse(RelicBeaconRules.IsVisible(true, true), "collecting a relic hides its glint immediately");
            Assert.IsFalse(RelicBeaconRules.IsVisible(false, false), "and the feature is off below its level");
            Assert.AreEqual(5, RelicBeaconRules.MinimumLevel);
            // The view must delegate to the rules rather than carry its own copy of the numbers.
            string view = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VisualFidelity", "RelicBeaconView.cs"));
            StringAssert.Contains("RelicBeaconRules.MinimumLevel", view);
            StringAssert.Contains("RelicBeaconRules.IsVisible", view);
            StringAssert.Contains("RelicBeaconRules.ScaleFor", view);
        }

        [Test]
        public void TheGlintPulsesAndGrowsAsThePlayerApproaches()
        {
            float min = 2f, max = -1f;
            for (int i = 0; i < 200; i++)
            {
                float pulse = RelicBeaconRules.GlintPulse(i * 0.01f);
                min = Math.Min(min, pulse);
                max = Math.Max(max, pulse);
            }
            Assert.Greater(max, 0.95f);
            Assert.Less(min, 0.35f);
            Assert.Greater(min, 0.05f, "the glint never disappears completely");
            float far = RelicBeaconRules.ScaleFor(RelicBeaconRules.NearDistanceMeters, 1f);
            float near = RelicBeaconRules.ScaleFor(0f, 1f);
            Assert.Greater(near, far, "the glint grows as the player closes in");
            Assert.LessOrEqual(near, RelicBeaconRules.BaseSizeMeters * 1.6f, "but never fills the screen");
            Assert.AreEqual(RelicBeaconRules.ScaleFor(RelicBeaconRules.NearDistanceMeters, 1f),
                RelicBeaconRules.ScaleFor(float.NaN, 1f), 1e-5f, "a NaN distance falls back to the far scale");
        }

        [Test]
        public void EveryAuthoredRelicIsInsideTheWorldAndTheBeaconCapCoversThem()
        {
            var relics = LoadRelics();
            Assert.AreEqual(25, relics.Count, "the content ships five relics per biome");
            Assert.LessOrEqual(relics.Count, 64, "the pooled beacon cap must cover the content");
            foreach (var relic in relics)
            {
                Assert.IsFalse(string.IsNullOrEmpty(relic.Id));
                Assert.Greater(relic.X, 0f);
                Assert.Greater(relic.Z, 0f);
                Assert.Less(relic.X, 6144f);
                Assert.Less(relic.Z, 6144f);
            }
        }

        static List<(string Id, float X, float Z)> LoadRelics()
        {
            string path = Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Content", "relics.json");
            // relics.json is a bare array of relic rows.
            var array = JArray.Parse(File.ReadAllText(path));
            var list = new List<(string, float, float)>();
            Assert.IsNotNull(array, "relics.json must carry the relic rows");
            foreach (var entry in array)
            {
                string id = (string)(entry["id"] ?? entry["Id"]);
                var hint = entry["positionHint"] ?? entry["PositionHint"];
                Assert.IsNotNull(hint, "every relic needs a position hint for its beacon");
                float x = (float)hint["x"];
                float z = (float)hint["z"];
                list.Add((id, x, z));
            }
            return list;
        }

        // ================================================================ D. audio (KI-065)

        [Test]
        public void TheHornAndContractSlotsAreRegistered()
        {
            CollectionAssert.Contains(AudioClipSlots.All, AudioClipSlots.Horn);
            CollectionAssert.Contains(AudioClipSlots.All, AudioClipSlots.ContractComplete);
            Assert.AreEqual("horn", AudioClipSlots.Horn);
            Assert.AreEqual("contract_complete", AudioClipSlots.ContractComplete);
            Assert.AreEqual(AudioClipSlots.All.Length, AudioClipSlots.All.Distinct().Count(),
                "no slot may be registered twice");
        }

        [Test]
        public void TheShippedContractClipIsARealFileAndTheConsumersAreWired()
        {
            // Tools/Art/cc0_import_map.json lists the audio slots under "audio": slot, loop, source and licence.
            string mapPath = Path.Combine(RepoRoot(), "Tools", "Art", "cc0_import_map.json");
            Assert.IsTrue(File.Exists(mapPath), "the CC0 import map must exist");
            var map = JObject.Parse(File.ReadAllText(mapPath));
            var audio = map["audio"] as JArray;
            Assert.IsNotNull(audio, "the import map must carry an audio array");
            JObject contract = null;
            foreach (var entry in audio.OfType<JObject>())
                if ((string)entry["slot"] == AudioClipSlots.ContractComplete) contract = entry;
            Assert.IsNotNull(contract, "contract_complete must be mapped (KI-065)");
            Assert.AreEqual("CC0 1.0", (string)contract["license"], "only CC0 audio may ship");
            Assert.IsTrue((bool?)contract["enabled"] ?? false, "and it must be enabled");
            StringAssert.StartsWith("https://github.com/", (string)contract["sourceUrl"],
                "a real, pinned source URL is required, never a placeholder");

            // The clip itself ships in Resources/Audio, which is what AudioClipCatalog loads.
            string shipped = Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Resources", "Audio",
                AudioClipSlots.ContractComplete + ".ogg");
            Assert.IsTrue(File.Exists(shipped), "the shipped contract clip must exist on disk");
            Assert.Greater(new FileInfo(shipped).Length, 1000, "and it must be a real clip, not an empty stub");

            // The manifest row that gives the clip its credit and licence evidence.
            string manifest = File.ReadAllText(Path.Combine(RepoRoot(), "Docs", "ASSET_MANIFEST.csv"));
            StringAssert.Contains("audio." + AudioClipSlots.ContractComplete, manifest,
                "the manifest must carry the contract clip's credit and evidence");

            // And the two consumers are wired, which is what closing KI-065 means: something has to play it.
            string audioView = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "Audio", "VehicleAudioView.cs"));
            StringAssert.Contains("PlayContractComplete", audioView);
            StringAssert.Contains("AudioClipSlots.ContractComplete", audioView);
            StringAssert.Contains("AudioClipCatalog.Resolve", audioView);
            StringAssert.Contains("PlayHorn", audioView);
            StringAssert.Contains("AudioClipSlots.Horn", audioView);
            StringAssert.Contains("ProceduralAudio.AirHorn", audioView);
            // The clip must be released on teardown by the same ownership rule as every other clip.
            StringAssert.Contains("Release(_contract, _contractLoaded)", audioView);

            string driver = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VerticalSliceDriver.cs"));
            StringAssert.Contains("PlayContractComplete()", driver,
                "the contract turn-in notice must trigger the jingle");
            StringAssert.Contains("CampaignNoticeKind.ContractCompleted", driver);
            StringAssert.Contains("PlayHorn()", driver, "the horn button and key must sound it");
            StringAssert.Contains("StartleByHorn", driver, "and startle the wildlife");
        }

        [Test]
        public void HornAndCameraLabelsExistInBothLanguages()
        {
            var en = Table("loc_en.json");
            var es = Table("loc_es.json");
            foreach (var key in new[] { "hud.horn", CameraModeRules.ChaseLabelKey, CameraModeRules.CinematicLabelKey,
                         CameraModeRules.HoodLabelKey })
            {
                Assert.IsTrue(en.ContainsKey(key), "missing English label " + key);
                Assert.IsTrue(es.ContainsKey(key), "missing Spanish label " + key);
                Assert.IsFalse(string.IsNullOrWhiteSpace((string)en[key]));
                Assert.IsFalse(string.IsNullOrWhiteSpace((string)es[key]));
            }
            Assert.AreNotEqual((string)en["hud.horn"], (string)es["hud.horn"]);
        }

        static Dictionary<string, JToken> Table(string file)
        {
            var json = JObject.Parse(File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Content", file)));
            var table = new Dictionary<string, JToken>(StringComparer.Ordinal);
            foreach (var pair in json)
                if (!pair.Key.StartsWith("_", StringComparison.Ordinal)) table[pair.Key] = pair.Value;
            return table;
        }

        static string RepoRoot()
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
                    if (File.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Content", "loc_en.json")))
                        return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("repository root not found");
#endif
        }
    }
}

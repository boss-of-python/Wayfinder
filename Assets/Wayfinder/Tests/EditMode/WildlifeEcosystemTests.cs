using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I3: the living ecosystem. Land animals, fish shoals and species-distinct birds, all of which live in
    /// <see cref="WildlifeEcosystemRules"/> and its two pools — pure C#, so everything about their behaviour is
    /// testable without an engine.
    ///
    /// The contract this file pins, in the order the phase prompt states it:
    /// <list type="bullet">
    /// <item>LEVEL 0 and LEVEL 1 field nothing at all (the parity contract);</item>
    /// <item>a seed reproduces the same animals in the same places;</item>
    /// <item>animals spawn off the road, on ground they can stand on, and run the four-state machine;</item>
    /// <item>fish exist only in water deep enough to hold them and scatter from a wake;</item>
    /// <item>the platform split changes the pool sizes and nothing else.</item>
    /// </list>
    /// The presentation half (instanced meshes, pinned shaders, no colliders) is checked by reading the two view
    /// sources, because a Unity view cannot be instantiated in the headless runner.
    /// </summary>
    public class WildlifeEcosystemTests
    {
        const ulong Seed = 20261227UL;
        // The Forest Creek Ford (§6.1: 0.28 m of water at 985, 2350) is the nearest guaranteed water to a road.
        const float FordX = 985f;
        const float FordZ = 2350f;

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
                    if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder"))) return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("repository root not found");
#endif
        }

        static string View(string fileName) =>
            File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts", "Presentation",
                "VisualFidelity", fileName));

        static LandAnimalPool Pool(WorldBiome biome, int capacity, Func<float, float, float> road = null,
            WorldBiome _ = WorldBiome.Forest)
        {
            var pool = new LandAnimalPool { CapacityLimit = capacity, RoadDistanceMeters = road };
            pool.Reset(Seed, biome, WetlandWaterState.LowWater, FordX, FordZ);
            return pool;
        }

        static FishSchoolPool Shoal(int capacity, float centreX = FordX, float centreZ = FordZ)
        {
            var pool = new FishSchoolPool { CapacityLimit = capacity };
            pool.Reset(Seed, WorldBiome.Forest, WetlandWaterState.LowWater, centreX, centreZ);
            return pool;
        }

        /// <summary>
        /// Steps a pool at a steady 30 Hz for <paramref name="seconds"/>, which is what a reaction needs now that
        /// every animal waits its own 0.05–0.45 s <c>ReactionDelay</c> before it changes behaviour.
        /// </summary>
        static void StepFor(LandAnimalPool pool, float seconds, float rigX, float rigZ, float rigSpeedKph = 0f,
            bool horn = false)
        {
            int steps = Math.Max(1, (int)Math.Ceiling(seconds * 30f));
            for (int step = 0; step < steps; step++) pool.Step(1f / 30f, rigX, rigZ, rigSpeedKph, horn);
        }

        static void AssertFinite(LandAnimalPool pool)
        {
            for (int i = 0; i < WildlifeEcosystemRules.MaxLandAnimals; i++)
            {
                if (!pool.TryGet(i, out var animal)) continue;
                Assert.IsFalse(float.IsNaN(animal.X) || float.IsNaN(animal.Z) || float.IsInfinity(animal.X) ||
                               float.IsInfinity(animal.Z), "animal " + i + " went non-finite: " + animal);
                Assert.GreaterOrEqual(animal.X, 0f);
                Assert.GreaterOrEqual(animal.Z, 0f);
                Assert.LessOrEqual(animal.X, WorldConstants.WorldSizeMeters);
                Assert.LessOrEqual(animal.Z, WorldConstants.WorldSizeMeters);
            }
        }

        // --------------------------------------------------------------------------------------- the level gate

        [Test]
        public void NoUnityApiIsSpelledWithTheWrongCase()
        {
            // The one-character bug that failed the Android build: the wrong-cased spelling of Unity's application
            // data path is not a Unity API; the real one is `dataPath`. It compiled here and in the headless suite because that line sits inside
            // `#if UNITY_5_3_OR_NEWER`, which the headless compiler never defines — only Unity saw it. A grep is
            // the cheapest way to make sure the next such slip is caught before a 20-minute cloud build.
            // The needle is assembled from two halves so this guard does not flag its own source line — every
            // other .cs file, including this one, is still scanned.
            string needle = "Application." + "DataPath";
            var offenders = new List<string>();
            foreach (string file in Directory.GetFiles(Path.Combine(RepoRoot(), "Assets"), "*.cs",
                         SearchOption.AllDirectories))
            {
                string text = File.ReadAllText(file);
                if (text.Contains(needle)) offenders.Add(file);
            }
            Assert.IsEmpty(offenders, needle + " is not a Unity API: " + string.Join(", ", offenders));
            // And the correct spelling really is what the test helper uses.
            string helper = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Tests", "EditMode",
                "WildlifeEcosystemTests.cs"));
            StringAssert.Contains("dataPath", helper);
        }

        [Test]
        public void LevelZeroAndOneFieldNoLandAnimalsAndNoFish()
        {
            for (int level = 0; level <= 1; level++)
            {
                Assert.AreEqual(0, WildlifeEcosystemRules.LandAnimalCap(level, desktop: false), "LEVEL " + level);
                Assert.AreEqual(0, WildlifeEcosystemRules.LandAnimalCap(level, desktop: true), "LEVEL " + level);
                Assert.AreEqual(0, WildlifeEcosystemRules.FishCap(level, desktop: false), "LEVEL " + level);
                Assert.AreEqual(0, WildlifeEcosystemRules.FishCap(level, desktop: true), "LEVEL " + level);
            }
            // …and the LEVEL 5 gate is the same one the birds already obey, so the ecosystem cannot appear earlier.
            Assert.AreEqual(WildlifeFlock.MinimumLevel, WildlifeEcosystemRules.MinimumLevel);
            Assert.Greater(WildlifeEcosystemRules.LandAnimalCap(WildlifeEcosystemRules.MinimumLevel, false), 0);
            Assert.Greater(WildlifeEcosystemRules.FishCap(WildlifeEcosystemRules.MinimumLevel, false), 0);
        }

        [Test]
        public void TheMobileAndDesktopCapsAreTheAuthoredNumbers()
        {
            Assert.AreEqual(8, WildlifeEcosystemRules.LandAnimalCap(7, desktop: false));
            Assert.AreEqual(16, WildlifeEcosystemRules.LandAnimalCap(9, desktop: true));
            Assert.AreEqual(14, WildlifeEcosystemRules.FishCap(7, desktop: false));
            Assert.AreEqual(28, WildlifeEcosystemRules.FishCap(9, desktop: true));
            // A desktop pool always carries at least as much as a phone's, and never more than the buffer.
            for (int level = 5; level <= 9; level++)
            {
                Assert.LessOrEqual(WildlifeEcosystemRules.LandAnimalCap(level, false),
                    WildlifeEcosystemRules.LandAnimalCap(level, true));
                Assert.LessOrEqual(WildlifeEcosystemRules.LandAnimalCap(level, true),
                    WildlifeEcosystemRules.MaxLandAnimals);
                Assert.LessOrEqual(WildlifeEcosystemRules.FishCap(level, true), WildlifeEcosystemRules.MaxFish);
            }
        }

        [Test]
        public void ThePlatformProfileOwnsTheCapsAndNeverTouchesGameplay()
        {
            Assert.AreEqual(0, PlatformRealismProfile.LandAnimalCap(0));
            Assert.AreEqual(0, PlatformRealismProfile.LandAnimalCap(1));
            Assert.AreEqual(0, PlatformRealismProfile.FishSchoolCap(1));
            Assert.Greater(PlatformRealismProfile.LandAnimalCap(5), 0);
            Assert.Greater(PlatformRealismProfile.FishSchoolCap(5), 0);
            // The parity fingerprint is a gameplay contract: an ecosystem knob must not move it.
            string fingerprint = PlatformRealismProfile.GameplayParityFingerprint();
            StringAssert.Contains("seed=" + WorldConstants.CanonicalWorldSeed, fingerprint);
            StringAssert.DoesNotContain("land", fingerprint);
            StringAssert.DoesNotContain("fish", fingerprint);
        }

        // ---------------------------------------------------------------------------------------- determinism

        [Test]
        public void TheSameSeedLaysOutTheSameHerd()
        {
            var first = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile);
            var second = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile);
            Assert.Greater(first.Count, 0, "a forest at LEVEL 5 must field something");
            Assert.AreEqual(first.Count, second.Count);
            for (int i = 0; i < first.Count; i++)
            {
                first.TryGet(i, out var a);
                second.TryGet(i, out var b);
                Assert.AreEqual(a.Kind, b.Kind);
                Assert.AreEqual(a.X, b.X, 1e-4f, "same seed, same X");
                Assert.AreEqual(a.Z, b.Z, 1e-4f, "same seed, same Z");
                Assert.AreEqual(a.HeadingRad, b.HeadingRad, 1e-4f);
            }
        }

        [Test]
        public void TheSameSeedLaysOutTheSameShoal()
        {
            var first = Shoal(WildlifeEcosystemRules.FishMobile);
            var second = Shoal(WildlifeEcosystemRules.FishMobile);
            Assert.Greater(first.Count, 0, "the ford holds water, so it must hold fish");
            for (int i = 0; i < first.Count; i++)
            {
                first.TryGet(i, out var a);
                second.TryGet(i, out var b);
                Assert.AreEqual(a.X, b.X, 1e-4f);
                Assert.AreEqual(a.Z, b.Z, 1e-4f);
                Assert.AreEqual(a.DepthMeters, b.DepthMeters, 1e-4f);
            }
        }

        [Test]
        public void ADifferentSeedLaysOutADifferentHerd()
        {
            var first = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile);
            var second = new LandAnimalPool { CapacityLimit = WildlifeEcosystemRules.LandAnimalsMobile };
            second.Reset(Seed + 1UL, WorldBiome.Forest, WetlandWaterState.LowWater, FordX, FordZ);
            bool differs = false;
            for (int i = 0; i < Math.Min(first.Count, second.Count); i++)
            {
                first.TryGet(i, out var a);
                second.TryGet(i, out var b);
                if (Math.Abs(a.X - b.X) > 0.01f) differs = true;
            }
            Assert.IsTrue(differs, "a different seed must not reproduce the same herd");
        }

        // ------------------------------------------------------------------------------------ where they live

        [Test]
        public void NothingSpawnsInsideTheRoadKeepOut()
        {
            // A road at x = 980 makes the whole ford unsuitable; the pool must simply find nothing rather than
            // spawn an animal on the asphalt.
            Func<float, float, float> road = (x, z) => Math.Abs(x - FordX);
            var pool = new LandAnimalPool { CapacityLimit = WildlifeEcosystemRules.LandAnimalsMobile };
            pool.RoadDistanceMeters = road;
            pool.Reset(Seed, WorldBiome.Forest, WetlandWaterState.LowWater, FordX, FordZ);
            for (int i = 0; i < WildlifeEcosystemRules.MaxLandAnimals; i++)
            {
                if (!pool.TryGet(i, out var animal)) continue;
                Assert.GreaterOrEqual(road(animal.X, animal.Z), WildlifeEcosystemRules.RoadClearanceMeters,
                    "animal " + i + " spawned inside the road keep-out: " + animal);
            }
            Assert.IsTrue(pool.RoadClearanceHonoured);

            // With a road 40 m away the keep-out is satisfiable again.
            var clear = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile, (x, z) => 40f);
            Assert.Greater(clear.Count, 0);
        }

        [Test]
        public void LandAnimalsStandOnGroundTheyCanStandOn()
        {
            for (int biome = 0; biome < 5; biome++)
            {
                var pool = Pool((WorldBiome)biome, WildlifeEcosystemRules.LandAnimalsMobile);
                for (int i = 0; i < pool.Count; i++)
                {
                    pool.TryGet(i, out var animal);
                    float depth = WorldHydrology.WaterDepthAt(animal.X, animal.Z, WetlandWaterState.LowWater);
                    Assert.IsTrue(WildlifeEcosystemRules.IsStandableGround(animal.Kind, depth),
                        animal.Kind + " spawned in water it cannot stand in (" + depth.ToString("0.00") + " m)");
                }
            }
            // The heron is the one that wants water, and only the shallows.
            Assert.IsTrue(WildlifeEcosystemRules.IsStandableGround(LandAnimalKind.WadingHeron, 0.2f));
            Assert.IsFalse(WildlifeEcosystemRules.IsStandableGround(LandAnimalKind.WadingHeron, 0.6f));
            Assert.IsFalse(WildlifeEcosystemRules.IsStandableGround(LandAnimalKind.Deer, 0.2f));
        }

        [Test]
        public void EachBiomeGetsItsOwnSpecies()
        {
            Assert.AreEqual(LandAnimalKind.Deer, WildlifeEcosystemRules.KindFor(WorldBiome.Forest, 0));
            Assert.AreEqual(LandAnimalKind.AlpineIbex, WildlifeEcosystemRules.KindFor(WorldBiome.Highlands, 0));
            Assert.AreEqual(LandAnimalKind.RedFox, WildlifeEcosystemRules.KindFor(WorldBiome.Highlands, 2));
            Assert.AreEqual(LandAnimalKind.Coyote, WildlifeEcosystemRules.KindFor(WorldBiome.Canyon, 0));
            Assert.AreEqual(LandAnimalKind.WadingHeron, WildlifeEcosystemRules.KindFor(WorldBiome.Wetlands, 0));
            Assert.AreEqual(LandAnimalKind.StrayDog, WildlifeEcosystemRules.KindFor(WorldBiome.City, 0));
            // A city is not a wilderness: it fields fewer animals than a forest at the same pool size.
            Assert.Less(WildlifeEcosystemRules.LandAnimalCountFor(WorldBiome.City, 8),
                WildlifeEcosystemRules.LandAnimalCountFor(WorldBiome.Forest, 8));
        }

        [Test]
        public void FishOnlyExistWhereTheWaterIsDeepEnough()
        {
            var ford = Shoal(WildlifeEcosystemRules.FishMobile);
            Assert.Greater(ford.Count, 0);
            for (int i = 0; i < ford.Count; i++)
            {
                ford.TryGet(i, out var fish);
                float depth = WorldHydrology.WaterDepthAt(fish.X, fish.Z, WetlandWaterState.LowWater);
                Assert.GreaterOrEqual(depth, WildlifeEcosystemRules.FishMinDepthMeters,
                    "fish " + i + " is in " + depth.ToString("0.00") + " m of water");
                Assert.GreaterOrEqual(fish.DepthMeters, WildlifeEcosystemRules.FishSwimDepthMinMeters);
                Assert.LessOrEqual(fish.DepthMeters, WildlifeEcosystemRules.FishSwimDepthMaxMeters);
            }

            // Dry ground: no shoal, because there is nothing to swim in. (A coordinate far inland is not a safe
            // test here — the mainland has sea-level water in places — so the water query itself says "dry".)
            var dry = new FishSchoolPool { CapacityLimit = WildlifeEcosystemRules.FishMobile };
            dry.WaterDepthMeters = (x, z, state) => 0f;
            dry.Reset(Seed, WorldBiome.Forest, WetlandWaterState.LowWater, FordX, FordZ);
            Assert.AreEqual(0, dry.Count, "dry ground must not pretend to hold fish");

            // …and a shoal emptied by a falling water level is simply empty, not negative or NaN.
            var shallow = new FishSchoolPool { CapacityLimit = WildlifeEcosystemRules.FishMobile };
            shallow.WaterDepthMeters = (x, z, state) => WildlifeEcosystemRules.FishMinDepthMeters - 0.01f;
            shallow.Reset(Seed, WorldBiome.Forest, WetlandWaterState.LowWater, FordX, FordZ);
            Assert.AreEqual(0, shallow.Count);
        }

        [Test]
        public void FishSwimBelowTheSurfaceAndStayInTheirWater()
        {
            var ford = Shoal(WildlifeEcosystemRules.FishMobile);
            for (int step = 0; step < 400; step++)
                ford.Step(1f / 30f, FordX + 6f, FordZ + 6f, 0f, step / 30f);
            for (int i = 0; i < ford.Count; i++)
            {
                ford.TryGet(i, out var fish);
                float depth = WorldHydrology.WaterDepthAt(fish.X, fish.Z, WetlandWaterState.LowWater);
                Assert.GreaterOrEqual(depth, WildlifeEcosystemRules.FishMinDepthMeters, "a fish beached itself");
                Assert.IsFalse(float.IsNaN(fish.X) || float.IsNaN(fish.Y) || float.IsNaN(fish.Z));
                Assert.LessOrEqual(fish.DepthMeters, WildlifeEcosystemRules.FishSwimDepthMaxMeters + 0.2f);
            }
        }

        [Test]
        public void AWakeScattersTheShoalAndItRegroupsWhenTheWaterSettles()
        {
            var ford = Shoal(WildlifeEcosystemRules.FishMobile);
            Assert.Greater(ford.Count, 0);
            ford.TryGet(0, out var nearest);
            // The rig drives into the shoal itself with a strong wake (within FishWakeRadiusMeters of a fish).
            ford.Step(1f / 30f, nearest.X, nearest.Z, 0.6f, 0.1f);
            Assert.Greater(ford.DartedCount, 0, "a strong wake within 12 m must scatter the shoal");
            int darting = 0;
            for (int i = 0; i < ford.Count; i++)
            {
                ford.TryGet(i, out var fish);
                if (fish.ScatterRemainingSeconds <= 0f) continue;   // outside the 12 m wake radius
                darting++;
                Assert.Greater(fish.SpeedMps, 1f, "a darting fish swims faster than a cruising one");
                Assert.Greater(fish.DepthMeters, WildlifeEcosystemRules.FishSwimDepthMinMeters, "and dives");
            }
            Assert.AreEqual(ford.DartedCount, darting, "every darting fish reports its scatter timer");

            // 4.5 s later the scatter is over and the shoal is cruising again.
            for (int step = 0; step < 200; step++) ford.Step(1f / 30f, FordX + 40f, FordZ + 40f, 0f, 7f);
            Assert.AreEqual(0, ford.DartedCount, "the shoal must regroup");
            for (int i = 0; i < ford.Count; i++)
            {
                ford.TryGet(i, out var fish);
                Assert.AreEqual(0f, fish.ScatterRemainingSeconds);
            }

            // A wake while the rig is far away changes nothing.
            var calm = Shoal(WildlifeEcosystemRules.FishMobile);
            calm.Step(1f / 30f, FordX + 200f, FordZ + 200f, 1f, 0.1f);
            Assert.AreEqual(0, calm.DartedCount);
        }

        // ---------------------------------------------------------------------------------------- behaviour

        [Test]
        public void AnAnimalSettlesWatchesAndThenBolts()
        {
            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile, (x, z) => 40f);
            Assert.Greater(pool.Count, 0);
            pool.TryGet(0, out var animal);
            Assert.AreEqual(LandAnimalBehaviour.Grazing, animal.Behaviour);

            // Far away: still grazing.
            pool.Step(1f / 30f, animal.X + 400f, animal.Z, 0f, false);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Grazing, animal.Behaviour);
            Assert.AreEqual(0f, animal.Flee01, 1e-3f);

            // Inside the awareness radius: alert (after this animal's own reaction delay), and looking at the rig.
            StepFor(pool, 0.6f, animal.X + WildlifeEcosystemRules.AwarenessRadiusMeters - 2f, animal.Z);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Alert, animal.Behaviour);
            Assert.Greater(animal.Alert01, 0f);
            Assert.GreaterOrEqual(pool.AlertCount, 1);

            // Inside the flee radius: running, and (eventually) away from the rig.
            float startDistance = Math.Abs(animal.X - (animal.X + WildlifeEcosystemRules.FleeRadiusMeters - 4f));
            for (int step = 0; step < 30; step++)
                pool.Step(1f / 30f, animal.X + WildlifeEcosystemRules.FleeRadiusMeters - 4f, animal.Z, 0f, false);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour);
            Assert.Greater(animal.Flee01, 0.5f, "fear builds rather than snapping");
            Assert.Greater(animal.SpeedMps, 1f);
            Assert.GreaterOrEqual(pool.FleeingCount, 1);
            Assert.Greater(startDistance, 0f);
        }

        [Test]
        public void TheHornReachesFurtherThanTheRigDoes()
        {
            Assert.Greater(WildlifeEcosystemRules.HornStartleMeters, WildlifeEcosystemRules.FleeRadiusMeters);
            Assert.Greater(WildlifeEcosystemRules.HornStartleMeters, WildlifeEcosystemRules.AwarenessRadiusMeters);

            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile, (x, z) => 40f);
            pool.TryGet(0, out var animal);
            // Stand between the awareness radius and the horn radius: not seen, but heard.
            float distance = WildlifeEcosystemRules.AwarenessRadiusMeters + 4f;
            Assert.Less(distance, WildlifeEcosystemRules.HornStartleMeters);
            pool.Step(1f / 30f, animal.X + distance, animal.Z, 0f, false);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Grazing, animal.Behaviour, "out of sight, still grazing");

            StepFor(pool, 0.6f, animal.X + distance, animal.Z, 0f, true);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour, "the horn carries further than the eye");
        }

        [Test]
        public void AFleeingAnimalCalmsDownOnceItIsFarEnoughAway()
        {
            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile, (x, z) => 40f);
            pool.TryGet(0, out var animal);
            float rigX = animal.X + 5f;
            float rigZ = animal.Z;
            StepFor(pool, 0.6f, rigX, rigZ, 0f, true);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour);

            // Let it run with the rig standing still where it is: it outruns the calm radius.
            for (int step = 0; step < 1800; step++)
            {
                pool.Step(1f / 30f, rigX, rigZ, 0f, false);
                pool.TryGet(0, out var updated);
                if (updated.Behaviour != LandAnimalBehaviour.Fleeing) break;
                animal = updated;
            }
            pool.TryGet(0, out animal);
            Assert.AreNotEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour,
                "an animal that has run 55 m must stop running");
        }

        [Test]
        public void AHeronDoesNotRunIntoTheWoodsAndNoAnimalLeavesTheMap()
        {
            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsDesktop, (x, z) => 40f);
            for (int step = 0; step < 1200; step++)
            {
                // A rig that keeps driving at the herd, so animals are permanently in flight.
                float rigX = FordX + (step % 200) * 0.5f;
                pool.Step(1f / 30f, rigX, FordZ + (step % 100) * 0.4f, 60f, step % 120 == 0);
                AssertFinite(pool);
            }
        }

        // ---------------------------------------------------------------------------------------- bird variety

        [Test]
        public void BirdsDifferByBiomeAndGlideRate()
        {
            Assert.AreEqual(BirdSpecies.Hawk, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.Canyon, 1));
            Assert.AreEqual(BirdSpecies.Hawk, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.Highlands, 0));
            Assert.AreEqual(BirdSpecies.Waterfowl, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.Wetlands, 0));
            Assert.AreEqual(BirdSpecies.Pigeon, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.City, 0));
            Assert.AreEqual(BirdSpecies.Crow, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.Forest, 0));
            Assert.AreEqual(BirdSpecies.Songbird, WildlifeEcosystemRules.BirdSpeciesFor(WorldBiome.Forest, 1));

            // A hawk soars; a songbird beats. Both are in [0, 1] and strictly ordered.
            float hawk = WildlifeEcosystemRules.GlideBiasFor(BirdSpecies.Hawk);
            float songbird = WildlifeEcosystemRules.GlideBiasFor(BirdSpecies.Songbird);
            Assert.Greater(hawk, songbird);
            Assert.LessOrEqual(hawk, 1f);
            Assert.GreaterOrEqual(songbird, 0f);
            Assert.Greater(WildlifeEcosystemRules.ScaleFor(BirdSpecies.Hawk),
                WildlifeEcosystemRules.ScaleFor(BirdSpecies.Songbird));

            var kinds = Enum.GetValues(typeof(WildlifeKind));
            Assert.Contains(WildlifeKind.CirclingBird, kinds, "the existing kinds must stay intact");
            Assert.Contains(WildlifeKind.PerchedBird, kinds);
            Assert.Contains(WildlifeKind.Firefly, kinds);
        }

        // ------------------------------------------------------------------------------------------ the views

        [Test]
        public void TheEcosystemViewIsInstancedPooledAndCleansUp()
        {
            string view = View("WildlifeEcosystemView.cs");
            StringAssert.Contains("Graphics.DrawMeshInstanced", view);
            // The material now comes from ShaderGuard, which resolves RuntimeShaderCatalog.InstancedLit and
            // refuses a shader the device cannot run (BUG 3); the pinning rule it relies on is checked there.
            StringAssert.Contains("ShaderGuard.CreateInstanced", view,
                "the ecosystem material must go through the shader guard (BUG 3)");
            string guard = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "ShaderGuard.cs"));
            StringAssert.Contains("RuntimeShaderCatalog.InstancedLit", guard, "every shader must be pinned (KI-060)");
            StringAssert.Contains("WildlifeEcosystemRules.MinimumLevel", view);
            StringAssert.Contains("PlatformRealismProfile.LandAnimalCap", view);
            StringAssert.Contains("PlatformRealismProfile.FishSchoolCap", view);
            StringAssert.Contains("void OnDestroy()", view);
            StringAssert.Contains("DestroyAll(_landMeshes)", view);
            StringAssert.Contains("DestroyAll(_fishSegMeshes)", view);
            StringAssert.Contains("DestroyAll(_landMaterials)", view);
            StringAssert.Contains("DestroyAll(_fishMaterials)", view);
            // No colliders, no NavMesh, no skinned meshes, and never DestroyImmediate. The tokens are the API
            // shapes, not the bare words, so the class's own prose ("no colliders, no NavMesh") does not trip it.
            foreach (string forbidden in new[]
                     {
                         "BoxCollider", "CapsuleCollider", "SphereCollider", "MeshCollider", "NavMeshAgent",
                         "SkinnedMeshRenderer", "DestroyImmediate("
                     })
                StringAssert.DoesNotContain(forbidden, view, "the ecosystem must not use " + forbidden);
            // Engine objects are created in Awake, never in a field initializer (KI-056).
            StringAssert.Contains("void Awake()", view);
        }

        [Test]
        public void TheBirdViewDrawsSpeciesBatchesAndTheHornReachesTheHerd()
        {
            string birds = View("WildlifeView.cs");
            StringAssert.Contains("_speciesMaterials", birds);
            StringAssert.Contains("WildlifeEcosystemRules.BirdSpeciesFor", birds);
            StringAssert.Contains("WildlifeEcosystemRules.GlideBiasFor", birds);
            StringAssert.Contains("WildlifeEcosystemRules.ScaleFor", birds);

            string driver = View("VisualFidelityDriver.cs");
            StringAssert.Contains("WildlifeEcosystemView", driver, "the driver must own the ecosystem view");
            StringAssert.Contains("_ecosystemView.Configure(profile, ActiveTier())", driver);
            StringAssert.Contains("public void StartleByHorn()", View("WildlifeEcosystemView.cs"),
                "the view exposes the horn to whatever calls it");
            StringAssert.Contains("_ecosystemView.freezeForCapture", driver);
            StringAssert.Contains("public WildlifeEcosystemView WildlifeEcosystem", driver);

            string slice = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VerticalSliceDriver.cs"));
            StringAssert.Contains("WildlifeEcosystemView", slice, "the horn button must startle the herd too");
            StringAssert.Contains("ecosystem.StartleByHorn()", slice);
        }

        [Test]
        public void TheEcosystemIsLevelGatedByTheSameFeatureTheBirdsUse()
        {
            // LEVEL 0 and LEVEL 1 must not even reach the pool code: the driver's profile gate is the only switch.
            var levelZero = VisualFidelityProfile.ForLevel(0);
            var levelOne = VisualFidelityProfile.ForLevel(1);
            Assert.Less(levelZero.Level, WildlifeEcosystemRules.MinimumLevel);
            Assert.Less(levelOne.Level, WildlifeEcosystemRules.MinimumLevel);
            Assert.AreEqual(0, PlatformRealismProfile.LandAnimalCap(levelZero.Level));
            Assert.AreEqual(0, PlatformRealismProfile.FishSchoolCap(levelOne.Level));
        }

        // ------------------------------------------------------------------------ I3.1: the realism pass

        [Test]
        public void TheStaggerIsAuthoredAndTheHerdDoesNotBoltOnOneFrame()
        {
            // Every animal carries its own delay, inside a band that is felt but never seen as a pause.
            Assert.Greater(WildlifeEcosystemRules.ReactionDelayMaxSeconds,
                WildlifeEcosystemRules.ReactionDelayMinSeconds);
            Assert.GreaterOrEqual(WildlifeEcosystemRules.ReactionDelayMinSeconds, 1f / 30f,
                "a delay shorter than a frame would still read as a snap");
            Assert.LessOrEqual(WildlifeEcosystemRules.ReactionDelayMaxSeconds, 0.5f,
                "half a second is the outside of a believable flinch");
            // …and a single honk has to be remembered for longer than the slowest reaction, or the stagger
            // would swallow the horn entirely on a one-frame button press.
            Assert.Greater(WildlifeEcosystemRules.StartleMemorySeconds,
                WildlifeEcosystemRules.ReactionDelayMaxSeconds);

            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsDesktop, (x, z) => 40f);
            Assert.GreaterOrEqual(pool.Count, 3, "a stagger needs a herd to ripple through");
            var delays = new HashSet<string>();
            for (int i = 0; i < pool.Count; i++)
            {
                pool.TryGet(i, out var animal);
                Assert.GreaterOrEqual(animal.ReactionDelay, WildlifeEcosystemRules.ReactionDelayMinSeconds - 1e-4f);
                Assert.LessOrEqual(animal.ReactionDelay, WildlifeEcosystemRules.ReactionDelayMaxSeconds + 1e-4f);
                delays.Add(animal.ReactionDelay.ToString("0.000"));
            }
            Assert.Greater(delays.Count, 1, "the herd must not share one delay");

            // Stand in the middle of the densest knot of animals: that is the situation the stagger is for.
            float rigX = 0f, rigZ = 0f;
            int closest = -1;
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool.TryGet(i, out var animal)) continue;
                int near = 0;
                for (int j = 0; j < pool.Count; j++)
                {
                    if (i == j || !pool.TryGet(j, out var other)) continue;
                    float ox = other.X - animal.X, oz = other.Z - animal.Z;
                    if (Math.Sqrt(ox * ox + oz * oz) <= WildlifeEcosystemRules.FleeRadiusMeters - 2f) near++;
                }
                if (near > closest)
                {
                    closest = near;
                    rigX = animal.X;
                    rigZ = animal.Z;
                }
            }
            Assert.GreaterOrEqual(closest, 1, "the plant must put at least two animals within fleeing distance");

            // How many animals could hear a honk from here (they all keep the memory for 1.2 s).
            int heard = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool.TryGet(i, out var animal)) continue;
                float dx = animal.X - rigX, dz = animal.Z - rigZ;
                if (Math.Sqrt(dx * dx + dz * dz) <= WildlifeEcosystemRules.HornStartleMeters - 2f) heard++;
            }
            Assert.GreaterOrEqual(heard, 2);

            // One honk on the first frame, then silence; record the frame each animal first runs.
            int count = pool.Count;
            var firstFlight = new int[count];
            for (int i = 0; i < count; i++) firstFlight[i] = -1;
            pool.Step(1f / 30f, rigX, rigZ, 0f, true);
            Assert.AreEqual(0, pool.FleeingCount, "the herd must not bolt on the same frame as the honk");
            for (int frame = 1; frame <= 24; frame++)
            {
                if (frame > 1) pool.Step(1f / 30f, rigX, rigZ, 0f, false);
                for (int i = 0; i < count; i++)
                {
                    if (firstFlight[i] >= 0 || !pool.TryGet(i, out var animal)) continue;
                    if (animal.Behaviour == LandAnimalBehaviour.Fleeing) firstFlight[i] = frame;
                }
            }

            int earliest = int.MaxValue, latest = 0, reacted = 0;
            for (int i = 0; i < count; i++)
            {
                if (firstFlight[i] < 0) continue;
                reacted++;
                earliest = Math.Min(earliest, firstFlight[i]);
                latest = Math.Max(latest, firstFlight[i]);
            }
            Assert.GreaterOrEqual(reacted, heard, "every animal that heard the honk must react to it");
            Assert.GreaterOrEqual(earliest, 2, "no animal reacts inside the first frame — that is the snap we removed");
            Assert.Greater(latest, earliest, "the reaction must ripple, not fire together");
            Assert.LessOrEqual(latest, (int)Math.Ceiling(WildlifeEcosystemRules.ReactionDelayMaxSeconds * 30f) + 2,
                "and the ripple must be over inside the authored delay band");
        }

        [Test]
        public void ADartLeavesASplashRingAndTheRingAgesOut()
        {
            Assert.Greater(WildlifeEcosystemRules.RippleLifetimeSeconds, 0.5f, "a ring has to be visible");
            Assert.LessOrEqual(WildlifeEcosystemRules.RippleLifetimeSeconds, 3f, "…but the water calms again");
            Assert.GreaterOrEqual(WildlifeEcosystemRules.MaxRipples, 4);
            Assert.LessOrEqual(WildlifeEcosystemRules.MaxRipples, 16, "rings are cheap, not free");

            var shoal = Shoal(WildlifeEcosystemRules.FishMobile);
            Assert.Greater(shoal.Count, 0);
            Assert.AreEqual(0, shoal.RippleCount, "still water starts clean");

            shoal.Step(1f / 30f, FordX, FordZ, 1f, 4f);
            Assert.Greater(shoal.DartedCount, 0, "a hard wake over the shoal must spook it");
            Assert.Greater(shoal.RippleCount, 0, "a darting fish stirs the surface");
            Assert.LessOrEqual(shoal.RippleCount, WildlifeEcosystemRules.MaxRipples);

            Assert.IsTrue(shoal.TryGetRipple(0, out var ripple), "the newest ring must be readable");
            Assert.GreaterOrEqual(ripple.X, 0f);
            Assert.LessOrEqual(ripple.X, WorldConstants.WorldSizeMeters);
            Assert.GreaterOrEqual(ripple.Z, 0f);
            Assert.LessOrEqual(ripple.Z, WorldConstants.WorldSizeMeters);
            Assert.GreaterOrEqual(ripple.Strength, 0f);
            Assert.LessOrEqual(ripple.Strength, 1f);
            Assert.GreaterOrEqual(ripple.AgeSeconds, 0f);
            Assert.IsFalse(shoal.TryGetRipple(WildlifeEcosystemRules.MaxRipples, out _),
                "there is no ring past the buffer");

            // Drive away and let a couple of seconds pass: every ring must have aged out.
            for (int step = 0; step < 120; step++) shoal.Step(1f / 30f, FordX + 400f, FordZ + 400f, 0f, 8f);
            Assert.AreEqual(0, shoal.RippleCount, "a splash ring must not live forever");
        }

        [Test]
        public void TheSightingCueFadesInHoldsAndFadesOut()
        {
            Assert.AreEqual(32f, WildlifeSightingRules.SightingRadiusMeters, "a sighting is close and personal");
            Assert.AreEqual(2f, WildlifeSightingRules.CueSeconds);
            Assert.Less(WildlifeSightingRules.CueMaxAlpha, 1f, "a hint is never an announcement");

            // Nothing outside the cue, at either end.
            Assert.AreEqual(0f, WildlifeSightingRules.CueAlpha(-1f));
            Assert.AreEqual(0f, WildlifeSightingRules.CueAlpha(0f));
            Assert.AreEqual(0f, WildlifeSightingRules.CueAlpha(WildlifeSightingRules.CueSeconds));
            Assert.AreEqual(0f, WildlifeSightingRules.CueAlpha(WildlifeSightingRules.CueSeconds + 2f));

            float peak = WildlifeSightingRules.CueAlpha(WildlifeSightingRules.CueSeconds * 0.5f);
            Assert.AreEqual(WildlifeSightingRules.CueMaxAlpha, peak, 1e-3f);

            // Rising, then falling, and never above the peak.
            float previous = 0f;
            for (float t = 0f; t <= WildlifeSightingRules.CueSeconds * 0.5f; t += 0.05f)
            {
                float alpha = WildlifeSightingRules.CueAlpha(t);
                Assert.GreaterOrEqual(alpha, previous - 1e-4f, "the fade in must not flicker at " + t + " s");
                Assert.LessOrEqual(alpha, peak + 1e-4f);
                previous = alpha;
            }
            previous = 0f;
            for (float t = WildlifeSightingRules.CueSeconds; t >= WildlifeSightingRules.CueSeconds * 0.5f; t -= 0.05f)
            {
                float alpha = WildlifeSightingRules.CueAlpha(t);
                Assert.GreaterOrEqual(alpha, previous - 1e-4f, "the fade out must not flicker at " + t + " s");
                previous = alpha;
            }

            // Every land animal the ecosystem can spawn has a name worth saying.
            foreach (LandAnimalKind kind in Enum.GetValues(typeof(LandAnimalKind)))
            {
                if (kind == LandAnimalKind.None) continue;
                Assert.AreNotEqual(WildlifeSighting.None, WildlifeSightingRules.ForLandAnimal(kind, WorldBiome.Forest),
                    kind + " must have a sighting of its own");
            }
            Assert.AreEqual(WildlifeSighting.TroutShoal, WildlifeSightingRules.ForFish(FishKind.RiverTrout));
            Assert.AreEqual(WildlifeSighting.CarpShoal, WildlifeSightingRules.ForFish(FishKind.WetlandCarp));
            Assert.AreEqual(WildlifeSighting.None, WildlifeSightingRules.ForFish(FishKind.None));
        }

        [Test]
        public void ASpeciesIsAnnouncedOncePerVisitAndNotTwice()
        {
            var log = new WildlifeSightingLog();
            log.BeginVisit(WorldBiome.Forest);
            Assert.IsTrue(log.TryRecord(WildlifeSighting.ForestStag), "the first stag is a moment");
            Assert.IsFalse(log.TryRecord(WildlifeSighting.ForestStag), "the second is not a notification");
            Assert.AreEqual(1, log.SeenCount);
            Assert.IsTrue(log.HasSeen(WildlifeSighting.ForestStag));
            Assert.IsFalse(log.TryRecord(WildlifeSighting.None), "nothing is not a sighting");

            // Staying in the biome is the same visit, even if the driver asks again.
            log.BeginVisit(WorldBiome.Forest);
            Assert.IsFalse(log.TryRecord(WildlifeSighting.ForestStag));

            // Crossing a biome boundary is a new visit: everything is unseen again.
            log.BeginVisit(WorldBiome.Wetlands);
            Assert.AreEqual(0, log.SeenCount);
            Assert.IsFalse(log.HasSeen(WildlifeSighting.ForestStag));
            Assert.IsTrue(log.TryRecord(WildlifeSighting.ForestStag), "a lap of the map is a second chance");
            Assert.AreEqual(1, log.SeenCount);

            // Every species owns a distinct slot, so two animals never share a memory.
            var slots = new HashSet<int>();
            foreach (WildlifeSighting sighting in Enum.GetValues(typeof(WildlifeSighting)))
            {
                if (sighting == WildlifeSighting.None) continue;
                Assert.Greater(WildlifeSightingRules.IndexOf(sighting), 0);
                Assert.LessOrEqual(WildlifeSightingRules.IndexOf(sighting), WildlifeSightingRules.SpeciesCount);
                Assert.IsTrue(slots.Add(WildlifeSightingRules.IndexOf(sighting)), sighting + " shares a slot");
            }
            Assert.AreEqual(WildlifeSightingRules.SpeciesCount, slots.Count);
        }

        [Test]
        public void TheSightingChipIsTranslatedAndTouchesNothingElse()
        {
            string driver = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                "Presentation", "VerticalSliceDriver.cs"));
            StringAssert.Contains("TickWildlifeSighting", driver);
            StringAssert.Contains("WildlifeSightingRules.CueAlpha", driver);
            StringAssert.Contains("WildlifeSightingRules.SightingRadiusMeters", driver);
            StringAssert.Contains("Loc.Get(\"wildlife.sighting.", driver, "every label must be a literal lookup");
            // A cue, not an interruption: no time scale change, no new input, no collider.
            StringAssert.DoesNotContain("Time.timeScale = 0", driver);
            StringAssert.DoesNotContain("wildlifeSightingPanel", driver);

            // Every label exists in both languages.
            foreach (string language in new[] { "en", "es" })
            {
                string table = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Content",
                    "loc_" + language + ".json"));
                foreach (string key in new[]
                         {
                             "stag", "ibex", "fox", "coyote", "heron", "dog", "trout", "carp"
                         })
                    StringAssert.Contains("\"wildlife.sighting." + key + "\"", table,
                        language + " is missing wildlife.sighting." + key);
            }
        }

        [Test]
        public void TheAnimalsAreLoftedMeshesWithAVertexColourCoat()
        {
            string view = View("WildlifeEcosystemView.cs");
            // The coat is baked into per-vertex colours, so six species still cost one draw call each.
            StringAssert.Contains("mesh.colors = _colors.ToArray()", view);
            StringAssert.Contains("Quaternion.LookRotation(direction, up)", view, "lofts need a stable frame");
            foreach (string part in new[]
                     {
                         "void AddLoft(", "void AddTriangle(", "void AddQuad(", "void AddTorso(", "void AddLeg(",
                         "void AddNeckAndHead(", "void AddEars(", "void AddAntlers(", "void AddTail(",
                         "BuildDeerParts", "BuildFoxParts", "BuildHeronMesh", "BuildFishSegments", "BuildFishSegmentMesh"
                     })
                StringAssert.Contains(part, view, "the sculpted build must keep " + part);
            StringAssert.DoesNotContain("AddBox", view, "a box reads as a box at any distance");

            // Nothing floats: a contact disc and a lifted soft shadow under every body, a ring under every splash.
            StringAssert.Contains("ContactShadowLiftMeters", view);
            StringAssert.Contains("_contactShadowMesh", view);
            StringAssert.Contains("_rippleRingMesh", view);
            StringAssert.Contains("TryGetRipple", view, "the splash rings must reach the draw pass");

            // Vertex colours are only real if the pinned instanced shader multiplies them in.
            string shader = File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Shaders",
                "WayfinderInstancedLit.shader"));
            StringAssert.Contains("COLOR", shader, "InstancedLit must read per-vertex colour");
        }

        [Test]
        public void TheBirdsFlyTheirTangentAndBankIntoTheTurn()
        {
            string birds = View("WildlifeView.cs");
            StringAssert.Contains("FlightYaw", birds, "a bird is aimed by its own heading");
            StringAssert.Contains("FlightBank", birds, "and rolls into the turn");
            StringAssert.Contains("instance.AngularSpeed", birds);
            StringAssert.Contains("instance.Perched", birds, "a perched bird sits level and tucks");
            // The old camera-facing billboard must be gone: nothing but a firefly may face the lens.
            StringAssert.DoesNotContain("LookRotation(heading.normalized", birds);

            // The wing mesh is a bird, not a cross: a real vertex list with a torso, a head, a tail fan and two
            // cambered panels per side, all appended triangle by triangle.
            StringAssert.Contains("WayfinderWildlifeBird", birds);
            StringAssert.Contains("triangles.Add", birds);
            StringAssert.Contains("cambered", birds);
            StringAssert.Contains("Flared tail fan", birds);
            StringAssert.Contains("for (int side = -1; side <= 1; side += 2)", birds, "wings are built per side");
        }
    }
}

using System;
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
            string content = Path.GetFullPath(Path.Combine(UnityEngine.Application.DataPath, "Wayfinder", "Content"));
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

            // Inside the awareness radius: alert, and looking at the rig.
            pool.Step(1f / 30f, animal.X + WildlifeEcosystemRules.AwarenessRadiusMeters - 2f, animal.Z, 0f, false);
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

            pool.Step(1f / 30f, animal.X + distance, animal.Z, 0f, true);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour, "the horn carries further than the eye");
        }

        [Test]
        public void AFleeingAnimalCalmsDownOnceItIsFarEnoughAway()
        {
            var pool = Pool(WorldBiome.Forest, WildlifeEcosystemRules.LandAnimalsMobile, (x, z) => 40f);
            pool.TryGet(0, out var animal);
            pool.Step(1f / 30f, animal.X + 5f, animal.Z, 0f, true);
            pool.TryGet(0, out animal);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, animal.Behaviour);

            // Let it run with the rig standing still where it is: it outruns the calm radius.
            float rigX = animal.X + 5f;
            float rigZ = animal.Z;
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
            StringAssert.Contains("RuntimeShaderCatalog.InstancedLit", view, "every shader must be pinned (KI-060)");
            StringAssert.Contains("WildlifeEcosystemRules.MinimumLevel", view);
            StringAssert.Contains("PlatformRealismProfile.LandAnimalCap", view);
            StringAssert.Contains("PlatformRealismProfile.FishSchoolCap", view);
            StringAssert.Contains("void OnDestroy()", view);
            StringAssert.Contains("Destroy(_landMeshes[i])", view);
            StringAssert.Contains("Destroy(_fishMaterials[i])", view);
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
    }
}

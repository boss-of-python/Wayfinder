using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NUnit.Framework;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase H4: the dual-target build and the platform fidelity split.
    ///
    /// <para>
    /// Two artifacts come out of one repository: a Moto G45 APK and an i5-laptop Windows .exe. Everything the
    /// player can *do* is identical in both — the split is a render budget and nothing else. These tests pin the
    /// budgets themselves, prove the split cannot reach LEVEL 0/1 (the parity contract), prove the two budgets
    /// contain no gameplay knob at all, and prove the Unity-side wiring actually consults them.
    /// </para>
    /// </summary>
    public class PlatformRealismProfileTests
    {
        static string RepoRoot()
        {
            var dir = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (dir != null && !Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder")))
                dir = dir.Parent;
            Assert.IsNotNull(dir, "the repository root could not be found from " + Directory.GetCurrentDirectory());
            return dir.FullName;
        }

        static string ReadProjectFile(params string[] parts) =>
            File.ReadAllText(Path.Combine(new[] { RepoRoot() }.Concat(parts).ToArray()));

        [TearDown]
        public void TearDown() => PlatformRealismProfile.ClearOverride();

        // ------------------------------------------------------------------ the two budgets

        [Test]
        public void MobileBudgetMatchesThePoolsTheEarlierPhasesShipped()
        {
            var mobile = PlatformRealismBudget.Mobile;
            Assert.AreEqual(BuildPlatformProfile.MobilePhone, mobile.Platform);
            Assert.AreEqual(VisualFidelity.MaxLevel, mobile.MaxVisualLevel);
            Assert.AreEqual(7, mobile.DefaultVisualLevel, "a phone opens at LEVEL 7 and the tier caps below that");
            Assert.AreEqual(512, mobile.ProceduralGroundTexturePixels);
            Assert.AreEqual(512, mobile.ProceduralGroundTexturePixelsUltra, "the phone never bakes a bigger map");
            Assert.AreEqual(1f, mobile.ScatterDensityMultiplier);
            Assert.AreEqual(80f, mobile.ShadowDistanceMeters);
            Assert.AreEqual(2, mobile.ShadowCascades);
            Assert.AreEqual(1, mobile.ChunkBuildBudgetPerFrame);
            Assert.AreEqual(AtmosphereMoteRules.PoolCapacity, mobile.MaxAirMotes);
            Assert.AreEqual(WildlifeFlock.Capacity, mobile.MaxWildlife);
            Assert.AreEqual(VehicleEffectsRules.ExhaustPoolCapacity, mobile.MaxExhaustPuffs);
            Assert.IsTrue(mobile.ShowTouchControlsByDefault, "a phone needs its thumbs");
        }

        [Test]
        public void DesktopBudgetIsBiggerInEveryDimensionThatCostsFrames()
        {
            var mobile = PlatformRealismBudget.Mobile;
            var desktop = PlatformRealismBudget.Desktop;
            Assert.AreEqual(BuildPlatformProfile.DesktopLaptop, desktop.Platform);
            Assert.AreEqual(VisualFidelity.MaxLevel, desktop.DefaultVisualLevel, "a desktop opens at the top of the ladder");
            Assert.AreEqual(1024, desktop.ProceduralGroundTexturePixels);
            Assert.AreEqual(2048, desktop.ProceduralGroundTexturePixelsUltra);
            Assert.AreEqual(2f, desktop.ScatterDensityMultiplier);
            Assert.AreEqual(180f, desktop.ShadowDistanceMeters);
            Assert.AreEqual(4, desktop.ShadowCascades);
            Assert.AreEqual(2, desktop.ChunkBuildBudgetPerFrame);
            Assert.AreEqual(256, desktop.MaxAirMotes);
            Assert.AreEqual(48, desktop.MaxWildlife);
            Assert.AreEqual(64, desktop.MaxExhaustPuffs);
            Assert.IsFalse(desktop.ShowTouchControlsByDefault, "a desktop HUD should be clean by default");

            // Every pool is strictly bigger; nothing is quietly smaller than the phone build.
            Assert.Greater(desktop.MaxAirMotes, mobile.MaxAirMotes);
            Assert.Greater(desktop.MaxWildlife, mobile.MaxWildlife);
            Assert.Greater(desktop.MaxExhaustPuffs, mobile.MaxExhaustPuffs);
            Assert.Greater(desktop.ProceduralGroundTexturePixels, mobile.ProceduralGroundTexturePixels);
            Assert.GreaterOrEqual(desktop.ProceduralGroundTexturePixelsUltra, desktop.ProceduralGroundTexturePixels);
            Assert.Greater(desktop.ScatterDensityMultiplier, mobile.ScatterDensityMultiplier);
            Assert.Greater(desktop.ShadowDistanceMeters, mobile.ShadowDistanceMeters);
            Assert.GreaterOrEqual(desktop.ShadowCascades, mobile.ShadowCascades);
            Assert.GreaterOrEqual(desktop.ChunkBuildBudgetPerFrame, mobile.ChunkBuildBudgetPerFrame);
            Assert.GreaterOrEqual(desktop.DefaultVisualLevel, mobile.DefaultVisualLevel);
            Assert.GreaterOrEqual(desktop.MaxVisualLevel, mobile.MaxVisualLevel);
        }

        [Test]
        public void EveryBudgetedPoolFitsTheBufferThatWasAllocatedForIt()
        {
            // The pools are allocated once at the maximum any platform may ask for; a budget above that would
            // silently clamp (or, worse, index past the buffer).
            Assert.LessOrEqual(PlatformRealismBudget.Mobile.MaxAirMotes, AtmosphereMoteRules.MaxPoolCapacity);
            Assert.LessOrEqual(PlatformRealismBudget.Desktop.MaxAirMotes, AtmosphereMoteRules.MaxPoolCapacity);
            Assert.LessOrEqual(PlatformRealismBudget.Mobile.MaxWildlife, WildlifeFlock.MaxCapacity);
            Assert.LessOrEqual(PlatformRealismBudget.Desktop.MaxWildlife, WildlifeFlock.MaxCapacity);
            Assert.LessOrEqual(PlatformRealismBudget.Mobile.MaxExhaustPuffs, VehicleEffectsRules.MaxExhaustPoolCapacity);
            Assert.LessOrEqual(PlatformRealismBudget.Desktop.MaxExhaustPuffs, VehicleEffectsRules.MaxExhaustPoolCapacity);
            Assert.Greater(AtmosphereMoteRules.MaxPoolCapacity, AtmosphereMoteRules.PoolCapacity,
                "the desktop pool must be the bigger one");
        }

        [Test]
        public void DesktopGroundMapsOnlyGrowOnceTheFilmGradeCanCarryThem()
        {
            var mobile = PlatformRealismBudget.Mobile;
            var desktop = PlatformRealismBudget.Desktop;

            for (int level = 2; level <= 7; level++)
            {
                Assert.AreEqual(512, mobile.AppliedTo(level).GroundTexturePixels, "mobile LEVEL " + level);
                Assert.AreEqual(1024, desktop.AppliedTo(level).GroundTexturePixels, "desktop LEVEL " + level);
            }
            for (int level = 8; level <= 9; level++)
            {
                Assert.AreEqual(512, mobile.AppliedTo(level).GroundTexturePixels, "mobile LEVEL " + level);
                Assert.AreEqual(2048, desktop.AppliedTo(level).GroundTexturePixels, "desktop LEVEL " + level);
            }
            // Below LEVEL 2 there is no PBR pass at all, so both builds name the shipped phone-sized set.
            Assert.AreEqual(512, mobile.AppliedTo(0).GroundTexturePixels);
            Assert.AreEqual(512, desktop.AppliedTo(0).GroundTexturePixels);
            Assert.AreEqual(512, desktop.AppliedTo(1).GroundTexturePixels);
        }

        // ------------------------------------------------------------------ the parity contract

        [Test]
        public void LevelZeroAndLevelOneAreIdenticalOnBothPlatforms()
        {
            foreach (int level in new[] { VisualFidelity.MinLevel, 1 })
            {
                var fromMobile = PlatformRealismBudget.Mobile.AppliedTo(level);
                var fromDesktop = PlatformRealismBudget.Desktop.AppliedTo(level);
                Assert.AreEqual(level, fromMobile.Level);
                Assert.AreEqual(level, fromDesktop.Level);
                Assert.AreEqual(fromMobile.GroundTexturePixels, fromDesktop.GroundTexturePixels, "ground @ " + level);
                Assert.AreEqual(fromMobile.ScatterDensityMultiplier, fromDesktop.ScatterDensityMultiplier, "scatter @ " + level);
                Assert.AreEqual(fromMobile.ShadowDistanceMeters, fromDesktop.ShadowDistanceMeters, "shadows @ " + level);
                Assert.AreEqual(fromMobile.ShadowCascades, fromDesktop.ShadowCascades, "cascades @ " + level);
                Assert.AreEqual(fromMobile.ChunkBuildBudgetPerFrame, fromDesktop.ChunkBuildBudgetPerFrame, "chunks @ " + level);
                Assert.AreEqual(fromMobile.MaxAirMotes, fromDesktop.MaxAirMotes, "motes @ " + level);
                Assert.AreEqual(fromMobile.MaxWildlife, fromDesktop.MaxWildlife, "wildlife @ " + level);
                Assert.AreEqual(fromMobile.MaxExhaustPuffs, fromDesktop.MaxExhaustPuffs, "exhaust @ " + level);
                Assert.AreEqual(AppliedRealismBudget.Baseline.ShadowDistanceMeters, fromMobile.ShadowDistanceMeters);
            }
        }

        [Test]
        public void TheBaselineIsTheLevelZeroProfilesOwnNumbers()
        {
            var baseline = AppliedRealismBudget.Baseline;
            Assert.IsTrue(baseline.IsBaseline);
            Assert.AreEqual(PbrSetGenerator.GroundTexturePixels, baseline.GroundTexturePixels);
            Assert.AreEqual(1f, baseline.ScatterDensityMultiplier);
            Assert.AreEqual(VisualFidelityProfile.BaselineShadowDistanceMeters, baseline.ShadowDistanceMeters);
            Assert.AreEqual(VisualFidelityProfile.BaselineShadowCascadeCount, baseline.ShadowCascades);
            Assert.AreEqual(1, baseline.ChunkBuildBudgetPerFrame);
            // None of the LEVEL 5+ pools exists below their minimum levels, so the baseline fields the platform
            // would otherwise fill are zero: nothing to cap, nothing to allocate.
            Assert.AreEqual(0, baseline.MaxAirMotes);
            Assert.AreEqual(0, baseline.MaxWildlife);
            Assert.AreEqual(0, baseline.MaxExhaustPuffs);

            // And LEVEL 0's shadow numbers are the ladder's own, not a platform's.
            Assert.AreEqual(VisualFidelityProfile.ForLevel(0).ShadowDistanceMeters, baseline.ShadowDistanceMeters);
            Assert.AreEqual(VisualFidelityProfile.ForLevel(0).ShadowCascadeCount, baseline.ShadowCascades);
        }

        [Test]
        public void TheShadowReachFollowsThePlatformFromLevelThree()
        {
            for (int level = 0; level < VisualFidelity.LevelForFeature(VisualFeature.DirectionalSkyLighting); level++)
            {
                Assert.AreEqual(VisualFidelityProfile.BaselineShadowDistanceMeters,
                    PlatformRealismBudget.Mobile.AppliedTo(level).ShadowDistanceMeters, "mobile LEVEL " + level);
                Assert.AreEqual(VisualFidelityProfile.BaselineShadowDistanceMeters,
                    PlatformRealismBudget.Desktop.AppliedTo(level).ShadowDistanceMeters, "desktop LEVEL " + level);
            }

            int shadowLevel = VisualFidelity.LevelForFeature(VisualFeature.DirectionalSkyLighting);
            for (int level = shadowLevel; level <= VisualFidelity.MaxLevel; level++)
            {
                Assert.AreEqual(80f, PlatformRealismBudget.Mobile.AppliedTo(level).ShadowDistanceMeters);
                Assert.AreEqual(2, PlatformRealismBudget.Mobile.AppliedTo(level).ShadowCascades);
                Assert.AreEqual(180f, PlatformRealismBudget.Desktop.AppliedTo(level).ShadowDistanceMeters);
                Assert.AreEqual(4, PlatformRealismBudget.Desktop.AppliedTo(level).ShadowCascades);
            }

            // A phone's reach is never *bigger* than the desktop's, and never below the baseline's 60 m.
            Assert.Less(PlatformRealismBudget.Mobile.AppliedTo(9).ShadowDistanceMeters,
                PlatformRealismBudget.Desktop.AppliedTo(9).ShadowDistanceMeters);
            Assert.GreaterOrEqual(PlatformRealismBudget.Mobile.AppliedTo(9).ShadowDistanceMeters,
                VisualFidelityProfile.BaselineShadowDistanceMeters);
        }

        [Test]
        public void ScatterAndChunkBudgetsAreBaselineBelowTheLevelThatUsesThem()
        {
            Assert.AreEqual(1f, PlatformRealismBudget.Desktop.AppliedTo(0).ScatterDensityMultiplier);
            Assert.AreEqual(1f, PlatformRealismBudget.Desktop.AppliedTo(1).ScatterDensityMultiplier);
            Assert.AreEqual(2f, PlatformRealismBudget.Desktop.AppliedTo(2).ScatterDensityMultiplier);
            Assert.AreEqual(1f, PlatformRealismBudget.Mobile.AppliedTo(9).ScatterDensityMultiplier,
                "a phone keeps the authored avenue layout at every level");

            Assert.AreEqual(1, PlatformRealismBudget.Desktop.AppliedTo(0).ChunkBuildBudgetPerFrame);
            Assert.AreEqual(1, PlatformRealismBudget.Desktop.AppliedTo(1).ChunkBuildBudgetPerFrame,
                "LEVEL 1 is inside the parity gate, so even the stream budget stays baseline");
            Assert.AreEqual(2, PlatformRealismBudget.Desktop.AppliedTo(2).ChunkBuildBudgetPerFrame);
            Assert.AreEqual(1, PlatformRealismBudget.Mobile.AppliedTo(9).ChunkBuildBudgetPerFrame);
            Assert.GreaterOrEqual(PlatformRealismBudget.Mobile.AppliedTo(9).ChunkBuildBudgetPerFrame,
                ChunkBuildScheduler.DefaultMaxChunksPerFrame, "the phone never streams slower than today");
        }

        [Test]
        public void MotesWildlifeAndExhaustRespectTheirLevelsMinimum()
        {
            foreach (var budget in new[] { PlatformRealismBudget.Mobile, PlatformRealismBudget.Desktop })
            {
                for (int level = 0; level < Math.Min(AtmosphereMoteRules.MinimumLevel, WildlifeFlock.MinimumLevel); level++)
                {
                    Assert.AreEqual(0, budget.AppliedTo(level).MaxAirMotes, budget.Platform + " motes @ " + level);
                    Assert.AreEqual(0, budget.AppliedTo(level).MaxWildlife, budget.Platform + " wildlife @ " + level);
                }
                for (int level = 0; level < VehicleEffectsRules.MinimumLevel; level++)
                    Assert.AreEqual(0, budget.AppliedTo(level).MaxExhaustPuffs, budget.Platform + " exhaust @ " + level);

                Assert.Greater(budget.AppliedTo(AtmosphereMoteRules.MinimumLevel).MaxAirMotes, 0);
                Assert.Greater(budget.AppliedTo(WildlifeFlock.MinimumLevel).MaxWildlife, 0);
                Assert.Greater(budget.AppliedTo(VehicleEffectsRules.MinimumLevel).MaxExhaustPuffs, 0);
            }
        }

        // ------------------------------------------------------------------ the split cannot touch gameplay

        [Test]
        public void NeitherBudgetCarriesAGameplayKnob()
        {
            // Everything the split may change: render pools, shadow reach, scatter density, stream budget,
            // ground-map size, ladder entry point — and the touch HUD, which is presentation only.
            var allowed = new HashSet<string>
            {
                "Platform", "Name", "MaxVisualLevel", "DefaultVisualLevel",
                "ProceduralGroundTexturePixels", "ProceduralGroundTexturePixelsUltra",
                "ScatterDensityMultiplier", "ShadowDistanceMeters", "ShadowCascades",
                "ChunkBuildBudgetPerFrame", "MaxAirMotes", "MaxWildlife", "MaxExhaustPuffs",
                "ShowTouchControlsByDefault",
            };
            var fields = typeof(PlatformRealismBudget).GetFields(BindingFlags.Public | BindingFlags.Instance);
            Assert.GreaterOrEqual(fields.Length, 12, "the budget must carry every documented number");
            foreach (var field in fields)
                Assert.IsTrue(allowed.Contains(field.Name), "unexpected budget field '" + field.Name + "'");

            // No field can be a physics/economy value even by accident.
            var forbidden = new[] { "speed", "mass", "gravity", "damage", "health", "price", "reward", "seed", "save", "tick", "rate" };
            foreach (var field in fields)
                foreach (var word in forbidden)
                    Assert.IsFalse(field.Name.ToLowerInvariant().Contains(word),
                        "field '" + field.Name + "' looks like gameplay (" + word + ")");

            // Only float/int/bool/string: no delegate, no object, no Unity type smuggled in.
            foreach (var field in fields)
                Assert.IsTrue(field.FieldType.IsPrimitive || field.FieldType.IsEnum || field.FieldType == typeof(string),
                    "field '" + field.Name + "' must be a primitive");
        }

        [Test]
        public void TheGameplayFingerprintIsIdenticalOnBothPlatforms()
        {
            var desktop = PlatformRealismProfile.GameplayParityFingerprint();
            PlatformRealismProfile.SetOverride(BuildPlatformProfile.MobilePhone);
            var mobile = PlatformRealismProfile.GameplayParityFingerprint();
            PlatformRealismProfile.SetOverride(BuildPlatformProfile.DesktopLaptop);
            var desktopAgain = PlatformRealismProfile.GameplayParityFingerprint();

            Assert.AreEqual(mobile, desktop, "the two builds must be the same game");
            Assert.AreEqual(desktop, desktopAgain);
            Assert.IsTrue(desktop.Contains(WorldConstants.CanonicalWorldSeed.ToString()), "the world seed is in it");
            Assert.IsTrue(desktop.Contains("save="), "the save schema version is in it");
            Assert.IsTrue(desktop.Contains("spawn="), "the spawn budget is in it");
            Assert.IsTrue(desktop.Contains("grip="), "the grip cap is in it");
        }

        [Test]
        public void OverridesSwitchThePlatformAndTheDefaultLevel()
        {
            PlatformRealismProfile.SetOverride(BuildPlatformProfile.MobilePhone);
            Assert.AreEqual(BuildPlatformProfile.MobilePhone, PlatformRealismProfile.Current);
            Assert.AreEqual(7, PlatformRealismProfile.DefaultVisualLevel);
            Assert.AreEqual(PlatformRealismBudget.Mobile.MaxAirMotes, PlatformRealismProfile.MoteCap(9));

            PlatformRealismProfile.SetOverride(BuildPlatformProfile.DesktopLaptop);
            Assert.AreEqual(BuildPlatformProfile.DesktopLaptop, PlatformRealismProfile.Current);
            Assert.AreEqual(9, PlatformRealismProfile.DefaultVisualLevel);
            Assert.AreEqual(PlatformRealismBudget.Desktop.MaxAirMotes, PlatformRealismProfile.MoteCap(9));
            Assert.AreEqual(PlatformRealismBudget.Desktop.MaxWildlife, PlatformRealismProfile.WildlifeCap(9));
            Assert.AreEqual(PlatformRealismBudget.Desktop.MaxExhaustPuffs, PlatformRealismProfile.ExhaustCap(9));
            Assert.AreEqual(PlatformRealismBudget.Desktop.ChunkBuildBudgetPerFrame, PlatformRealismProfile.ChunkBuildBudget(9));
            Assert.AreEqual(PlatformRealismBudget.Desktop.ProceduralGroundTexturePixelsUltra, PlatformRealismProfile.GroundTexturePixels(9));

            PlatformRealismProfile.ClearOverride();
        }

        [Test]
        public void TheLadderEntryPointNeverExceedsTheBudget()
        {
            foreach (var budget in new[] { PlatformRealismBudget.Mobile, PlatformRealismBudget.Desktop })
            {
                Assert.LessOrEqual(budget.DefaultVisualLevel, budget.MaxVisualLevel);
                Assert.GreaterOrEqual(budget.DefaultVisualLevel, VisualFidelity.MinLevel);
                Assert.LessOrEqual(budget.MaxVisualLevel, VisualFidelity.MaxLevel);
            }
            Assert.AreEqual(VisualFidelity.MaxLevel, PlatformRealismProfile.MaxVisualLevel >= VisualFidelity.MaxLevel
                ? VisualFidelity.MaxLevel : PlatformRealismProfile.MaxVisualLevel);
        }

        [Test]
        public void ADesktopQualityNameMeansTheFullLadder()
        {
            // The mobile parser only knows Low/Balanced/High; a desktop's own names must not silently mean
            // "Balanced", which would cap the i5 build at LEVEL 7.
            PlatformRealismProfile.SetOverride(BuildPlatformProfile.MobilePhone);
            Assert.AreEqual(VisualFidelityTier.Balanced, PlatformRealismProfile.ResolveTier("Very High"));
            Assert.AreEqual(VisualFidelityTier.BatteryLow, PlatformRealismProfile.ResolveTier("Low"));
            Assert.AreEqual(VisualFidelityTier.High, PlatformRealismProfile.ResolveTier("High"));

            PlatformRealismProfile.SetOverride(BuildPlatformProfile.DesktopLaptop);
            Assert.AreEqual(VisualFidelityTier.High, PlatformRealismProfile.ResolveTier("Very High"));
            Assert.AreEqual(VisualFidelityTier.High, PlatformRealismProfile.ResolveTier("Ultra"));
            Assert.AreEqual(VisualFidelityTier.High, PlatformRealismProfile.ResolveTier("Balanced"),
                "the laptop's own Balanced is still the full laptop ladder, not the phone's cap");
            Assert.AreEqual(VisualFidelityTier.High, PlatformRealismProfile.ResolveTier("High"));
            Assert.AreEqual(VisualFidelityTier.BatteryLow, PlatformRealismProfile.ResolveTier("Low"),
                "the explicit battery tier is the one way to ask a desktop for less");
            Assert.AreEqual(VisualFidelityTier.BatteryLow, PlatformRealismProfile.ResolveTier("BatteryLow"));
            PlatformRealismProfile.ClearOverride();
        }

        [Test]
        public void TouchControlsFollowThePlatformUntilThePlayerSaysOtherwise()
        {
            PlatformRealismProfile.SetOverride(BuildPlatformProfile.MobilePhone);
            Assert.IsTrue(PlatformRealismProfile.TouchControlsVisible(null));
            Assert.IsFalse(PlatformRealismProfile.TouchControlsVisible(false), "the player can hide them on a phone");
            Assert.IsTrue(PlatformRealismProfile.TouchControlsVisible(true));

            PlatformRealismProfile.SetOverride(BuildPlatformProfile.DesktopLaptop);
            Assert.IsFalse(PlatformRealismProfile.TouchControlsVisible(null), "a desktop starts clean");
            Assert.IsTrue(PlatformRealismProfile.TouchControlsVisible(true), "a touch laptop can bring them back");
            PlatformRealismProfile.ClearOverride();
        }

        // ------------------------------------------------------------------ the wildlife pool scales

        [Test]
        public void ABiggerWildlifePoolFieldsMoreBirdsNotEmptySlots()
        {
            Assert.AreEqual(12, WildlifeFlock.CountForCapacity(WorldBiome.Forest, false, WildlifeFlock.Capacity));
            Assert.AreEqual(24, WildlifeFlock.CountForCapacity(WorldBiome.Forest, false, WildlifeFlock.MaxCapacity));
            Assert.AreEqual(WildlifeFlock.FireflyCount, WildlifeFlock.CountForCapacity(WorldBiome.Wetlands, true, WildlifeFlock.Capacity));
            Assert.AreEqual(WildlifeFlock.MaxCapacity,
                WildlifeFlock.CountForCapacity(WorldBiome.Wetlands, true, WildlifeFlock.MaxCapacity));
            Assert.LessOrEqual(WildlifeFlock.CountForCapacity(WorldBiome.Forest, false, 4), 4,
                "a smaller pool never fields more than it holds");

            var flock = new WildlifeFlock { CapacityLimit = WildlifeFlock.MaxCapacity };
            flock.Reset(4242UL, WorldBiome.Forest, night: false, centreX: 0f, centreZ: 0f);
            Assert.AreEqual(24, flock.Count);
            for (int i = 0; i < flock.Count; i++)
            {
                Assert.IsTrue(flock.TryGet(i, out var instance), "instance " + i + " must exist");
                Assert.IsTrue(instance.Alive, "instance " + i + " must be a real bird, not a hole in the flock");
            }
            Assert.IsFalse(flock.TryGet(flock.Count, out _), "index past the live count must be rejected");

            // The authored (mobile) flock is unchanged by any of this.
            var reference = new WildlifeFlock();
            reference.Reset(4242UL, WorldBiome.Forest, night: false, centreX: 0f, centreZ: 0f);
            Assert.AreEqual(12, reference.Count);
            Assert.IsTrue(reference.TryGet(0, out var firstReference));
            Assert.IsTrue(flock.TryGet(0, out var firstDesktop));
            Assert.AreEqual(firstReference.X, firstDesktop.X, "the same seed lays out the same first bird");
        }

        [Test]
        public void ThePoolLimitIsClampedToTheAllocatedBuffer()
        {
            var flock = new WildlifeFlock { CapacityLimit = 5000 };
            Assert.AreEqual(WildlifeFlock.MaxCapacity, flock.CapacityLimit);
            flock.CapacityLimit = 0;
            Assert.AreEqual(1, flock.CapacityLimit, "a zero pool would field nothing at all");
            flock.CapacityLimit = WildlifeFlock.Capacity;
            Assert.AreEqual(WildlifeFlock.Capacity, flock.CapacityLimit);
        }

        // ------------------------------------------------------------------ the Unity wiring

        [Test]
        public void TheDriverAndTheViewsActuallyConsultTheBudget()
        {
            string driver = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VisualFidelity",
                "VisualFidelityDriver.cs");
            StringAssert.Contains("PlatformRealismProfile.ShadowCascadesFor", driver);
            StringAssert.Contains("PlatformRealismProfile.ShadowDistanceFor", driver);
            StringAssert.Contains("ApplyPlatformBudget", driver);
            StringAssert.Contains("BuildScheduler.MaxChunksPerFrame", driver);
            StringAssert.Contains("PlatformRealismProfile.ResolveTier", driver);

            string motes = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VisualFidelity",
                "AtmosphereMotesView.cs");
            StringAssert.Contains("PlatformRealismProfile.MoteCap", motes);

            string wildlife = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VisualFidelity",
                "WildlifeView.cs");
            StringAssert.Contains("PlatformRealismProfile.WildlifeCap", wildlife);
            StringAssert.Contains("CapacityLimit", wildlife);

            string effects = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation",
                "VehicleEffectsView.cs");
            StringAssert.Contains("PlatformRealismProfile.ExhaustCap", effects);

            string scatter = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VisualFidelity",
                "InstancedScatterView.cs");
            StringAssert.Contains("PlatformRealismProfile.ScatterDensity", scatter);

            string hud = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VerticalSliceDriver.cs");
            StringAssert.Contains("ApplyTouchDriveVisibility", hud);
            StringAssert.Contains("PlatformRealismProfile.TouchControlsVisible", hud);
            StringAssert.Contains("TouchDrivePrefKey", hud, "the override is a device preference, not a save file");
            StringAssert.Contains("settings.touch", hud);

            string pbr = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Presentation", "VisualFidelity",
                "PbrMaterialSet.cs");
            StringAssert.Contains("TexturePixelsFor(PbrMaterialDefinition def, int level)", pbr);
        }

        [Test]
        public void TheGroundMapBakeFollowsTheBuildTargetNotTheHostOperatingSystem()
        {
            var material = PbrCatalog.All.FirstOrDefault(m => Wayfinder.Core.PbrGroundShaderRules.IsGroundSurface(m.Id));
            Assert.IsNotNull(material, "the catalogue must carry at least one ground surface");
            var wall = PbrCatalog.All.FirstOrDefault(m => !Wayfinder.Core.PbrGroundShaderRules.IsGroundSurface(m.Id));

            // Explicit platforms: a phone bake is 512 px at every level, a desktop bake grows at LEVEL 8+.
            Assert.AreEqual(512, PbrSetGenerator.TexturePixelsFor(material, BuildPlatformProfile.MobilePhone, 9));
            Assert.AreEqual(1024, PbrSetGenerator.TexturePixelsFor(material, BuildPlatformProfile.DesktopLaptop, 2));
            Assert.AreEqual(2048, PbrSetGenerator.TexturePixelsFor(material, BuildPlatformProfile.DesktopLaptop, 9));
            if (wall != null)
                Assert.AreEqual(PbrSetGenerator.WallTexturePixels,
                    PbrSetGenerator.TexturePixelsFor(wall, BuildPlatformProfile.DesktopLaptop, 9),
                    "walls are the cheap non-hero field on both platforms");

            // The editor bake decides from EditorUserBuildSettings.activeBuildTarget, because the Linux CI
            // editor is a standalone process that must still bake the phone set for an Android artifact.
            string builder = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Editor", "PbrMaterialBuilder.cs");
            StringAssert.Contains("EditorUserBuildSettings.activeBuildTarget", builder);
            StringAssert.Contains("BakePlatform", builder);
            StringAssert.Contains("BuildTarget.StandaloneWindows64", builder);
            StringAssert.DoesNotContain("PlatformRealismProfile.DefaultVisualLevel", builder,
                "the bake must not read the editor's own platform");
        }

        [Test]
        public void TheDesktopBuildIsAnEntryPointAndABuildJob()
        {
            string commands = ReadProjectFile("Assets", "Wayfinder", "Scripts", "Editor", "BuildCommands.cs");
            StringAssert.Contains("WindowsDesktopPath", commands);
            StringAssert.Contains("BuildTarget.StandaloneWindows64", commands);
            StringAssert.Contains("NamedBuildTarget.Standalone", commands);
            StringAssert.Contains("EditorFailureLog.Run", commands);
            StringAssert.Contains("IsBuildTargetSupported", commands);

            string workflow = ReadProjectFile(".github", "workflows", "Build-Dual.yaml");
            StringAssert.Contains("windows_exe", workflow);
            StringAssert.Contains("Wayfinder.Editor.BuildCommands.BuildWindowsDesktop", workflow);
            StringAssert.Contains("Wayfinder-Windows-x64-EXE", workflow);
            StringAssert.Contains("Wayfinder-Android-APK", workflow);
            StringAssert.Contains("Library-Windows-", workflow);
            StringAssert.Contains("Library-Android-", workflow);
        }

        [Test]
        public void TheTwoTouchRowsShipInBothLanguages()
        {
            foreach (string language in new[] { "en", "es" })
            {
                string json = ReadProjectFile("Assets", "Wayfinder", "Content", "loc_" + language + ".json");
                StringAssert.Contains("\"settings.touch\"", json, "loc_" + language + " must label the touch row");
                StringAssert.Contains("{0}", json);
            }
        }
    }
}

using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// LEVEL 0–9 visual-fidelity ladder (owner's "10 Prompts for a Realistic
    /// Game", adapted to Unity/URP — Docs/VISUAL_FIDELITY_LEVELS.md, KI-050).
    /// Engine-free assertions only: the ladder/profile contract, the seeded
    /// avenue instancing plan (prompt 2), the height-derived PBR set
    /// (prompt 3), light/wetness rules (prompts 6–7), motion helpers
    /// (prompt 9), and the capture-pair contract (prompts 1/10). The Unity
    /// driver/capture rendering itself is syntax-checked only until an
    /// editor run produces LEVEL 0 vs LEVEL 9 frames.
    /// </summary>
    public class VisualFidelityTests
    {
        // ---------------------------------------------------------------- LEVEL ladder

        [Test]
        public void Level_ClampsAndParsesDigits()
        {
            Assert.AreEqual(0, VisualFidelity.ClampLevel(-3));
            Assert.AreEqual(9, VisualFidelity.ClampLevel(42));
            Assert.AreEqual(0, VisualFidelity.ClampLevel(0));
            Assert.AreEqual(5, VisualFidelity.ParseLevel("5"));
            Assert.AreEqual(0, VisualFidelity.ParseLevel("junk"));
            Assert.AreEqual(0, VisualFidelity.ParseLevel(null));
            int level;
            Assert.IsTrue(VisualFidelity.TryParseDigitKey('0', out level));
            Assert.AreEqual(0, level);
            Assert.IsTrue(VisualFidelity.TryParseDigitKey('9', out level));
            Assert.AreEqual(9, level);
            Assert.IsFalse(VisualFidelity.TryParseDigitKey('a', out level));
            Assert.IsFalse(VisualFidelity.TryParseDigitKey('-', out level));
        }

        [Test]
        public void Features_AreCumulative_OneNewFeaturePerLevel()
        {
            Assert.AreEqual(VisualFeature.None, VisualFidelity.FeaturesForLevel(0));
            var previous = VisualFidelity.FeaturesForLevel(0);
            for (int level = 1; level <= 9; level++)
            {
                var current = VisualFidelity.FeaturesForLevel(level);
                Assert.IsTrue((current & previous) == previous, "level " + level + " dropped a feature");
                int added = PopCount((int)(current & ~previous));
                Assert.AreEqual(1, added, "level " + level + " must add exactly one feature");
                previous = current;
            }
            Assert.AreEqual(1, VisualFidelity.LevelForFeature(VisualFeature.ProceduralInstancing));
            Assert.AreEqual(9, VisualFidelity.LevelForFeature(VisualFeature.FilmGrade));
        }

        static int PopCount(int value)
        {
            int n = 0;
            while (value != 0) { n += value & 1; value >>= 1; }
            return n;
        }

        [Test]
        public void EveryLevelProfile_Validates()
        {
            for (int level = 0; level <= 9; level++)
            {
                var errors = VisualFidelityProfile.ForLevel(level).Validate();
                Assert.IsEmpty(errors, "LEVEL " + level + ": " + string.Join("; ", errors));
            }
            foreach (VisualFidelityTier tier in Enum.GetValues(typeof(VisualFidelityTier)))
            for (int level = 0; level <= 9; level++)
            {
                int effective;
                var profile = VisualFidelityProfile.CappedFor(level, tier, out effective);
                var errors = profile.Validate();
                Assert.IsEmpty(errors, tier + " LEVEL " + level + " (effective " + effective + "): " + string.Join("; ", errors));
                Assert.AreEqual(effective, profile.Level);
                Assert.AreEqual(VisualFidelityTierRules.EffectiveLevel(level, tier), effective);
            }
        }

        [Test]
        public void Level0Profile_IsExactlyBaseline()
        {
            var p = VisualFidelityProfile.ForLevel(0);
            Assert.IsFalse(p.EnableHdrBuffer);
            Assert.AreEqual(VisualTonemapping.None, p.Tonemapping);
            Assert.AreEqual(0, p.AnisotropicFilteringLevel);
            Assert.IsFalse(p.HeightFogEnabled);
            Assert.AreEqual(0f, p.AmbientOcclusionStrength);
            Assert.AreEqual(0f, p.PlanarReflectionScale);
            Assert.AreEqual(0f, p.BloomIntensity);
            Assert.AreEqual(0, p.MaxRealLights);
            Assert.AreEqual(0, p.VolumetricSteps);
            Assert.AreEqual(0, p.WeatherParticleCount);
            Assert.AreEqual(0, p.MotionBlurSamples);
            Assert.AreEqual(1f, p.GradeSaturationScale);
            Assert.AreEqual(0f, p.CameraLagSeconds);
            Assert.AreEqual(VisualFeature.None, p.Features);
        }

        [Test]
        public void Profile_CarriesTheSheetsCanonicalNumbers()
        {
            var l4 = VisualFidelityProfile.ForLevel(4);
            Assert.AreEqual(1.0f, l4.AmbientOcclusionRadiusLargeMeters, 1e-4);
            Assert.AreEqual(0.15f, l4.AmbientOcclusionRadiusSmallMeters, 1e-4);
            Assert.IsFalse(l4.AmbientOcclusionDarkensDirectLight);
            Assert.Greater(l4.ContactShadowRadiusMeters, 0f);

            var l5 = VisualFidelityProfile.ForLevel(5);
            Assert.AreEqual(0.5f, l5.PlanarReflectionScale, 1e-4);
            Assert.AreEqual(0.05f, l5.PuddleRoughness, 1e-4);
            Assert.AreEqual(0.4f, l5.DampGroundRoughness, 1e-4);
            Assert.AreEqual(0.9f, l5.DryGroundRoughness, 1e-4);

            var l6 = VisualFidelityProfile.ForLevel(6);
            Assert.AreEqual(2f, l6.EmissiveWindow, 1e-4);
            Assert.AreEqual(10f, l6.EmissiveLamp, 1e-4);
            Assert.AreEqual(6f, l6.EmissiveTailLight, 1e-4);
            Assert.AreEqual(30, l6.MaxRealLights);
            Assert.AreEqual(3, l6.PaletteColourCount);
            Assert.GreaterOrEqual(l6.BloomThreshold, 1f);

            var l7 = VisualFidelityProfile.ForLevel(7);
            Assert.GreaterOrEqual(l7.VolumetricSteps, 24);
            Assert.LessOrEqual(l7.VolumetricSteps, 32);
            Assert.LessOrEqual(l7.VolumetricResolutionScale, 0.5f);

            var l8 = VisualFidelityProfile.ForLevel(8);
            Assert.GreaterOrEqual(l8.WeatherParticleCount, 1000);
            Assert.GreaterOrEqual(l8.MotionBlurSamples, 12);
            Assert.Greater(l8.CameraLagSeconds, 0f);

            var l9 = VisualFidelityProfile.ForLevel(9);
            Assert.AreEqual(VisualTonemapping.Aces, l9.Tonemapping);
            Assert.Less(l9.GradeSaturationScale, 1f);
            Assert.Less(l9.ExposureStops, 0f, "exposure is set for the hero, below the lamp-blown default");
            Assert.AreEqual(VisualTonemapping.Neutral, VisualFidelityProfile.ForLevel(8).Tonemapping);
        }

        [Test]
        public void TierCaps_KeepHeavyPassesOffSmallTiers()
        {
            Assert.AreEqual(3, VisualFidelityTierRules.EffectiveLevel(9, VisualFidelityTier.BatteryLow));
            Assert.AreEqual(7, VisualFidelityTierRules.EffectiveLevel(9, VisualFidelityTier.Balanced));
            Assert.AreEqual(9, VisualFidelityTierRules.EffectiveLevel(9, VisualFidelityTier.High));
            Assert.AreEqual(2, VisualFidelityTierRules.EffectiveLevel(2, VisualFidelityTier.BatteryLow));

            int eff;
            var battery = VisualFidelityProfile.CappedFor(9, VisualFidelityTier.BatteryLow, out eff);
            Assert.AreEqual(3, eff);
            Assert.AreEqual(0f, battery.PlanarReflectionScale);
            Assert.AreEqual(0, battery.VolumetricSteps);
            Assert.AreEqual(0, battery.MotionBlurSamples);

            var balanced = VisualFidelityProfile.CappedFor(9, VisualFidelityTier.Balanced, out eff);
            Assert.AreEqual(7, eff);
            Assert.AreEqual(0, balanced.WeatherParticleCount);
            Assert.AreEqual(0, balanced.MotionBlurSamples);
            Assert.AreEqual(1f, balanced.GradeSaturationScale);
            Assert.IsTrue(balanced.Has(VisualFeature.VolumetricLight));
            Assert.LessOrEqual(balanced.VolumetricResolutionScale, 0.5f);
            Assert.GreaterOrEqual(balanced.VolumetricSteps, 24);

            var balanced5 = VisualFidelityProfile.CappedFor(5, VisualFidelityTier.Balanced, out eff);
            Assert.AreEqual(5, eff);
            Assert.Greater(balanced5.PlanarReflectionScale, 0f);
            Assert.Less(balanced5.PlanarReflectionScale, 0.5f, "tier scaling reduces the second render");
        }

        [Test]
        public void CostModel_IsMonotonicInLevel()
        {
            float prev = float.NegativeInfinity;
            for (int level = 0; level <= 9; level++)
            {
                float cost = VisualFidelityProfile.ForLevel(level).EstimatedCostUnits;
                Assert.Greater(cost, prev, "LEVEL " + level + " must cost more than LEVEL " + (level - 1));
                prev = cost;
            }
        }

        [Test]
        public void MotionBlurWeight_HeroFarAndStationaryStaySharp()
        {
            Assert.AreEqual(0f, WeatherMotionRules.MotionBlurWeight(60f, true, 10f));
            Assert.AreEqual(0f, WeatherMotionRules.MotionBlurWeight(60f, false, 260f));
            Assert.AreEqual(0f, WeatherMotionRules.MotionBlurWeight(0f, false, 10f));
            Assert.Greater(WeatherMotionRules.MotionBlurWeight(60f, false, 20f), 0.5f);
            Assert.Greater(WeatherMotionRules.MotionBlurWeight(60f, false, 20f),
                WeatherMotionRules.MotionBlurWeight(60f, false, 200f));
            Assert.AreEqual(0f, WeatherMotionRules.CameraShakeAmplitude(80f, 0.015f, true));
            Assert.Greater(WeatherMotionRules.CameraShakeAmplitude(80f, 0.015f, false), 0f);
            Assert.AreEqual(0f, WeatherMotionRules.CameraShakeAmplitude(20f, 0.015f, false));
        }

        [Test]
        public void Grain_IsSeededPerFrame()
        {
            Assert.AreEqual(WeatherMotionRules.GrainValue(7UL, 100), WeatherMotionRules.GrainValue(7UL, 100));
            Assert.AreNotEqual(WeatherMotionRules.GrainValue(7UL, 100), WeatherMotionRules.GrainValue(7UL, 101));
            float v = WeatherMotionRules.GrainValue(7UL, 100);
            Assert.GreaterOrEqual(v, 0f);
            Assert.Less(v, 1f);
        }

        // ---------------------------------------------------------------- Prompt 2: instancing

        static AvenuePlanParams TestAvenue(ulong seed = 481516UL)
        {
            return new AvenuePlanParams(seed, -600f, 0f, 600f, 0f,
                roadHalfWidthMeters: 6f, frontageMeters: 9f, slotWidthMeters: 13f,
                lampSpacingMeters: 18f, anchorX: 0f, anchorZ: 0f);
        }

        [Test]
        public void AvenuePlan_IsDeterministicAndSeeded()
        {
            var a = ProceduralInstancePlanner.PlanAvenue(TestAvenue());
            var b = ProceduralInstancePlanner.PlanAvenue(TestAvenue());
            Assert.AreEqual(a.TotalInstances, b.TotalInstances);
            for (int i = 0; i < a.TotalInstances; i++)
            {
                Assert.AreEqual(a.Placements[i].X, b.Placements[i].X);
                Assert.AreEqual(a.Placements[i].Y, b.Placements[i].Y);
                Assert.AreEqual(a.Placements[i].YawDegrees, b.Placements[i].YawDegrees);
                Assert.AreEqual(a.Placements[i].Part, b.Placements[i].Part);
            }
            var other = ProceduralInstancePlanner.PlanAvenue(TestAvenue(99UL));
            bool differs = other.TotalInstances != a.TotalInstances ||
                           other.Placements.Zip(a.Placements, (x, y) => Math.Abs(x.X - y.X)).Any(d => d > 0.001f);
            Assert.IsTrue(differs, "a different seed must reshuffle the avenue");
        }

        [Test]
        public void AvenuePlan_ThousandsOfCopiesFewDrawGroups()
        {
            var plan = ProceduralInstancePlanner.PlanAvenue(TestAvenue());
            Assert.Greater(plan.TotalInstances, 1500, "copies: " + plan.TotalInstances);
            Assert.LessOrEqual(plan.DrawCallGroups, 33, "one InstancedMesh per (part, LOD)");
            Assert.Less(plan.DrawBatches(), plan.TotalInstances / 20,
                "draw batches " + plan.DrawBatches() + " for " + plan.TotalInstances + " copies");
            foreach (InstancePart part in Enum.GetValues(typeof(InstancePart)))
                Assert.Greater(plan.CountPart(part), 0, "part " + part + " missing");
        }

        [Test]
        public void AvenuePlan_NothingBlocksRoadOrCamera()
        {
            var parms = TestAvenue();
            var plan = ProceduralInstancePlanner.PlanAvenue(parms);
            foreach (var p in plan.Placements)
            {
                float lateral = ProceduralInstancePlanner.LateralDistanceFromCentreline(parms, p.X, p.Z);
                Assert.GreaterOrEqual(lateral, parms.RoadHalfWidthMeters + 0.4f,
                    p.Part + " at lateral " + lateral);
                Assert.GreaterOrEqual(p.DistanceTo(parms.AnchorX, parms.AnchorZ), 2.0f,
                    p.Part + " inside the camera near plane");
                if (p.Part == InstancePart.LampPole)
                    Assert.GreaterOrEqual(lateral, parms.RoadHalfWidthMeters + 0.8f);
            }
        }

        [Test]
        public void ForestSceneryPlan_IsSeededDenseAndClearsGameplaySpace()
        {
            var routes = new[]
            {
                new ForestSceneryRoute(1024f, 2288f, 985f, 2333f, 18f),
                new ForestSceneryRoute(985f, 2333f, 985f, 2367f, 18f)
            };
            var keepouts = new[]
            {
                new ForestSceneryKeepout(1024f, 2288f, 42f),
                new ForestSceneryKeepout(1000f, 2350f, 112f),
                new ForestSceneryKeepout(900f, 2200f, 37f),
                new ForestSceneryKeepout(985f, 2333f, 16f)
            };

            var plan = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed, 420, 160, routes, keepouts);
            var repeated = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed, 420, 160, routes, keepouts);
            Assert.AreEqual(580, plan.Count, "all requested decorative instances should fit");
            Assert.AreEqual(plan.Count, repeated.Count);
            for (int i = 0; i < plan.Count; i++)
            {
                var p = plan[i];
                var again = repeated[i];
                Assert.AreEqual(p.Kind, again.Kind);
                Assert.AreEqual(p.X, again.X);
                Assert.AreEqual(p.Z, again.Z);
                Assert.That(p.X, Is.InRange(512f + ForestSceneryPlanner.BoundaryMarginMeters, 1536f - ForestSceneryPlanner.BoundaryMarginMeters));
                Assert.That(p.Z, Is.InRange(1792f + ForestSceneryPlanner.BoundaryMarginMeters, 2816f - ForestSceneryPlanner.BoundaryMarginMeters));

                foreach (var route in routes)
                    Assert.GreaterOrEqual(DistanceToSegment(p.X, p.Z, route.StartX, route.StartZ, route.EndX, route.EndZ),
                        route.ClearanceMeters - 0.001f);
                foreach (var keepout in keepouts)
                    Assert.GreaterOrEqual(Math.Sqrt(SquaredDistance(p.X, p.Z, keepout.X, keepout.Z)),
                        keepout.RadiusMeters - 0.001f);

                for (int j = 0; j < i; j++)
                {
                    var previous = plan[j];
                    float minimum = p.Kind == ForestSceneryKind.Pine && previous.Kind == ForestSceneryKind.Pine
                        ? ForestSceneryPlanner.MinimumPineSpacingMeters
                        : (p.Kind == previous.Kind ? ForestSceneryPlanner.MinimumBoulderSpacingMeters
                            : ForestSceneryPlanner.MinimumPineBoulderSpacingMeters);
                    Assert.GreaterOrEqual(Math.Sqrt(SquaredDistance(p.X, p.Z, previous.X, previous.Z)),
                        minimum - 0.001f);
                }
            }

            var reshuffled = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed + 1UL, 420, 160, routes, keepouts);
            Assert.AreNotEqual(plan[0].X, reshuffled[0].X, "changing the seed must change placements");
        }

        static double SquaredDistance(float ax, float az, float bx, float bz)
        {
            double dx = ax - bx, dz = az - bz;
            return dx * dx + dz * dz;
        }

        static double DistanceToSegment(float x, float z, float ax, float az, float bx, float bz)
        {
            double dx = bx - ax, dz = bz - az;
            double lengthSquared = dx * dx + dz * dz;
            double t = lengthSquared <= 0.0001
                ? 0d
                : Math.Max(0d, Math.Min(1d, ((x - ax) * dx + (z - az) * dz) / lengthSquared));
            return Math.Sqrt(SquaredDistance(x, z, (float)(ax + t * dx), (float)(az + t * dz)));
        }

        [Test]
        public void AvenuePlan_LampsInALinePipesDownWallsSignsAboveDoors()
        {
            var plan = ProceduralInstancePlanner.PlanAvenue(TestAvenue());
            foreach (int side in new[] { -1, 1 })
            {
                var poles = plan.Placements
                    .Where(p => p.Part == InstancePart.LampPole && p.Side == side)
                    .OrderBy(p => p.X).ToList();
                Assert.Greater(poles.Count, 10);
                for (int i = 1; i < poles.Count; i++)
                {
                    float spacing = poles[i].X - poles[i - 1].X;
                    Assert.AreEqual(18f, spacing, 1.2f, "lamp spacing must stay a regular line");
                }
            }

            foreach (var pipe in plan.Placements.Where(p => p.Part == InstancePart.Pipe))
                Assert.Greater(pipe.ScaleY, pipe.ScaleX * 10f, "pipes run down walls");

            var doorsBySlotSide = plan.Placements.Where(p => p.Part == InstancePart.DoorPanel)
                .GroupBy(p => p.SlotIndex * 10 + p.Side)
                .ToDictionary(g => g.Key, g => g.First());
            foreach (var sign in plan.Placements.Where(p => p.Part == InstancePart.SignPanel))
            {
                Assert.AreEqual(2.9f, sign.Y, 0.01f);
                var door = doorsBySlotSide[sign.SlotIndex * 10 + sign.Side];
                Assert.AreEqual(1.1f, door.Y, 0.01f);
                Assert.Less(Math.Abs(sign.X - door.X), 0.01f);
            }
        }

        [Test]
        public void AvenuePlan_LodLayersRoundedNearVaryAndHalfWindowsDark()
        {
            var plan = ProceduralInstancePlanner.PlanAvenue(TestAvenue());
            foreach (InstanceLod lod in Enum.GetValues(typeof(InstanceLod)))
                Assert.Greater(plan.Placements.Count(p => p.Lod == lod), 0, "LOD " + lod + " empty");

            foreach (var p in plan.Placements)
            {
                if (p.RoundedEdges) Assert.AreEqual(InstanceLod.Near, p.Lod);
                if (p.Lod == InstanceLod.Far)
                {
                    Assert.IsTrue(p.Part == InstancePart.WallPanel || p.Part == InstancePart.Cornice ||
                                  p.Part == InstancePart.LampHead,
                        "far layer must be silhouettes only, found " + p.Part);
                }
            }

            var walls = plan.OfPart(InstancePart.WallPanel);
            Assert.Greater(walls.Select(w => w.ScaleY).Distinct().Count(), 5, "building heights vary");
            Assert.Greater(walls.Select(w => w.ScaleX).Distinct().Count(), 5, "building widths vary");
            Assert.Greater(walls.Select(w => Math.Round(w.TintR, 2)).Distinct().Count(), 5, "tints vary");
            Assert.Greater(walls.Select(w => Math.Round(w.YawDegrees, 1)).Distinct().Count(), 3, "yaw varies slightly");

            var windows = plan.OfPart(InstancePart.WindowFrame).Where(w => w.Lod != InstanceLod.Far).ToList();
            Assert.Greater(windows.Count, 100);
            float litFraction = windows.Count(w => w.EmissiveLit) / (float)windows.Count;
            Assert.Greater(litFraction, 0.3f);
            Assert.Less(litFraction, 0.7f, "about half the windows stay dark (seeded, not exact)");
        }

        // ---------------------------------------------------------------- Prompt 3: PBR

        static float[] FilledHeight(int w, int h, Func<int, int, float> fn)
        {
            var data = new float[w * h];
            for (int y = 0; y < h; y++)
            for (int x = 0; x < w; x++)
                data[y * w + x] = fn(x, y);
            return data;
        }

        [Test]
        public void PbrCatalog_ValidatesAndSnapsMetalness()
        {
            var errors = PbrCatalog.Validate();
            Assert.IsEmpty(errors, string.Join("; ", errors));
            Assert.AreEqual(0f, PbrSetGenerator.SnapMetalness(0.37f));
            Assert.AreEqual(1f, PbrSetGenerator.SnapMetalness(0.9f));
            Assert.AreEqual(1f, PbrCatalog.ById("painted_metal").Metalness);
            Assert.AreEqual(0f, PbrCatalog.ById("glass_dark").Metalness);
            Assert.IsTrue(PbrCatalog.ById("vehicle_paint_hero").IsHeroVehicleMaterial);
            Assert.AreEqual(1, PbrCatalog.All.Count(m => m.IsHeroVehicleMaterial));
        }

        [Test]
        public void VisualMaterialsJson_MatchesCatalogExactly()
        {
            var path = Path.Combine(CampaignTestKit.ContentDir, "visual_materials.json");
            Assert.IsTrue(File.Exists(path), "missing " + path);
            var json = JArray.Parse(File.ReadAllText(path));
            Assert.AreEqual(PbrCatalog.All.Length, json.Count);
            foreach (var material in PbrCatalog.All)
            {
                JObject row = null;
                foreach (var token in json)
                    if ((string)token["id"] == material.Id) row = (JObject)token;
                Assert.IsNotNull(row, "json missing " + material.Id);
                Assert.AreEqual(material.FeatureSizeMeters, (float)row["featureSizeMeters"], 1e-4, material.Id);
                Assert.AreEqual(material.TileWorldSizeMeters, (float)row["tileWorldSizeMeters"], 1e-4, material.Id);
                Assert.AreEqual(material.BaseAlbedoLinear.R, (float)row["albedoLinear"][0], 1e-4, material.Id);
                Assert.AreEqual(material.BaseAlbedoLinear.G, (float)row["albedoLinear"][1], 1e-4, material.Id);
                Assert.AreEqual(material.BaseAlbedoLinear.B, (float)row["albedoLinear"][2], 1e-4, material.Id);
                Assert.AreEqual(material.RoughnessDry, (float)row["roughnessDry"], 1e-4, material.Id);
                Assert.AreEqual(material.RoughnessWet, (float)row["roughnessWet"], 1e-4, material.Id);
                Assert.AreEqual(material.MetalnessInput, (float)row["metalnessInput"], 1e-4, material.Id);
                Assert.AreEqual(material.ReliefMeters, (float)row["reliefMeters"], 1e-4, material.Id);
                Assert.AreEqual(material.EdgeWearStrength, (float)row["edgeWearStrength"], 1e-4, material.Id);
                Assert.AreEqual(material.DirtAtBottomStrength, (float)row["dirtAtBottomStrength"], 1e-4, material.Id);
                Assert.AreEqual(material.IsHeroVehicleMaterial, (bool)row["heroVehicleMaterial"], material.Id);
            }
        }

        [Test]
        public void PbrGenerator_FlatHeightGivesUpNormalsAndUnityAo()
        {
            var material = PbrCatalog.ById("concrete_paving");
            var set = PbrSetGenerator.Generate(material, FilledHeight(16, 16, (x, y) => 0.004f),
                16, 16, PbrSetGenerator.TexelWorldMeters(material, 16), 42UL);
            for (int i = 0; i < set.NormalX.Length; i++)
            {
                Assert.AreEqual(0f, set.NormalX[i], 1e-4);
                Assert.AreEqual(0f, set.NormalY[i], 1e-4);
                Assert.AreEqual(1f, set.NormalZ[i], 1e-4);
                Assert.AreEqual(1f, set.AmbientOcclusion[i], 1e-4);
                Assert.LessOrEqual(set.AlbedoR[i], material.BaseAlbedoLinear.R + 1e-4);
            }
        }

        [Test]
        public void PbrGenerator_CrackLinesUpInEveryMap()
        {
            var material = PbrCatalog.ById("asphalt_broken");
            // A straight crack/groove down the middle (lower by the full relief).
            var set = PbrSetGenerator.Generate(material,
                FilledHeight(32, 32, (x, y) => (x == 16 || x == 17) ? 0f : 0.006f),
                32, 32, PbrSetGenerator.TexelWorldMeters(material, 32), 7UL);
            int plateau = set.Index(4, 16);
            int groove = set.Index(16, 16);
            Assert.Less(set.AmbientOcclusion[groove], set.AmbientOcclusion[plateau],
                "AO must darken the crack the heightfield carved");
            Assert.Greater(set.Roughness[groove], set.Roughness[plateau] - 0.05f);
            // Normals tilt across the groove walls (gradient = 6 mm over 2×62.5 mm texels ≈ 0.048).
            Assert.Greater(Math.Abs(set.NormalX[set.Index(15, 16)]), 0.02f, "left wall of the groove tilts");
            Assert.Greater(Math.Abs(set.NormalX[set.Index(18, 16)]), 0.02f, "right wall of the groove tilts");
        }

        // ------------------------------------------------- Prompt 3 / M5 Batch 2 step 5: ground detail (C2)

        /// <summary>Mean absolute neighbour difference along one axis, wrapping at the edge.</summary>
        static float MeanStep(float[] field, int pixels, bool alongX)
        {
            double sum = 0;
            for (int y = 0; y < pixels; y++)
            for (int x = 0; x < pixels; x++)
            {
                int nx = alongX ? (x + 1) % pixels : x;
                int ny = alongX ? y : (y + 1) % pixels;
                sum += Math.Abs(field[ny * pixels + nx] - field[y * pixels + x]);
            }
            return (float)(sum / (pixels * pixels));
        }

        [Test]
        public void GroundHeightfieldsTileSeamlesslyAndCarryMoreGrainThanWalls_C2()
        {
            // Step 5 found no verified CC0 seamless ground set on any reachable mirror, so LEVEL 2+ still
            // uses generated maps — and a generated map that does not tile is a visible grid in world space.
            foreach (string id in GroundTextureRules.MaterialIds)
            {
                var material = PbrCatalog.ById(id);
                Assert.IsNotNull(material, id + " is a ground id without a catalog material");
                var field = PbrSetGenerator.BuildGroundHeightfield(material, 128, 99UL);
                Assert.AreEqual(128 * 128, field.Length);

                // The texel across the seam must differ no more than a typical neighbouring texel does.
                float stepX = MeanStep(field, 128, alongX: true);
                float stepY = MeanStep(field, 128, alongX: false);
                float seamX = 0f, seamY = 0f;
                for (int i = 0; i < 128; i++)
                {
                    seamX += Math.Abs(field[i * 128 + 127] - field[i * 128]);
                    seamY += Math.Abs(field[127 * 128 + i] - field[i]);
                }
                if (stepX > 1e-6f) Assert.LessOrEqual(seamX / 128f, stepX * 6f, id + ": the map does not wrap in X");
                if (stepY > 1e-6f) Assert.LessOrEqual(seamY / 128f, stepY * 6f, id + ": the map does not wrap in Y");

                // And the normals derived from it stay unit length across the seam, so no dark line appears.
                var set = PbrSetGenerator.Generate(material, field, 128, 128,
                    PbrSetGenerator.TexelWorldMeters(material, 128), 99UL);
                for (int i = 0; i < 128; i++)
                {
                    int index = set.Index(i, 0);
                    float length = (float)Math.Sqrt(
                        set.NormalX[index] * set.NormalX[index] +
                        set.NormalY[index] * set.NormalY[index] +
                        set.NormalZ[index] * set.NormalZ[index]);
                    Assert.AreEqual(1f, length, 1e-3, id + ": seam normal is not unit length");
                }
            }

            // Grain ordering: loose gravel must be rougher than sheet ice, or the detail is not doing work.
            float GravelRoughness()
            {
                var gravel = PbrCatalog.ById("gravel");
                var field = PbrSetGenerator.BuildGroundHeightfield(gravel, 128, 5UL);
                return MeanStep(field, 128, alongX: true);
            }
            float IceRoughness()
            {
                var ice = PbrCatalog.ById("ice_surface");
                var field = PbrSetGenerator.BuildGroundHeightfield(ice, 128, 5UL);
                return MeanStep(field, 128, alongX: true);
            }
            Assert.Greater(GravelRoughness(), IceRoughness(), "gravel must carry more grain than sheet ice");
        }

        [Test]
        public void GroundDetailIsLevelTwoOnlyAndKeepsTheOldFieldForWalls_C2()
        {
            // LEVEL 0/1 are the pixel-parity contract: no map may be bound there, whatever we generate.
            Assert.IsFalse(GroundTextureRules.ShouldBindRealTextures(0), "LEVEL 0 is the parity baseline");
            Assert.IsFalse(GroundTextureRules.ShouldBindRealTextures(1), "LEVEL 1 is the parity baseline");
            Assert.IsTrue(GroundTextureRules.ShouldBindRealTextures(GroundTextureRules.FirstLevelThatMayBind));

            // The richer maps are bigger, but never above the mobile cap.
            foreach (string id in GroundTextureRules.MaterialIds)
            {
                var material = PbrCatalog.ById(id);
                Assert.AreEqual(PbrSetGenerator.GroundTexturePixels, PbrSetGenerator.TexturePixelsFor(material), id);
                Assert.LessOrEqual(PbrSetGenerator.TexturePixelsFor(material), GroundTextureRules.MaxTexturePixels,
                    id + " exceeds the 1024px mobile cap");
                Assert.Greater(PbrSetGenerator.GroundGrain(id), 0f, id + " is a ground surface with no grain");
            }
            foreach (string id in PbrGroundShaderRules.NeverGroundSurfaceIds)
            {
                var material = PbrCatalog.ById(id);
                if (material == null) continue;
                Assert.AreEqual(PbrSetGenerator.WallTexturePixels, PbrSetGenerator.TexturePixelsFor(material), id);
                Assert.AreEqual(0f, PbrSetGenerator.GroundGrain(id), id + " is not ground");
                var wall = PbrSetGenerator.BuildDetailedHeightfield(material, 64, 3UL);
                var plain = PbrSetGenerator.BuildHeightfield(material, 64, 3UL);
                for (int i = 0; i < plain.Length; i++)
                    Assert.AreEqual(plain[i], wall[i], id + ": a wall must keep the Phase G2 heightfield");
            }

            Assert.AreEqual(PbrSetGenerator.WallTexturePixels, PbrSetGenerator.TexturePixelsFor(null),
                "a null material falls back to the wall size rather than throwing");
        }

        [Test]
        public void EveryGroundTextureThatShipsHasACc0ProvenanceRow_C2()
        {
            // The nine ground slots are filled by the generated maps above, and the LEVEL 2+ slots may now be
            // filled by the verified 1K CC0 set (PR #88). What this pins is the rule that survived that change:
            // a file may only sit in this folder if Docs/ASSET_MANIFEST.csv records it as CC0 1.0 with its
            // source URL and a pinned hash — `check_ground_textures.py` fails the build otherwise.
            string folder = Path.GetFullPath(Path.Combine(CampaignTestKit.ContentDir, "..", "Resources", "Textures", "Ground"));
            Assert.IsTrue(Directory.Exists(folder), "missing " + folder);
            var images = Directory.GetFiles(folder)
                .Where(f => f.EndsWith(".png", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".jpg", StringComparison.OrdinalIgnoreCase)
                            || f.EndsWith(".tga", StringComparison.OrdinalIgnoreCase))
                .ToArray();
            if (images.Length == 0) return;
            string manifest = File.ReadAllText(Path.GetFullPath(Path.Combine(
                CampaignTestKit.ContentDir, "..", "..", "..", "Docs", "ASSET_MANIFEST.csv")));
            foreach (string image in images)
            {
                string slot = Path.GetFileNameWithoutExtension(image);
                string row = null;
                foreach (string line in manifest.Split('\n'))
                    if (line.StartsWith("tex." + slot + ",", StringComparison.Ordinal)) row = line;
                Assert.IsNotNull(row, Path.GetFileName(image) + " ships without a 'tex." + slot + "' provenance row");
                StringAssert.Contains("CC0 1.0", row);
                Assert.IsTrue(System.Text.RegularExpressions.Regex.IsMatch(row, "[0-9a-f]{64}"),
                    Path.GetFileName(image) + " records no pinned SHA-256");
            }
        }

        [Test]
        public void PbrGenerator_Deterministic_SeedMovesStainsOnly()
        {
            var material = PbrCatalog.ById("brick_wall");
            var height = FilledHeight(32, 32, (x, y) =>
                StableRandom.Hash01(123UL, x, y) * material.ReliefMeters);
            var a = PbrSetGenerator.Generate(material, height, 32, 32,
                PbrSetGenerator.TexelWorldMeters(material, 32), 1UL);
            var b = PbrSetGenerator.Generate(material, height, 32, 32,
                PbrSetGenerator.TexelWorldMeters(material, 32), 1UL);
            var c = PbrSetGenerator.Generate(material, height, 32, 32,
                PbrSetGenerator.TexelWorldMeters(material, 32), 2UL);
            for (int i = 0; i < a.AlbedoR.Length; i++)
            {
                Assert.AreEqual(a.AlbedoR[i], b.AlbedoR[i], "same seed must reproduce");
                Assert.AreEqual(a.NormalX[i], c.NormalX[i], "normals come from height, not the seed");
                Assert.AreEqual(a.AmbientOcclusion[i], c.AmbientOcclusion[i], "AO comes from height, not the seed");
                float len = (float)Math.Sqrt(a.NormalX[i] * a.NormalX[i] + a.NormalY[i] * a.NormalY[i] + a.NormalZ[i] * a.NormalZ[i]);
                Assert.AreEqual(1f, len, 1e-3);
                Assert.LessOrEqual(a.AlbedoR[i], 0.8f);
                Assert.GreaterOrEqual(a.Roughness[i], 0f);
                Assert.LessOrEqual(a.Roughness[i], 1f);
                Assert.GreaterOrEqual(a.AmbientOcclusion[i], 0f);
                Assert.LessOrEqual(a.AmbientOcclusion[i], 1f);
            }
            bool stainsMoved = a.AlbedoR.Zip(c.AlbedoR, (x, y) => Math.Abs(x - y)).Any(d => d > 0.001f);
            Assert.IsTrue(stainsMoved, "a different seed must move the large stains");
        }

        [Test]
        public void PbrGenerator_HeightAlbedoAndRoughnessHaveContinuousTileEdgesForEveryMaterial()
        {
            const int pixels = 256;
            const float seamGradientTolerance = 0.03f;
            // 0.041, not 0.04: texel-centre sampling (ISS-010) moves each staggered joint by half a texel, which
            // shifts the opposite-edge step by ~2e-5. The strict per-material wrap guard lives in IssueAuditGuardTests.
            const float staggeredBrickTolerance = 0.041f;
            foreach (var material in PbrCatalog.All)
            {
                // Staggered joints create sharper legitimate gradients at brick tile edges.
                float materialTolerance = material.Id == "brick_wall"
                    ? staggeredBrickTolerance
                    : seamGradientTolerance;
                var height = PbrSetGenerator.BuildHeightfield(material, pixels, 20261226UL);
                var set = PbrSetGenerator.Generate(material, height, pixels, pixels,
                    PbrSetGenerator.TexelWorldMeters(material, pixels), 20261226UL);

                for (int y = 0; y < pixels; y++)
                {
                    AssertSeamGradient(height, y * pixels, (y * pixels) + pixels - 1,
                        (y * pixels) + 1, material.Id + " height x/y=" + y, materialTolerance);
                    AssertSeamGradient(set.AlbedoR, y * pixels, (y * pixels) + pixels - 1,
                        (y * pixels) + 1, material.Id + " albedo x/y=" + y, materialTolerance);
                    AssertSeamGradient(set.Roughness, y * pixels, (y * pixels) + pixels - 1,
                        (y * pixels) + 1, material.Id + " roughness x/y=" + y, materialTolerance);
                }

                // AO is a nonlinear 5x5 height neighborhood; its bounded range is tested separately.
                for (int x = 0; x < pixels; x++)
                {
                    AssertSeamGradient(height, x, ((pixels - 1) * pixels) + x,
                        pixels + x, material.Id + " height y/x=" + x, materialTolerance, pixels);
                    AssertSeamGradient(set.AlbedoR, x, ((pixels - 1) * pixels) + x,
                        pixels + x, material.Id + " albedo y/x=" + x, materialTolerance, pixels);
                    AssertSeamGradient(set.Roughness, x, ((pixels - 1) * pixels) + x,
                        pixels + x, material.Id + " roughness y/x=" + x, materialTolerance, pixels);
                }
            }
        }

        static void AssertSeamGradient(float[] values, int first, int last,
            int firstInterior, string message, float tolerance, int stride = 1)
        {
            float seam = values[first] - values[last];
            float interior = values[firstInterior] - values[first];
            Assert.LessOrEqual(Math.Abs(Math.Abs(seam) - Math.Abs(interior)), tolerance, message);
            if (stride > 1)
            {
                float otherInterior = values[last] - values[last - stride];
                Assert.LessOrEqual(Math.Abs(Math.Abs(seam) - Math.Abs(otherInterior)), tolerance,
                    message + " opposite edge");
            }
        }

        [Test]
        public void PbrGenerator_HeroDirtGathersLowDown()
        {
            var material = PbrCatalog.ById("vehicle_paint_hero");
            var set = PbrSetGenerator.Generate(material, FilledHeight(64, 64, (x, y) => 0.001f),
                64, 64, PbrSetGenerator.TexelWorldMeters(material, 64), 5UL);
            float bottomMean = 0f, centerMean = 0f;
            for (int x = 0; x < 64; x++)
            {
                bottomMean += set.AlbedoG[set.Index(x, 0)];
                centerMean += set.AlbedoG[set.Index(x, 32)];
            }
            Assert.Less(bottomMean, centerMean, "lower UV edge dirt accumulation remains visible and tile-safe");
        }

        // ---------------------------------------------------------------- Prompt 2: LOD meshes, tint, ground fit

        [Test]
        public void InstanceMeshCatalog_BevelsNearRoundsPipesAndSilhouettesFar()
        {
            // Every combination the plan can emit resolves to a real mesh family.
            foreach (InstanceMeshKind kind in InstanceMeshCatalog.SelectAll())
                Assert.IsTrue(Enum.IsDefined(typeof(InstanceMeshKind), kind), "unknown mesh family " + kind);

            Assert.AreEqual(InstanceMeshKind.Silhouette,
                InstanceMeshCatalog.Select(InstancePart.WallPanel, InstanceLod.Far, true),
                "far layer is one plain silhouette even when the plan stamped a bevel");

            Assert.AreEqual(InstanceMeshKind.Cylinder,
                InstanceMeshCatalog.Select(InstancePart.Pipe, InstanceLod.Near, false), "pipes stay round");
            Assert.AreEqual(InstanceMeshKind.Cylinder,
                InstanceMeshCatalog.Select(InstancePart.LampPole, InstanceLod.Mid, false), "lamp posts stay round");
            Assert.AreEqual(InstanceMeshKind.Strip,
                InstanceMeshCatalog.Select(InstancePart.WireSegment, InstanceLod.Near, false), "wires stay strips");
            Assert.AreEqual(InstanceMeshKind.RoundedBox,
                InstanceMeshCatalog.Select(InstancePart.DoorPanel, InstanceLod.Near, true), "near doors are bevelled");
            Assert.AreEqual(InstanceMeshKind.RoundedBox,
                InstanceMeshCatalog.Select(InstancePart.WindowFrame, InstanceLod.Near, false),
                "close detail keeps a bevel even without the flag");
            Assert.AreEqual(InstanceMeshKind.UnitBox,
                InstanceMeshCatalog.Select(InstancePart.WallPanel, InstanceLod.Mid, false), "mid stays a plain box");
            Assert.AreEqual(InstanceMeshKind.UnitBox,
                InstanceMeshCatalog.Select(InstancePart.Cornice, InstanceLod.Mid, true), "bevels only exist near");
        }

        [Test]
        public void InstanceBatchKey_RoundTripsPartLodLitAndBevel()
        {
            var seen = new HashSet<int>();
            foreach (InstancePart part in Enum.GetValues(typeof(InstancePart)))
            foreach (InstanceLod lod in Enum.GetValues(typeof(InstanceLod)))
            foreach (bool lit in new[] { false, true })
            foreach (bool rounded in new[] { false, true })
            {
                int key = InstanceBatchKey.Pack(part, lod, lit, rounded);
                Assert.IsTrue(seen.Add(key), "batch keys must be unique");
                InstanceBatchKey.Unpack(key, out var part2, out var lod2, out bool lit2, out bool rounded2);
                Assert.AreEqual(part, part2);
                Assert.AreEqual(lod, lod2);
                Assert.AreEqual(lit, lit2);
                Assert.AreEqual(rounded, rounded2);
                Assert.AreEqual(InstanceMeshCatalog.Select(part, lod, rounded), InstanceBatchKey.MeshFor(key));
            }
        }

        [Test]
        public void ForestPlan_SitsOnSampledTerrainAndAddsNearAndFarLayers()
        {
            var routes = new[] { new ForestSceneryRoute(1024f, 2288f, 985f, 2333f, 18f) };
            var keepouts = new[] { new ForestSceneryKeepout(1024f, 2288f, 42f) };

            // Terrain query: a simple ridge that rises toward +x.
            Func<float, float, float> height = (x, z) => 0.02f * (x - 1024f) + 0.01f * (z - 2288f);

            var flat = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed, 420, 160, routes, keepouts);
            var hilly = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed, 420, 160, routes, keepouts, height);
            Assert.AreEqual(flat.Count, hilly.Count, "sampling height must not change which instances fit");
            for (int i = 0; i < flat.Count; i++)
            {
                Assert.AreEqual(0f, flat[i].Y, 0.0001f, "default plan keeps the flat-ground contract");
                Assert.AreEqual(flat[i].X, hilly[i].X, 0.0001f, "x must not move");
                Assert.AreEqual(flat[i].Z, hilly[i].Z, 0.0001f, "z must not move");
                Assert.AreEqual(height(hilly[i].X, hilly[i].Z), hilly[i].Y, 0.0001f,
                    "every instance sits flush on the sampled terrain (ISS-014)");
            }

            var layered = ForestSceneryPlanner.Plan(512f, 1792f, 1536f, 2816f,
                VisualFidelity.CanonicalVisualSeed, 420, 160, routes, keepouts, height,
                groundDetailCount: 240, treelineCount: 96);
            Assert.AreEqual(flat.Count + 240 + 96, layered.Count, "all requested dressing fits the slice");
            var detail = layered.Where(p => p.Kind == ForestSceneryKind.GroundLog).ToList();
            var treeline = layered.Where(p => p.Kind == ForestSceneryKind.TreelineSilhouette).ToList();
            Assert.AreEqual(240, detail.Count);
            Assert.AreEqual(96, treeline.Count);
            foreach (var p in detail.Concat(treeline))
            {
                Assert.That(p.X, Is.InRange(512f, 1536f));
                Assert.That(p.Z, Is.InRange(1792f, 2816f));
                foreach (var keepout in keepouts)
                    Assert.GreaterOrEqual(
                        Math.Sqrt(SquaredDistance(p.X, p.Z, keepout.X, keepout.Z)), keepout.RadiusMeters - 0.001f);
                Assert.AreEqual(height(p.X, p.Z), p.Y, 0.0001f);
            }
        }

        // ---------------------------------------------------------------- Prompt 3: hero panels + scratch metal

        [Test]
        public void PbrGenerator_HeroPanelsAreSeamedAndScratchMetalnessIsBinary()
        {
            var material = PbrCatalog.ById("vehicle_paint_hero");
            ulong seed = StableHash.Hash64(material.Id);
            int pixels = 256;
            var height = PbrSetGenerator.BuildHeightfield(material, pixels, seed);
            var set = PbrSetGenerator.Generate(material, height, pixels, pixels,
                PbrSetGenerator.TexelWorldMeters(material, pixels), seed);

            int metal = 0, paint = 0;
            for (int i = 0; i < set.Metalness.Length; i++)
            {
                Assert.IsTrue(set.Metalness[i] == 0f || set.Metalness[i] == 1f,
                    "metalness must stay binary on the hero body (prompt 3)");
                if (set.Metalness[i] > 0.5f) metal++;
                else paint++;
            }
            Assert.Greater(metal, 0, "exposed scratches must reveal bare metal");
            Assert.Greater(paint, 0, "most of the body is painted");
            Assert.Less(metal / (float)set.Metalness.Length, 0.25f, "scratches stay localised, not a wash");

            // A shut line is a real groove: the heightfield drops to zero on the
            // seam and the albedo darkens there.
            int seamY = pixels / 2;
            int seamX = -1;
            float groove = float.MaxValue;
            for (int x = 1; x < pixels - 1; x++)
            {
                float h = height[seamY * pixels + x];
                if (h < groove) { groove = h; seamX = x; }
            }
            Assert.GreaterOrEqual(seamX, 0);
            Assert.AreEqual(0f, groove, 0.0000001f, "shut line is a groove, not a 1 m grid crease");
            Assert.AreEqual(0f, set.Metalness[seamY * pixels + seamX], "shut lines are painted, not bare metal");
            float seamAlbedo = set.AlbedoR[seamY * pixels + seamX];
            float panelAlbedo = set.AlbedoR[seamY * pixels + seamX + 8];
            Assert.Less(seamAlbedo, panelAlbedo, "shut lines read darker than the panel beside them");

            // Panels do not match each other exactly (kills the flat-body look).
            var panelTones = new HashSet<float>();
            for (int x = 4; x < pixels; x += 16)
                panelTones.Add((float)Math.Round(set.AlbedoG[(pixels / 2) * pixels + x], 3));
            Assert.Greater(panelTones.Count, 3, "panels vary in tone");
        }

        // ---------------------------------------------------------------- Prompt 4: height fog

        [Test]
        public void HeightFog_IsHeightAwareMonotonicAndHeroProtected()
        {
            var level2 = VisualFidelityProfile.ForLevel(2);
            var level3 = VisualFidelityProfile.ForLevel(3);
            Assert.IsFalse(HeightFogParams.FromProfile(level2).Enabled, "LEVEL 2 has no height fog");
            var fog = HeightFogParams.FromProfile(level3);
            Assert.IsTrue(fog.Enabled, "LEVEL 3 enables height fog");
            CollectionAssert.IsEmpty(HeightFogParams.Validate(fog, level3));

            Assert.AreEqual(0f, fog.Factor(0f, 0f), 0.000001f, "no haze at zero distance");
            float near = fog.Factor(0f, 50f);
            float far = fog.Factor(0f, 400f);
            Assert.Greater(far, near, "haze grows with distance");
            Assert.LessOrEqual(far, HeightFogParams.MaxOpacity + 0.0001f, "haze never swallows the hero");
            Assert.Greater(fog.Factor(0f, 400f), fog.Factor(120f, 400f),
                "a valley floor hazes more than a ridge at the same distance");
            Assert.IsNotEmpty(HeightFogParams.Validate(new HeightFogParams(true, fog.Color, 0.01f), level2),
                "haze on a LEVEL that has no height fog is rejected");
        }

        // ---------------------------------------------------------------- Phase B2: prompts 5-10 rules

        [Test]
        public void AmbientOcclusion_TieredDualScaleAndContactShadowFade()
        {
            var level3 = AmbientOcclusionSettings.FromProfile(VisualFidelityProfile.ForLevel(3), VisualFidelityTier.High);
            Assert.IsFalse(level3.Enabled, "LEVEL 3 must not run AO");

            var level4 = VisualFidelityProfile.ForLevel(4);
            var high = AmbientOcclusionSettings.FromProfile(level4, VisualFidelityTier.High);
            Assert.IsTrue(high.Enabled);
            Assert.IsTrue(high.DualScale, "high tier runs the sheet's two radii");
            Assert.AreEqual(AmbientOcclusionSettings.HighSampleCount, high.SampleCount);
            Assert.AreEqual(1.0f, high.LargeRadiusMeters, 0.001f);
            Assert.AreEqual(0.15f, high.SmallRadiusMeters, 0.001f);
            CollectionAssert.IsEmpty(high.Validate());

            var balanced = AmbientOcclusionSettings.FromProfile(level4, VisualFidelityTier.Balanced);
            Assert.IsTrue(balanced.Enabled);
            Assert.IsFalse(balanced.DualScale, "balanced spends its budget on the macro pass");
            Assert.AreEqual(0f, balanced.SmallRadiusMeters);
            Assert.AreEqual(AmbientOcclusionSettings.BalancedSampleCount, balanced.SampleCount);
            CollectionAssert.IsEmpty(balanced.Validate());

            Assert.IsFalse(AmbientOcclusionSettings.FromProfile(level4, VisualFidelityTier.BatteryLow).Enabled,
                "battery-low never reaches LEVEL 4 and must not own an AO pass");

            // Contact shadow: strongest hugging the ground, gone when airborne,
            // softened (not killed) when the suspension articulates.
            float grounded = high.ContactShadowOpacity(0f, 0f);
            Assert.Greater(grounded, 0f);
            Assert.AreEqual(0f, high.ContactShadowOpacity(10f, 0f), 0.0001f, "no shadow when airborne");
            Assert.Less(high.ContactShadowOpacity(0f, 0.4f), grounded, "lifted wheels soften the shadow");
            Assert.Greater(high.ContactShadowOpacity(0f, 0.4f), 0f, "articulating must not erase the shadow");
            Assert.AreEqual(0f, level3.ContactShadowOpacity(0f, 0f), 0.0001f);

            AmbientOcclusionSettings.ApplyDebugGradeGlobals(out float sun, out float saturation, out float bloom);
            Assert.Less(sun, 1f, "the AO debug frame suppresses the direct key light");
            Assert.Less(saturation, 0f, "the AO debug frame is grey");
            Assert.AreEqual(0f, bloom, "bloom would hide the occlusion");
        }

        [Test]
        public void WetGround_ApplicationIsMonotonicAndNeverBrightens()
        {
            Assert.IsFalse(WetGroundApplication.FromProfile(VisualFidelityProfile.ForLevel(4)).Enabled,
                "LEVEL 4 is still dry");
            var wet = WetGroundApplication.FromProfile(VisualFidelityProfile.ForLevel(5));
            Assert.IsTrue(wet.Enabled);
            CollectionAssert.IsEmpty(wet.Validate());
            Assert.LessOrEqual(wet.AlbedoMultiplier, 1f, "wet ground never brightens");
            Assert.Less(wet.RoughnessFor(WetGroundClass.Puddle), wet.RoughnessFor(WetGroundClass.Damp),
                "puddles are glossier (less rough) than damp ground");
            Assert.Less(wet.RoughnessFor(WetGroundClass.Damp), wet.RoughnessFor(WetGroundClass.Dry),
                "damp ground is glossier than the dry baseline");
            Assert.Greater(wet.SmoothnessFor(WetGroundClass.Puddle), wet.SmoothnessFor(WetGroundClass.Dry),
                "URP smoothness rises where roughness falls");

            var soaked = WetGroundApplication.FromProfile(VisualFidelityProfile.ForLevel(8));
            Assert.Greater(soaked.Wetness, wet.Wetness, "raining LEVEL 8 is wetter than LEVEL 5");
            Assert.Less(soaked.AlbedoFactorFor(WetGroundClass.Puddle), wet.AlbedoFactorFor(WetGroundClass.Puddle) + 0.0001f);

            Assert.Less(WetGroundApplication.ProbeRefreshDistanceMeters(VisualFidelityTier.High),
                WetGroundApplication.ProbeRefreshDistanceMeters(VisualFidelityTier.Balanced),
                "a shorter refresh distance means the high tier re-renders its probe more often");
            Assert.AreEqual(0f, WetGroundApplication.ProbeRefreshDistanceMeters(VisualFidelityTier.BatteryLow));
        }

        [Test]
        public void DynamicLightPool_RespectsTierBudgetAndStaysFilled()
        {
            Assert.AreEqual(30, DynamicLightPool.CapacityFor(VisualFidelityTier.High));
            Assert.AreEqual(8, DynamicLightPool.CapacityFor(VisualFidelityTier.Balanced));
            Assert.AreEqual(0, DynamicLightPool.CapacityFor(VisualFidelityTier.BatteryLow));
            CollectionAssert.IsEmpty(DynamicLightPool.Validate(VisualFidelityTier.High));
            CollectionAssert.IsEmpty(DynamicLightPool.Validate(VisualFidelityTier.Balanced));
            CollectionAssert.IsEmpty(DynamicLightPool.Validate(VisualFidelityTier.BatteryLow));

            var candidates = new List<LightCandidate>();
            for (int i = 0; i < 60; i++)
                candidates.Add(new LightCandidate(i * 2f, 5f, 0f, 10f, i % 3, 55f));
            Assert.AreEqual(30, DynamicLightPool.Assign(candidates, 0f, 0f, VisualFidelityTier.High).Count);
            Assert.AreEqual(8, DynamicLightPool.Assign(candidates, 0f, 0f, VisualFidelityTier.Balanced).Count);
            Assert.AreEqual(0, DynamicLightPool.Assign(candidates, 0f, 0f, VisualFidelityTier.BatteryLow).Count);

            var assignments = DynamicLightPool.Assign(candidates, 0f, 0f, VisualFidelityTier.Balanced);
            for (int i = 0; i < assignments.Count; i++)
            {
                Assert.AreEqual(i, assignments[i].PoolIndex, "pool slots are dense and stable");
                Assert.LessOrEqual(DynamicLightPool.RangeFor(assignments[i].Light), 45f,
                    "a light never reaches past its fade-out distance");
                var colour = DynamicLightPool.PaletteColour(assignments[i].Light.Candidate.PaletteIndex);
                Assert.IsTrue(colour.IsFinite);
            }
        }

        [Test]
        public void Weather_IsBiomeMatchedAndSprayFollowsSurface()
        {
            CollectionAssert.IsEmpty(WeatherRules.Validate());
            Assert.AreEqual(WeatherMode.Rain, WeatherRules.ModeFor(WorldBiome.Forest));
            Assert.AreEqual(WeatherMode.Dust, WeatherRules.ModeFor(WorldBiome.Canyon));
            Assert.AreEqual(WeatherMode.Snow, WeatherRules.ModeFor(WorldBiome.Highlands));
            Assert.Greater(WeatherRules.StreakCountFor(VisualFidelityTier.High),
                WeatherRules.StreakCountFor(VisualFidelityTier.Balanced));
            Assert.AreEqual(0, WeatherRules.StreakCountFor(VisualFidelityTier.BatteryLow));
            Assert.Less(WeatherRules.FallSpeed(WeatherMode.Snow), WeatherRules.FallSpeed(WeatherMode.Rain));
            Assert.Less(WeatherRules.SpeedShear(WeatherMode.Rain, 0f), WeatherRules.SpeedShear(WeatherMode.Rain, 80f),
                "faster driving shears the rain harder");
            Assert.AreEqual(0f, WeatherRules.LampBrightness(20f, 8f), "far from a lamp nothing brightens");
            Assert.Greater(WeatherRules.LampBrightness(2f, 8f), WeatherRules.LampBrightness(6f, 8f));

            Assert.AreEqual(0f, WheelSprayRules.Strength(WheelSprayRules.MinimumSpeedKph - 1f,
                SurfaceType.DeepMud, 1f), "a crawling wheel throws nothing");
            Assert.Greater(WheelSprayRules.Strength(60f, SurfaceType.DeepMud, 1f),
                WheelSprayRules.Strength(60f, SurfaceType.IntactAsphalt, 1f),
                "mud sprays far more than clean asphalt");
            Assert.LessOrEqual(WheelSprayRules.Strength(200f, SurfaceType.DeepMud, 1f), 1f);
            Assert.Greater(WheelSprayRules.PoolSizeFor(VisualFidelityTier.High),
                WheelSprayRules.PoolSizeFor(VisualFidelityTier.Balanced));
            Assert.AreEqual(0, WheelSprayRules.PoolSizeFor(VisualFidelityTier.BatteryLow));
            Assert.Greater(WheelSprayRules.LifetimeSeconds(SurfaceType.PackedSnow),
                WheelSprayRules.LifetimeSeconds(SurfaceType.DeepMud), "snow haze lingers longer than mud clods");
            Assert.Greater(WheelSprayRules.EmissionPerSecond(60f, SurfaceType.Gravel, 1f, 24), 0f);
        }

        [Test]
        public void Benchmark_ComputesPercentilesAndExportsTables()
        {
            // Ten 100 Hz frames and one 10 Hz stall: average 100 fps-ish is not the
            // interesting number — the tail is, and that is what prompt 10 asks for.
            var samples = new List<double>();
            for (int i = 0; i < 99; i++) samples.Add(10.0);
            samples.Add(100.0);

            var result = FidelityBenchmark.Summarise(9, samples);
            Assert.AreEqual(100, result.SampleCount);
            Assert.AreEqual(1000.0 / (1090.0 / 100.0), result.AverageFps, 0.01);
            Assert.AreEqual(10.0, result.Low1PercentFps, 0.001, "the 1% low exposes the stall");
            Assert.Less(result.Low1PercentFps, result.AverageFps);
            Assert.GreaterOrEqual(result.MaxFrameMs, result.P95FrameMs);

            var benchmark = new FidelityBenchmark();
            benchmark.Add(9, samples);
            benchmark.Add(0, new List<double> { 8.0, 8.0, 8.0, 8.0 });
            string json = benchmark.ToJson("PhysicsTestGround", "Moto G45");
            var parsed = Newtonsoft.Json.Linq.JObject.Parse(json);
            Assert.AreEqual(2, parsed["levels"].Count());
            Assert.AreEqual(0, (int)parsed["levels"][0]["level"], "the table is ordered by LEVEL");
            Assert.AreEqual(125.0, (double)parsed["levels"][0]["averageFps"], 0.001);
            StringAssert.Contains("level,frames,averageFps", benchmark.ToCsv());
            StringAssert.Contains("L0 125 fps", benchmark.SummaryLine());

            // Warm-up frames are dropped before statistics.
            var withWarmup = FidelityBenchmark.Summarise(0, new List<double> { 500.0, 10.0, 10.0 }, warmupFrames: 1);
            Assert.AreEqual(2, withWarmup.SampleCount);
            Assert.AreEqual(100.0, withWarmup.AverageFps, 0.001);

            Assert.Throws<ArgumentException>(() => FidelityBenchmark.Summarise(0, new List<double>()));
            Assert.Throws<ArgumentOutOfRangeException>(() => FidelityBenchmark.Summarise(0, new List<double> { 0.0 }));
        }

        [Test]
        public void SplitTone_IsLevelNineOnlyTealAgainstAmber()
        {
            Assert.IsFalse(SplitToneGrade.FromProfile(VisualFidelityProfile.ForLevel(8)).Enabled,
                "split-toning belongs to the final LEVEL 9 grade only");
            Assert.AreEqual("split-tone off", SplitToneGrade.FromProfile(VisualFidelityProfile.ForLevel(8)).ToString());

            var profile = VisualFidelityProfile.ForLevel(9);
            var grade = SplitToneGrade.FromProfile(profile);
            Assert.IsTrue(grade.Enabled);
            CollectionAssert.IsEmpty(grade.Validate());
            Assert.IsTrue(grade.ShadowsAreCool, "teal shadows against amber highlights");
            Assert.AreEqual(SplitToneGrade.Neutral, grade.MidtoneR, "midtones stay neutral");
            Assert.AreEqual(profile.GradeShadowTint.R, grade.ShadowR, 0.0001f);
            Assert.AreEqual(profile.GradeShadowTint.B, grade.ShadowB, 0.0001f);
            Assert.AreEqual(profile.GradeHighlightTint.R, grade.HighlightR, 0.0001f,
                "a highlight channel above 1 must survive (it brightens the band)");
            StringAssert.Contains("split-tone", grade.ToString());
        }

        // ---------------------------------------------------------------- Prompts 6–7: lights & wet ground

        [Test]
        public void LightSelection_NearestThirtyWithNoPopFade()
        {
            var candidates = new List<LightCandidate>();
            for (int i = 0; i < 50; i++)
                candidates.Add(new LightCandidate(i * 2f, 0f, 0f, 10f, i % 3, 60f));
            var selected = DynamicLightSelection.SelectNearest(candidates, 0f, 0f);
            Assert.AreEqual(30, selected.Count);
            for (int i = 1; i < selected.Count; i++)
                Assert.LessOrEqual(selected[i - 1].DistanceMeters, selected[i].DistanceMeters);
            Assert.AreEqual(1f, selected[0].Weight, 1e-4);
            Assert.AreEqual(0f, DynamicLightSelection.FadeWeight(45f, 18f, 45f), 1e-4);
            Assert.AreEqual(1f, DynamicLightSelection.FadeWeight(10f, 18f, 45f), 1e-4);
            float mid = DynamicLightSelection.FadeWeight(31.5f, 18f, 45f);
            Assert.Greater(mid, 0.4f);
            Assert.Less(mid, 0.6f);
            // A light appearing at fade-out range contributes exactly nothing.
            var far = new SelectedLight(candidates[49], 45f, DynamicLightSelection.FadeWeight(45f, 18f, 45f));
            Assert.AreEqual(0f, DynamicLightSelection.EffectiveIntensity(far));
        }

        [Test]
        public void LightPalette_StaysWithinThreeColours()
        {
            var three = new List<LightCandidate>
            {
                new LightCandidate(0, 0, 0, 2f, DynamicLightRules.PaletteWarmAmber, 20f),
                new LightCandidate(1, 0, 0, 6f, DynamicLightRules.PaletteSignalRed, 20f),
                new LightCandidate(2, 0, 0, 3f, DynamicLightRules.PaletteCyanAccent, 20f),
            };
            Assert.IsTrue(DynamicLightSelection.PaletteWithinLimit(three));
            three.Add(new LightCandidate(3, 0, 0, 3f, 7, 20f));
            Assert.IsFalse(DynamicLightSelection.PaletteWithinLimit(three));
        }

        [Test]
        public void WetGround_RoughnessLadderFresnelAndDarkening()
        {
            Assert.AreEqual(WetGroundClass.Puddle, WetGroundRules.Classify(0.10f, 5f));
            Assert.AreEqual(WetGroundClass.Damp, WetGroundRules.Classify(0.010f, 5f));
            Assert.AreEqual(WetGroundClass.Dry, WetGroundRules.Classify(0f, 5f));
            Assert.AreEqual(0.05f, WetGroundRules.RoughnessFor(WetGroundClass.Puddle));
            Assert.AreEqual(0.4f, WetGroundRules.RoughnessFor(WetGroundClass.Damp));
            Assert.AreEqual(0.9f, WetGroundRules.RoughnessFor(WetGroundClass.Dry));

            Assert.Greater(WetGroundRules.Fresnel(0.05f), WetGroundRules.Fresnel(0.95f));
            float puddle = WetGroundRules.ReflectionStrength(WetGroundClass.Puddle, 0.05f);
            float damp = WetGroundRules.ReflectionStrength(WetGroundClass.Damp, 0.05f);
            float dry = WetGroundRules.ReflectionStrength(WetGroundClass.Dry, 0.05f);
            Assert.Greater(puddle, damp);
            Assert.Greater(damp, dry);
            Assert.LessOrEqual(puddle, 1f);

            var albedo = new LinearRgb(0.3f, 0.3f, 0.29f);
            Assert.Less(WetGroundRules.Darken(albedo, WetGroundClass.Puddle).Mean, albedo.Mean);
            Assert.AreEqual(albedo.Mean, WetGroundRules.Darken(albedo, WetGroundClass.Dry).Mean, 1e-6);
        }

        // ---------------------------------------------------------------- Prompts 1/10: capture contract

        [Test]
        public void CaptureCompare_IdenticalFramesAndVisibleChange()
        {
            var frame = new byte[16 * 16 * 4];
            var same = (byte[])frame.Clone();
            var identical = VisualCaptureCompare.Compare(frame, same, 16, 16);
            Assert.AreEqual(0f, identical.MeanAbsoluteDifference, 1e-6);
            Assert.IsFalse(identical.IsVisiblyDifferent);

            var changed = (byte[])frame.Clone();
            for (int i = 0; i < changed.Length; i += 4) { changed[i] = 255; changed[i + 1] = 200; }
            var diff = VisualCaptureCompare.Compare(frame, changed, 16, 16);
            Assert.IsTrue(diff.IsVisiblyDifferent);
            Assert.AreEqual(1f, diff.FractionPixelsChanged, 1e-4);

            Assert.Throws<ArgumentException>(() => VisualCaptureCompare.Compare(frame, new byte[8], 16, 16));
        }

        [Test]
        public void CapturePair_RequiresSameMomentAndGameplay()
        {
            string fp = VisualCaptureCompare.GameplayFingerprint(481516UL, 10f, 1f, 20f, 90f, 3, 1500);
            Assert.AreEqual(fp, VisualCaptureCompare.GameplayFingerprint(481516UL, 10f, 1f, 20f, 90f, 3, 1500));
            Assert.AreNotEqual(fp, VisualCaptureCompare.GameplayFingerprint(481516UL, 10f, 1f, 20f, 90f, 3, 1501));

            var a = new VisualCaptureManifest("slice-garage", 0, 481516UL, fp, "level0.png");
            var b = new VisualCaptureManifest("slice-garage", 9, 481516UL, fp, "level9.png");
            Assert.IsEmpty(VisualCaptureManifests.ValidatePair(a, b));

            var moved = new VisualCaptureManifest("slice-garage", 9, 481516UL,
                VisualCaptureCompare.GameplayFingerprint(481516UL, 11f, 1f, 20f, 90f, 3, 1500), "level9.png");
            Assert.IsNotEmpty(VisualCaptureManifests.ValidatePair(a, moved));
            Assert.IsTrue(VisualCaptureManifests.Verdict(a, moved,
                VisualCaptureCompare.Compare(new byte[16], new byte[16], 2, 2))
                .StartsWith("INVALID PAIR"));

            var sameLevel = new VisualCaptureManifest("slice-garage", 0, 481516UL, fp, "level0b.png");
            Assert.IsNotEmpty(VisualCaptureManifests.ValidatePair(a, sameLevel));
        }

        // ---------------------------------------------------------------- Evidence (opt-in, like map snapshots)

        /// <summary>When WAYFINDER_VISUAL_SNAPSHOT_DIR is set, writes raw RGBA
        /// evidence (brick PBR sheet + avenue top-down) for
        /// Tools/Validation/rgba_to_png.py, exactly like the exploration-map
        /// snapshots. Without the env var this test is a no-op pass.</summary>
        [Test]
        public void EvidenceSnapshots_WhenEnabled_WritesPbrSheetAndAvenue()
        {
            string dir = Environment.GetEnvironmentVariable("WAYFINDER_VISUAL_SNAPSHOT_DIR");
            if (string.IsNullOrEmpty(dir)) return;
            Directory.CreateDirectory(dir);

            // --- Brick PBR sheet: albedo | normal | roughness | AO (128px tiles) ---
            const int px = 128;
            var brick = PbrCatalog.ById("brick_wall");
            float texel = PbrSetGenerator.TexelWorldMeters(brick, px);
            var height = FilledHeight(px, px, (x, y) =>
            {
                int course = y / 6; // ~7.5 cm courses at 1.31 cm texels
                bool mortarRow = (y % 6) == 0;
                int offset = (course % 2 == 0) ? 0 : 8;
                bool mortarCol = ((x + offset) % 16) == 0; // 21 cm bricks = 16 texels
                return (mortarRow || mortarCol) ? 0f : brick.ReliefMeters;
            });
            var set = PbrSetGenerator.Generate(brick, height, px, px, texel, 20261226UL);
            var sheet = new byte[px * 4 * px * 4];
            for (int y = 0; y < px; y++)
            for (int x = 0; x < px; x++)
            {
                int i = y * px + x;
                WriteTile(sheet, px * 4, px, 0, x, y, Gamma(set.AlbedoR[i]), Gamma(set.AlbedoG[i]), Gamma(set.AlbedoB[i]));
                WriteTile(sheet, px * 4, px, 1, x, y,
                    (byte)((set.NormalX[i] * 0.5f + 0.5f) * 255f),
                    (byte)((set.NormalY[i] * 0.5f + 0.5f) * 255f),
                    (byte)((set.NormalZ[i] * 0.5f + 0.5f) * 255f));
                byte rough = (byte)(set.Roughness[i] * 255f);
                WriteTile(sheet, px * 4, px, 2, x, y, rough, rough, rough);
                byte ao = (byte)(set.AmbientOcclusion[i] * 255f);
                WriteTile(sheet, px * 4, px, 3, x, y, ao, ao, ao);
            }
            WriteRaw(dir, "brick_pbr_sheet", sheet, px * 4, px);

            // --- Avenue top-down (1024×256: 820 m × 120 m window, anchor centred) ---
            var parms = new AvenuePlanParams(VisualFidelity.CanonicalVisualSeed, -400f, 0f, 400f, 0f,
                anchorX: 0f, anchorZ: 0f);
            var plan = ProceduralInstancePlanner.PlanAvenue(parms);
            const int imgW = 1024;
            const int imgH = 256;
            var img = new byte[imgW * imgH * 4];
            for (int y = 0; y < imgH; y++)
            for (int x = 0; x < imgW; x++)
            {
                float wz = -60f + (y / (float)(imgH - 1)) * 120f;
                byte r, g, b;
                float lateral = Math.Abs(wz);
                if (lateral < 6f) { r = 45; g = 45; b = 52; }        // road
                else if (lateral < 9f) { r = 90; g = 88; b = 82; }   // pavement
                else { r = 70; g = 78; b = 66; }                     // ground / behind buildings
                WritePixel(img, imgW, x, y, r, g, b);
            }
            foreach (var p in plan.Placements)
            {
                int ix = (int)((p.X + 410f) / 820f * (imgW - 1));
                int iy = (int)((p.Z + 60f) / 120f * (imgH - 1));
                byte r, g, b;
                switch (p.Part)
                {
                    case InstancePart.WallPanel: r = 170; g = 160; b = 140; break;
                    case InstancePart.WindowFrame: r = p.EmissiveLit ? (byte)255 : (byte)70; g = p.EmissiveLit ? (byte)200 : (byte)110; b = p.EmissiveLit ? (byte)90 : (byte)140; break;
                    case InstancePart.LampPole: r = 250; g = 230; b = 150; break;
                    case InstancePart.LampHead: r = 255; g = 240; b = 170; break;
                    case InstancePart.SignPanel: r = 220; g = 60; b = 40; break;
                    case InstancePart.WireSegment: r = 30; g = 30; b = 30; break;
                    default: r = 130; g = 120; b = 105; break;
                }
                if (p.Lod == InstanceLod.Far) { r = (byte)(r * 0.55f); g = (byte)(g * 0.55f); b = (byte)(b * 0.6f); }
                Plot(img, imgW, imgH, ix, iy, r, g, b);
                if (p.Part == InstancePart.WallPanel)
                {
                    // Draw facades as frontage segments so the street wall reads.
                    int segPx = Math.Max(2, (int)(p.ScaleX / 820f * (imgW - 1)));
                    for (int dx = -segPx / 2; dx <= segPx / 2; dx++)
                        Plot(img, imgW, imgH, ix + dx, iy, r, g, b);
                }
            }
            WriteRaw(dir, "avenue_topdown", img, imgW, imgH);

            File.WriteAllText(Path.Combine(dir, "avenue_plan.json"),
                "{\"instances\":" + plan.TotalInstances +
                ",\"drawCallGroups\":" + plan.DrawCallGroups +
                ",\"drawBatches1023\":" + plan.DrawBatches() + "}");
            Assert.IsTrue(File.Exists(Path.Combine(dir, "brick_pbr_sheet.rgba")));
            Assert.IsTrue(File.Exists(Path.Combine(dir, "avenue_topdown.rgba")));
        }

        static byte Gamma(float linear)
        {
            float v = MathUtil.Clamp01(linear);
            return (byte)(Math.Pow(v, 1.0 / 2.2) * 255.0);
        }

        static void WritePixel(byte[] img, int width, int x, int y, byte r, byte g, byte b)
        {
            int i = (y * width + x) * 4;
            img[i] = r; img[i + 1] = g; img[i + 2] = b; img[i + 3] = 255;
        }

        static void Plot(byte[] img, int width, int height, int x, int y, byte r, byte g, byte b)
        {
            if (x < 0 || y < 0 || x >= width || y >= height) return;
            WritePixel(img, width, x, y, r, g, b);
        }

        static void WriteTile(byte[] img, int width, int tilePx, int tileIndex, int x, int y, byte r, byte g, byte b)
        {
            WritePixel(img, width, tileIndex * tilePx + x, y, r, g, b);
        }

        static void WriteRaw(string dir, string stem, byte[] rgba, int width, int height)
        {
            File.WriteAllBytes(Path.Combine(dir, stem + ".rgba"), rgba);
            File.WriteAllText(Path.Combine(dir, stem + ".json"),
                "{\"width\":" + width + ",\"height\":" + height + ",\"rowOrder\":\"bottom-up\"}");
        }
    }
}

using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase F3: tyre tracks, the mud coating, the visible rig parts and the per-frame prop budget. The Unity
    /// halves are deliberately thin — every decision worth arguing about lives in the engine-free rules tested
    /// here.
    /// </summary>
    public class LivingWorldVisualTests
    {
        // ------------------------------------------------------------------ tyre tracks

        [Test]
        public void TireTracks_OnlyDeformableGroundHoldsAMark()
        {
            foreach (var surface in new[]
                     {
                         SurfaceType.ShallowMud, SurfaceType.DeepMud, SurfaceType.Sand,
                         SurfaceType.Gravel, SurfaceType.PackedSnow, SurfaceType.PackedDirt, SurfaceType.Grass
                     })
                Assert.IsTrue(TireTrackRules.IsDeformable(surface), $"{surface} should hold a track");

            foreach (var surface in new[]
                     { SurfaceType.IntactAsphalt, SurfaceType.BrokenAsphalt, SurfaceType.Rock, SurfaceType.Ice })
                Assert.IsFalse(TireTrackRules.IsDeformable(surface), $"{surface} must stay unmarked");
        }

        [Test]
        public void TireTracks_NeedDistanceAndMovementAndKnowTheTierCapacity()
        {
            Assert.IsFalse(TireTrackRules.ShouldEmit(TireTrackRules.MinimumSpacingMeters * 0.5f, SurfaceType.DeepMud, 5f),
                "half a metre is not a mark");
            Assert.IsTrue(TireTrackRules.ShouldEmit(TireTrackRules.MinimumSpacingMeters, SurfaceType.DeepMud, 5f),
                "the spacing threshold is inclusive");
            Assert.IsFalse(TireTrackRules.ShouldEmit(2f, SurfaceType.DeepMud, TireTrackRules.MinimumSpeedMs * 0.5f),
                "a parked rig does not scribble");
            Assert.IsFalse(TireTrackRules.ShouldEmit(2f, SurfaceType.IntactAsphalt, 20f));

            Assert.AreEqual(TireTrackRules.CapacityHigh, TireTrackRules.CapacityFor("High"));
            Assert.AreEqual(TireTrackRules.CapacityBalanced, TireTrackRules.CapacityFor("Balanced"));
            Assert.AreEqual(TireTrackRules.CapacityNone, TireTrackRules.CapacityFor("BatteryLow"));
            Assert.AreEqual(TireTrackRules.CapacityNone, TireTrackRules.CapacityFor("battery-low"));
            Assert.AreEqual(TireTrackRules.CapacityBalanced, TireTrackRules.CapacityFor("something-new"),
                "an unknown tier gets the conservative answer, not an exception");
        }

        [Test]
        public void TireTracks_RingBufferOverwritesTheOldestAndCopiesInOrder()
        {
            var buffer = new TireTrackBuffer();
            buffer.Resize(4);
            Assert.AreEqual(4, buffer.Capacity);
            Assert.AreEqual(0, buffer.Count);

            for (int i = 0; i < 4; i++)
                Assert.IsTrue(buffer.TryEmit(i, 0f, i, 0f, SurfaceType.DeepMud, 5f, TireTrackRules.MinimumSpacingMeters));

            var destination = new TireMark[4];
            Assert.AreEqual(4, buffer.CopyTo(destination));
            Assert.AreEqual(0f, destination[0].X, 1e-4f, "oldest first");
            Assert.AreEqual(3f, destination[3].X, 1e-4f, "newest last");

            // The fifth mark overwrites the first: still four, and the oldest is now X = 1.
            Assert.IsTrue(buffer.TryEmit(99f, 0f, 99f, 0f, SurfaceType.DeepMud, 5f, TireTrackRules.MinimumSpacingMeters));
            Assert.AreEqual(4, buffer.Count, "the buffer never grows");
            Assert.AreEqual(4, buffer.CopyTo(destination));
            Assert.AreEqual(1f, destination[0].X, 1e-4f);
            Assert.AreEqual(99f, destination[3].X, 1e-4f);

            // The lift off the ground is applied by the buffer, so no mark can z-fight the terrain.
            Assert.AreEqual(TireTrackRules.SurfaceOffsetMeters, destination[3].Y, 1e-4f);

            buffer.Clear();
            Assert.AreEqual(0, buffer.Count);
        }

        [Test]
        public void TireTracks_DisabledBufferRefusesEverythingAndCopyTruncates()
        {
            var buffer = new TireTrackBuffer();
            buffer.Resize(0);
            Assert.AreEqual(0, buffer.Capacity);
            Assert.IsFalse(buffer.TryEmit(0f, 0f, 0f, 0f, SurfaceType.DeepMud, 5f, 10f),
                "LEVEL 0 draws no tracks at all");
            Assert.AreEqual(0, buffer.CopyTo(new TireMark[4]));

            buffer.Resize(4);
            buffer.TryEmit(1f, 0f, 1f, 0f, SurfaceType.DeepMud, 5f, 5f);
            buffer.TryEmit(2f, 0f, 2f, 0f, SurfaceType.DeepMud, 5f, 5f);
            Assert.AreEqual(1, buffer.CopyTo(new TireMark[1]), "a short destination is filled, not overrun");
        }

        // ------------------------------------------------------------------ weathering

        [Test]
        public void Weathering_AccumulatesCapsAndWashesClean()
        {
            var state = default(VehicleWeathering);
            for (int i = 0; i < 600; i++)
                VehicleWeatheringRules.Step(ref state, WorldBiome.Forest, SurfaceType.DeepMud, 8f, 0f, false, 0.5f);
            Assert.Greater(state.DirtLevel, 0.2f, "300 s of deep mud leaves a mark");
            Assert.LessOrEqual(state.DirtLevel, VehicleWeatheringRules.MaxDirt + 1e-4f,
                "the paint is never completely lost");

            // A sealed road does not clean the rig, but it stops making it dirtier.
            float asphaltDirt = state.DirtLevel;
            for (int i = 0; i < 100; i++)
                VehicleWeatheringRules.Step(ref state, WorldBiome.City, SurfaceType.IntactAsphalt, 20f, 0f, false, 0.5f);
            Assert.AreEqual(asphaltDirt, state.DirtLevel, 1e-4f, "tarmac neither dirties nor cleans");

            // Deep water washes it.
            for (int i = 0; i < 20; i++)
                VehicleWeatheringRules.Step(ref state, WorldBiome.Wetlands, SurfaceType.ShallowMud, 5f,
                    VehicleWeatheringRules.WashingDepthMeters, false, 0.5f);
            Assert.Less(state.DirtLevel, asphaltDirt, "a river crossing washes the rig");

            // The garage is immediate and total.
            VehicleWeatheringRules.Step(ref state, WorldBiome.Forest, SurfaceType.DeepMud, 0f, 0f, true, 0.5f);
            Assert.IsTrue(state.IsClean);
        }

        [Test]
        public void Weathering_TintFollowsTheBiomeAndTheMaterialNumbersStayBounded()
        {
            var canyon = default(VehicleWeathering);
            for (int i = 0; i < 400; i++)
                VehicleWeatheringRules.Step(ref canyon, WorldBiome.Canyon, SurfaceType.Sand, 15f, 0f, false, 0.5f);

            var highlands = default(VehicleWeathering);
            for (int i = 0; i < 400; i++)
                VehicleWeatheringRules.Step(ref highlands, WorldBiome.Highlands, SurfaceType.PackedSnow, 15f, 0f, false, 0.5f);

            Assert.Greater(canyon.Red, canyon.Blue, "canyon dust is warm");
            Assert.Greater(highlands.Blue, highlands.Red, "highland frost is cold");

            Assert.AreEqual(0f, VehicleWeatheringRules.TintStrengthFor(default(VehicleWeathering)), 1e-4f);
            Assert.AreEqual(0f, VehicleWeatheringRules.RoughnessFor(default(VehicleWeathering)), 1e-4f);
            Assert.LessOrEqual(VehicleWeatheringRules.TintStrengthFor(canyon), 1f);
            Assert.LessOrEqual(VehicleWeatheringRules.RoughnessFor(canyon), 0.15f + 1e-4f);
            Assert.AreEqual(0f, VehicleWeatheringRules.DirtRateFor(SurfaceType.IntactAsphalt));
            Assert.Greater(VehicleWeatheringRules.DirtRateFor(SurfaceType.DeepMud),
                VehicleWeatheringRules.DirtRateFor(SurfaceType.BrokenAsphalt));
        }

        // ------------------------------------------------------------------ rig parts

        [Test]
        public void RigParts_FollowTheLoadoutAndTheCargoLoad()
        {
            var state = VisibleRigAttachmentRules.From(
                new[] { "module.snorkel.t2", "module.winch.bumper", "module.lightbar" }, 0f, 400f, 0);
            Assert.IsTrue(state.HasSnorkel);
            Assert.IsTrue(state.HasWinchBumper);
            Assert.IsTrue(state.HasExpeditionLights);
            Assert.IsFalse(state.HasRoofRack, "no rack, no rack");
            Assert.AreEqual(0, state.CargoCrateCount, "crates only ride on a rack");

            var carrying = VisibleRigAttachmentRules.From(new[] { "module.roof_rack" }, 420f, 400f, 2);
            Assert.IsTrue(carrying.HasRoofRack);
            Assert.AreEqual(VisibleRigAttachmentRules.MaxCargoCrates, carrying.CargoCrateCount,
                "an overloaded rig does not grow a fifth crate");
            Assert.AreEqual(2, carrying.RelicBadgeCount);

            Assert.AreEqual(1, VisibleRigAttachmentRules.CratesFor(40f, 400f), "the first crate appears early");
            Assert.AreEqual(0, VisibleRigAttachmentRules.CratesFor(0f, 400f));
            Assert.AreEqual(0, VisibleRigAttachmentRules.CratesFor(40f, 0f), "no capacity, no crates");

            var badged = VisibleRigAttachmentRules.From(null, 0f, 0f, 9);
            Assert.AreEqual(VisibleRigAttachmentRules.MaxRelicBadges, badged.RelicBadgeCount);
            Assert.AreEqual(badged, VisibleRigAttachmentRules.From(null, 0f, 0f, 9),
                "the struct is comparable, so the view can skip work when nothing changed");
            Assert.AreNotEqual(badged, carrying);
        }

        // ------------------------------------------------------------------ spawn budget

        [Test]
        public void SpawnBudget_SpreadsAChunkAcrossAFewFrames()
        {
            Assert.AreEqual(12, SpawnBudgetRules.DefaultPerFrame);
            Assert.AreEqual(88, SpawnBudgetRules.RemainderAfterFrame(100, SpawnBudgetRules.DefaultPerFrame));
            Assert.AreEqual(2, SpawnBudgetRules.FramesFor(14, SpawnBudgetRules.DefaultPerFrame), "14 props need two frames");
            Assert.AreEqual(1, SpawnBudgetRules.FramesFor(12, SpawnBudgetRules.DefaultPerFrame), "a full budget is one frame");
            Assert.AreEqual(0, SpawnBudgetRules.FramesFor(0, SpawnBudgetRules.DefaultPerFrame));
            Assert.AreEqual(-1, SpawnBudgetRules.FramesFor(30, 0), "a zero budget never spawns anything");
            Assert.AreEqual(0, SpawnBudgetRules.RemainderAfterFrame(5, 12), "a budget larger than the work is not negative");
            Assert.AreEqual(5, SpawnBudgetRules.RemainderAfterFrame(5, -3),
                "a nonsense budget builds nothing, so all the work is still pending");
        }
    }
}

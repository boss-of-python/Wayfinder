using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Real-device hotfix: releasing Gas used to leave the truck gliding forever. These tests pin the four
    /// opposing forces, the coasting calibration, the downhill pitch sign, the 2H/4H torque split and the tilt
    /// maths — all engine-free, so they hold on every build.
    /// </summary>
    public class VehicleCoastingAndDragTests
    {
        const float Mass = 1702.5f;      // Scout S1: dry mass + a full tank
        const float WheelRadius = 0.36f;
        const float Dt = 0.02f;
        const float FortyKph = 40f / 3.6f;

        static float StopTime(float crr, float startSpeed = FortyKph, bool lowGear = false, float downhill = 0f,
            float sink = 0f, float water = 0f)
        {
            float speed = startSpeed;
            float t = 0f;
            while (speed > 0.001f && t < 60f)
            {
                float perWheel = VehicleDragMath.CoastEngineBrakeNmPerWheel(speed, 0f, 0f, lowGear, downhill);
                float total = perWheel * 4f;
                speed = VehicleDragMath.CoastSpeedAfterStep(speed, Mass, crr, sink, water, total, WheelRadius, Dt);
                t += Dt;
            }
            return t;
        }

        // ------------------------------------------------------------------ Bug 1: drag

        [Test]
        public void AeroDrag_ScalesWithSpeedSquared()
        {
            float at10 = VehicleDragMath.AerodynamicDragNewtons(10f);
            float at20 = VehicleDragMath.AerodynamicDragNewtons(20f);
            Assert.Greater(at10, 0f);
            Assert.AreEqual(4f, at20 / at10, 0.01f, "drag is quadratic in speed");
            Assert.AreEqual(at10, VehicleDragMath.AerodynamicDragNewtons(-10f), 1e-3f, "direction-agnostic");
            Assert.AreEqual(0f, VehicleDragMath.AerodynamicDragNewtons(0f), 1e-4f);
        }

        [Test]
        public void RollingResistance_ReadsTheSurfaceTableAndNeverReversesAtStandstill()
        {
            Assert.AreEqual(0f, VehicleDragMath.RollingResistanceNewtons(0.2f, Mass, 0f), 1e-4f,
                "a parked rig feels no rolling resistance");

            float asphalt = VehicleDragMath.RollingResistanceNewtons(
                SurfaceTable.Get(SurfaceType.IntactAsphalt).RollingResistance, Mass, 5f);
            float dirt = VehicleDragMath.RollingResistanceNewtons(
                SurfaceTable.Get(SurfaceType.PackedDirt).RollingResistance, Mass, 5f);
            float deepMud = VehicleDragMath.RollingResistanceNewtons(
                SurfaceTable.Get(SurfaceType.DeepMud).RollingResistance, Mass, 5f);

            Assert.Greater(dirt, asphalt, "packed dirt rolls harder than asphalt");
            Assert.Greater(deepMud, dirt * 3f, "deep mud rolls much harder than dirt");
            Assert.AreEqual(0.2f * Mass * VehicleDragMath.GravityMs2, deepMud, 1f, "F = Crr · m · g");

            // The average over grounded wheels is what the controller applies.
            var surfaces = new[] { SurfaceType.DeepMud, SurfaceType.IntactAsphalt, SurfaceType.PackedDirt, SurfaceType.PackedDirt };
            var grounded = new[] { true, true, false, false };
            float average = VehicleDragMath.AverageRollingResistance(surfaces, grounded);
            Assert.AreEqual((0.2f + 0.015f) / 2f, average, 1e-4f, "only grounded wheels count");

            var noneGrounded = new[] { false, false, false, false };
            Assert.AreEqual(SurfaceTable.Get(SurfaceType.PackedDirt).RollingResistance,
                VehicleDragMath.AverageRollingResistance(surfaces, noneGrounded), 1e-4f,
                "airborne, the fallback keeps the arithmetic sane");
        }

        [Test]
        public void Coasting_StopsAFortyKphRigInTheCalibratedWindowWithoutReversing()
        {
            float onDirt = StopTime(SurfaceTable.Get(SurfaceType.PackedDirt).RollingResistance);
            Assert.GreaterOrEqual(onDirt, 6f, "it must not stop like it hit a wall");
            Assert.LessOrEqual(onDirt, 9f, "and it must not glide like the bug did");

            float onAsphalt = StopTime(SurfaceTable.Get(SurfaceType.IntactAsphalt).RollingResistance);
            float inDeepMud = StopTime(SurfaceTable.Get(SurfaceType.DeepMud).RollingResistance);
            float onGravel = StopTime(SurfaceTable.Get(SurfaceType.Gravel).RollingResistance);
            Assert.Greater(onAsphalt, onDirt, "sealed road glides a little longer");
            Assert.Less(inDeepMud, onDirt, "mud stops it sooner");
            Assert.Less(onGravel, onDirt, "gravel bites harder than packed dirt");

            // Never negative, whatever the rubbish input.
            Assert.AreEqual(0f, VehicleDragMath.CoastSpeedAfterStep(0.1f, Mass, 0.2f, 1f, 1f, 10000f, WheelRadius, 1f), 1e-4f);
            Assert.AreEqual(0f, VehicleDragMath.CoastSpeedAfterStep(5f, 0f, 0.1f, 0f, 0f, 0f, WheelRadius, Dt), 1e-4f);
        }

        [Test]
        public void CoastEngineBrake_IsOffUnderThrottleBrakeAndStandstill_AndHarderInLowRange()
        {
            Assert.AreEqual(0f, VehicleDragMath.CoastEngineBrakeNmPerWheel(10f, 0.5f, 0f, true, 0f), 1e-4f,
                "throttle means drive, not drag");
            Assert.AreEqual(0f, VehicleDragMath.CoastEngineBrakeNmPerWheel(10f, 0f, 0.4f, true, 0f), 1e-4f,
                "the driver's own brake needs no help");
            Assert.AreEqual(0f, VehicleDragMath.CoastEngineBrakeNmPerWheel(0.1f, 0f, 0f, false, 0f), 1e-4f,
                "nothing to brake at a standstill");

            float high = VehicleDragMath.CoastEngineBrakeNmPerWheel(11f, 0f, 0f, false, 0f);
            float low = VehicleDragMath.CoastEngineBrakeNmPerWheel(11f, 0f, 0f, true, 0f);
            float descent = VehicleDragMath.CoastEngineBrakeNmPerWheel(11f, 0f, 0f, true, 20f);
            Assert.Greater(high, 0f);
            Assert.Greater(low, high, "low range bites");
            Assert.Greater(descent, low, "a descent bites harder still");

            float crawl = VehicleDragMath.CoastEngineBrakeNmPerWheel(0.5f, 0f, 0f, false, 0f);
            Assert.Greater(crawl, 0f, "still some drag at a crawl");
            Assert.Less(crawl, high, "but tapered, so the stop is not a lurch");
        }

        [Test]
        public void CreepStop_FinishesTheStopOnlyWhenNobodyIsAskingForDrive()
        {
            Assert.Greater(VehicleDragMath.CreepStopBrakeNmPerWheel(0.1f, 0f, 0f), 0f);
            Assert.AreEqual(0f, VehicleDragMath.CreepStopBrakeNmPerWheel(0.1f, 0.5f, 0f), 1e-4f);
            Assert.AreEqual(0f, VehicleDragMath.CreepStopBrakeNmPerWheel(0.1f, 0f, 0.5f), 1e-4f);
            Assert.AreEqual(0f, VehicleDragMath.CreepStopBrakeNmPerWheel(5f, 0f, 0f), 1e-4f,
                "engine braking handles real speeds");
        }

        // ------------------------------------------------------------------ Bug 3: mud and water

        [Test]
        public void MudAndWaterDrag_GrowWithSinkFractionAndDepth()
        {
            Assert.AreEqual(0f, VehicleDragMath.MudDragNewtons(8f, 0f), 1e-4f, "no sink, no drag");
            Assert.Greater(VehicleDragMath.MudDragNewtons(8f, 0.8f), VehicleDragMath.MudDragNewtons(8f, 0.3f));
            Assert.Greater(VehicleDragMath.MudDragNewtons(8f, 0.5f), VehicleDragMath.MudDragNewtons(3f, 0.5f));

            Assert.AreEqual(0f, VehicleDragMath.WaterDragNewtons(8f, 0.04f), 1e-4f, "a puddle is not a river");
            Assert.Greater(VehicleDragMath.WaterDragNewtons(8f, 0.6f), VehicleDragMath.WaterDragNewtons(8f, 0.3f));
            Assert.Greater(VehicleDragMath.WaterDragNewtons(16f, 0.6f),
                3f * VehicleDragMath.WaterDragNewtons(8f, 0.6f), "water drag is quadratic in speed");

            float dry = VehicleDragMath.TotalDragNewtons(8f, Mass, 0.035f, 0f, 0f);
            float wet = VehicleDragMath.TotalDragNewtons(8f, Mass, 0.035f, 0.5f, 0.5f);
            Assert.Greater(wet, dry + 100f, "both terms land on the same force");
        }

        // ------------------------------------------------------------------ Bug 2: pitch, not side-roll

        [Test]
        public void ForwardPitch_IsSignedAndIgnoresSideRoll()
        {
            float downhill = VehicleDragMath.ForwardDownhillDegrees(-0.342f);   // 20° nose-down
            float uphill = VehicleDragMath.ForwardDownhillDegrees(0.342f);      // 20° nose-up
            Assert.AreEqual(20f, downhill, 0.5f, "nose-down is positive");
            Assert.AreEqual(-20f, uphill, 0.5f, "climbing is negative");
            Assert.AreEqual(0f, VehicleDragMath.ForwardDownhillDegrees(0f), 1e-3f,
                "a pure side-slope and flat ground both read zero — that was the bug");

            var low = new Wayfinder.Simulation.DrivetrainState { Awd = true, LowGear = true };
            Assert.AreEqual(DrivetrainModeRules.LowGearDescentBrakeScale,
                DrivetrainModeRules.DescentBrakeScale(low, System.Math.Max(0f, downhill)), 1e-4f,
                "4L engine braking fires on a real descent");
            Assert.AreEqual(1f, DrivetrainModeRules.DescentBrakeScale(low, System.Math.Max(0f, uphill)), 1e-4f,
                "and never on a climb");
            Assert.AreEqual(1f, DrivetrainModeRules.DescentBrakeScale(low, 0f), 1e-4f,
                "nor on a side-tilt");
        }

        // ------------------------------------------------------------------ Bug 4: 2H means two wheels

        [Test]
        public void SplitDriveTorque_DrivesOnlyTheRearAxleInTwoWheelDrive()
        {
            var grounded = new[] { true, true, true, true };
            var slip = new float[4];
            var torque = new float[4];

            Powertrain.SplitDriveTorque(400f, grounded, slip, torque, awdEngaged: false, diffLockEngaged: false);
            Assert.AreEqual(0f, torque[0], 1e-3f, "front-left is disengaged in 2H");
            Assert.AreEqual(0f, torque[1], 1e-3f, "front-right is disengaged in 2H");
            Assert.AreEqual(200f, torque[2], 0.5f, "the rear axle takes the whole demand");
            Assert.AreEqual(200f, torque[3], 0.5f);

            var awdTorque = new float[4];
            Powertrain.SplitDriveTorque(400f, grounded, slip, awdTorque, awdEngaged: true, diffLockEngaged: false);
            Assert.AreEqual(100f, awdTorque[0], 0.5f, "4H drives all four wheels");
            Assert.AreEqual(100f, awdTorque[3], 0.5f);
            Assert.AreEqual(400f, awdTorque[0] + awdTorque[1] + awdTorque[2] + awdTorque[3], 1f,
                "no torque is created or lost");

            // A grounded-only rear axle still gets everything; a front-only contact gets nothing in 2H.
            var frontOnly = new[] { true, true, false, false };
            var stuck = new float[4];
            Powertrain.SplitDriveTorque(300f, frontOnly, slip, stuck, awdEngaged: false, diffLockEngaged: false);
            Assert.AreEqual(0f, stuck[0] + stuck[1] + stuck[2] + stuck[3], 1e-3f,
                "in 2H, front wheels in the air are front wheels spinning free");
        }

        // ------------------------------------------------------------------ Bug 6: gravity, not gyro

        [Test]
        public void TiltSteer_ReadsAGravityVectorWithADeadZoneAndFullLock()
        {
            Assert.AreEqual(0f, TiltSteerMath.AngleDegrees(0f, -9.81f), 1e-3f, "flat is straight ahead");
            // 22° of roll on a device held upright: x = g·tan(22°) ≈ 3.96 m/s².
            Assert.AreEqual(1f, TiltSteerMath.SteerFromGravity(3.96f, -9.81f), 0.02f, "22° is full lock");
            Assert.AreEqual(-1f, TiltSteerMath.SteerFromGravity(-3.96f, -9.81f), 0.02f);
            Assert.AreEqual(0f, TiltSteerMath.SteerFromGravity(0.3f, -9.81f), 1e-4f, "inside the 2° dead zone");

            // A gyroscope's rad/s is nowhere near 9.81 m/s²; the angle it would produce is nonsense, which is
            // exactly why the router no longer reads it.
            float nonsense = TiltSteerMath.AngleDegrees(0.3f, -0.3f);
            Assert.Greater(System.Math.Abs(nonsense), 30f);
        }

        // ------------------------------------------------------------------ Bug 5: researched tyres

        [Test]
        public void Resolver_KeepsResearchedTireUnlocks()
        {
            var resolver = new VehicleStatsResolver();
            var spec = VehicleSpec.ScoutS1();
            var plain = resolver.Resolve(spec, 40f, 0f, TireSet.AllTerrain, SurfaceType.PackedDirt, false,
                100, 100, 100, false, false, false);
            Assert.IsFalse(plain.MudTiresUnlocked, "nothing researched, nothing unlocked");

            var mud = resolver.Resolve(spec, 40f, 0f, TireSet.AllTerrain, SurfaceType.PackedDirt, false,
                100, 100, 100, true, false, false);
            Assert.IsTrue(mud.MudTiresUnlocked, "a researched mud set must survive the physics tick");

            var all = resolver.Resolve(spec, 40f, 0f, TireSet.AllTerrain, SurfaceType.PackedDirt, false,
                100, 100, 100, true, true, true);
            Assert.IsTrue(all.RockTiresUnlocked);
            Assert.IsTrue(all.SnowTiresUnlocked);
        }
    }
}

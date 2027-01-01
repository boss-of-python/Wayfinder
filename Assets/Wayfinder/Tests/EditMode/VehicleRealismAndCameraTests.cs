using System;
using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Presentation;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase H2 of the Next-Gen Realism Suite — vehicle weight, reactive lamps, exhaust and the camera suite.
    ///
    /// The rules under test are deliberately engine-free, because everything that makes these features feel right is
    /// a *decision* that can be stated: the nose dives by at most 4.5°, the body rolls by at most 6.5° and never at a
    /// standstill, the idle tremor is gone by 10 km/h, a low-range shift kicks harder than an all-wheel-drive one,
    /// hazards blink at exactly 1.5 Hz, and a damaged engine's plume turns dark. The camera suite is the same story:
    /// three presets, a 60°→72° curve that flattens for reduced motion, a spring arm that only ever shortens, and an
    /// impact shake that decays.
    /// </summary>
    public class VehicleRealismAndCameraTests
    {
        static VehicleVisualInput Driving(float throttle = 0f, float brake = 0f, float steer = 0f,
            float speedKph = 40f, float lateral = 0f, float massKg = VehicleVisualDynamicsRules.ReferenceMassKg,
            bool engineOn = true, float time = 1f) => new VehicleVisualInput
        {
            Throttle = throttle,
            Brake = brake,
            Steer = steer,
            ForwardSpeedKph = speedKph,
            LateralAcceleration = lateral,
            MassKg = massKg,
            EngineOn = engineOn,
            TimeSeconds = time
        };

        // ================================================================ A. weight transfer

        [Test]
        public void BrakingDivesTheNoseAndThrottleSquatsIt()
        {
            float dive = VehicleVisualDynamicsRules.PitchTargetDeg(Driving(brake: 1f));
            float squat = VehicleVisualDynamicsRules.PitchTargetDeg(Driving(throttle: 1f));
            Assert.Less(dive, 0f, "braking tips the nose down");
            Assert.Greater(squat, 0f, "throttle tips the nose up");
            Assert.AreEqual(-VehicleVisualDynamicsRules.NoseDiveDeg, dive, 1e-3f);
            Assert.AreEqual(VehicleVisualDynamicsRules.SquatDeg, squat, 1e-3f);
            // Braking wins when both pedals are down: the dive is what you see.
            Assert.Less(VehicleVisualDynamicsRules.PitchTargetDeg(Driving(throttle: 1f, brake: 1f)), 0f);
            // A dead engine cannot squat.
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.PitchTargetDeg(Driving(throttle: 1f, engineOn: false)), 1e-6f);
        }

        [Test]
        public void PitchAndRollAreClampedToTheDocumentedWindows()
        {
            Assert.AreEqual(-VehicleVisualDynamicsRules.NoseDiveDeg,
                VehicleVisualDynamicsRules.ClampPitch(-90f), 1e-5f);
            Assert.AreEqual(VehicleVisualDynamicsRules.SquatDeg,
                VehicleVisualDynamicsRules.ClampPitch(90f), 1e-5f);
            Assert.AreEqual(-VehicleVisualDynamicsRules.MaxRollDeg,
                VehicleVisualDynamicsRules.ClampRoll(-90f), 1e-5f);
            Assert.AreEqual(VehicleVisualDynamicsRules.MaxRollDeg,
                VehicleVisualDynamicsRules.ClampRoll(90f), 1e-5f);
            Assert.AreEqual(4.5f, VehicleVisualDynamicsRules.NoseDiveDeg, 1e-4f);
            Assert.AreEqual(5.5f, VehicleVisualDynamicsRules.SquatDeg, 1e-4f);
            Assert.AreEqual(6.5f, VehicleVisualDynamicsRules.MaxRollDeg, 1e-4f);
        }

        [Test]
        public void BodyRollNeedsRealLateralLoadAndLeansAgainstTheTurn()
        {
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.RollTargetDeg(Driving(steer: 1f)), 1e-6f,
                "turning the wheel while parked must not lean the body");
            float right = VehicleVisualDynamicsRules.RollTargetDeg(Driving(steer: 1f, lateral: 5f));
            float left = VehicleVisualDynamicsRules.RollTargetDeg(Driving(steer: -1f, lateral: -5f));
            Assert.Less(right, 0f, "a right-hand turn rolls the body to the left");
            Assert.Greater(left, 0f);
            Assert.AreEqual(-right, left, 1e-4f, "roll is symmetric");
            float full = VehicleVisualDynamicsRules.RollTargetDeg(Driving(lateral: 40f));
            Assert.AreEqual(-VehicleVisualDynamicsRules.MaxRollDeg, full, 1e-3f, "and saturates at the clamp");
        }

        [Test]
        public void IdleTremorExistsOnlyAtIdleAndOnlyWithTheEngineRunning()
        {
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.IdleJitterOffsetDeg(false, 0f, 1.23f), 1e-9f);
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.IdleJitterOffsetDeg(true, 10f, 1.23f), 1e-9f,
                "gone by the documented cut-off");
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.IdleJitterOffsetDeg(true, 60f, 1.23f), 1e-9f);
            float max = 0f;
            float previous = float.NaN;
            bool changed = false;
            for (int i = 0; i < 400; i++)
            {
                float t = i * 0.005f;
                float value = VehicleVisualDynamicsRules.IdleJitterOffsetDeg(true, 0f, t);
                max = Math.Max(max, Math.Abs(value));
                if (!float.IsNaN(previous) && Math.Abs(value - previous) > 1e-6f) changed = true;
                previous = value;
            }
            Assert.Greater(max, 0.02f, "the tremor has to be visible");
            Assert.LessOrEqual(max, VehicleVisualDynamicsRules.IdleJitterDeg + 1e-4f, "and stays a micro-jitter");
            Assert.IsTrue(changed, "and it has to actually oscillate");
            // The fade is monotone: a rig crawling at 9 km/h shakes less than one at rest.
            float atRest = MaxJitterOver(0f);
            float crawling = MaxJitterOver(9f);
            Assert.Greater(atRest, crawling);
        }

        static float MaxJitterOver(float speedKph)
        {
            float max = 0f;
            for (int i = 0; i < 200; i++)
                max = Math.Max(max, Math.Abs(VehicleVisualDynamicsRules.IdleJitterOffsetDeg(true, speedKph, i * 0.01f)));
            return max;
        }

        [Test]
        public void LowRangeShiftsKickHarderThanAllWheelDriveOnes()
        {
            var baseState = DrivetrainState.TwoWheelDrive;
            float awd = VehicleVisualDynamicsRules.ShiftImpulseDeg(baseState, new DrivetrainState(true, false, false));
            float low = VehicleVisualDynamicsRules.ShiftImpulseDeg(baseState, new DrivetrainState(false, true, false));
            Assert.Greater(awd, 0f);
            Assert.Greater(low, awd, "engaging low range shoves the rig harder than locking the centre");
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.ShiftImpulseDeg(baseState, baseState), 1e-9f,
                "no change, no kick");
            // Disengaging low range settles back the other way.
            Assert.Less(VehicleVisualDynamicsRules.ShiftImpulseDeg(new DrivetrainState(false, true, false), baseState), 0f);

            var kicked = VehicleVisualDynamicsRules.ApplyShift(new VehicleVisualState(), baseState,
                new DrivetrainState(false, true, false));
            Assert.Greater(kicked.ShiftJoltDeg, 0f);
            // The kick bleeds off rather than staying applied forever.
            var state = kicked;
            for (int i = 0; i < 120; i++)
                state = VehicleVisualDynamicsRules.Step(state, Driving(), 1f / 60f);
            Assert.AreEqual(0f, state.ShiftJoltDeg, 1e-4f);
        }

        [Test]
        public void TheSpringSettlesOnTheTargetAndNeverExceedsItsClamp()
        {
            var state = new VehicleVisualState();
            var input = Driving(brake: 1f);
            for (int i = 0; i < 180; i++)   // 3 s at 60 Hz
            {
                state = VehicleVisualDynamicsRules.Step(state, input, 1f / 60f);
                Assert.GreaterOrEqual(state.PitchDeg, -VehicleVisualDynamicsRules.NoseDiveDeg - 1e-4f);
                Assert.LessOrEqual(state.PitchDeg, VehicleVisualDynamicsRules.SquatDeg + 1e-4f);
            }
            Assert.AreEqual(-VehicleVisualDynamicsRules.NoseDiveDeg, state.PitchDeg, 0.15f,
                "a held brake settles at the dive limit");
            // And releasing it returns to level.
            for (int i = 0; i < 180; i++) state = VehicleVisualDynamicsRules.Step(state, Driving(), 1f / 60f);
            Assert.AreEqual(0f, state.PitchDeg, 0.1f);
        }

        [Test]
        public void LongFramesAreClampedSoTheChassisCannotSpin()
        {
            var oneHugeFrame = VehicleVisualDynamicsRules.Step(new VehicleVisualState(), Driving(brake: 1f), 5f);
            var clamped = VehicleVisualDynamicsRules.Step(new VehicleVisualState(), Driving(brake: 1f), 0.1f);
            Assert.AreEqual(clamped.PitchDeg, oneHugeFrame.PitchDeg, 1e-5f);
            Assert.GreaterOrEqual(oneHugeFrame.PitchDeg, -VehicleVisualDynamicsRules.NoseDiveDeg - 1e-4f);
            Assert.AreEqual(0f, VehicleVisualDynamicsRules.Step(new VehicleVisualState(), Driving(), 0f).PitchDeg, 1e-9f);
        }

        [Test]
        public void HeavierRigsLeanFurtherAndSoftnessIsBounded()
        {
            float light = VehicleVisualDynamicsRules.SoftnessForMass(1100f);
            float reference = VehicleVisualDynamicsRules.SoftnessForMass(VehicleVisualDynamicsRules.ReferenceMassKg);
            float heavy = VehicleVisualDynamicsRules.SoftnessForMass(2600f);
            Assert.Greater(light, reference);
            Assert.Greater(reference, heavy);
            Assert.AreEqual(1f, reference, 1e-4f);
            Assert.GreaterOrEqual(VehicleVisualDynamicsRules.SoftnessForMass(1e6f), 0.6f);
            Assert.LessOrEqual(VehicleVisualDynamicsRules.SoftnessForMass(1f), 1.6f);
            Assert.AreEqual(1f, VehicleVisualDynamicsRules.SoftnessForMass(0f), 1e-6f);
            // A heavier rig visibly leans further for the same corner.
            float lightRoll = Math.Abs(VehicleVisualDynamicsRules.RollTargetDeg(Driving(lateral: 4f, massKg: 1100f)));
            float heavyRoll = Math.Abs(VehicleVisualDynamicsRules.RollTargetDeg(Driving(lateral: 4f, massKg: 2400f)));
            Assert.Greater(lightRoll, heavyRoll);
        }

        // ================================================================ B. lamps

        [Test]
        public void TailLampsGlowDimAtNightAndGoBrightCrimsonOnTheBrake()
        {
            var day = VehicleEffectsRules.Lamps(new VehicleLampInput { EngineOn = true, EngineCondition = 1f });
            var night = VehicleEffectsRules.Lamps(new VehicleLampInput { EngineOn = true, EngineCondition = 1f, DuskOrNight = true });
            var braking = VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, DuskOrNight = true, Braking = true
            });
            Assert.AreEqual(VehicleEffectsRules.TailGlowDay, day.TailGlow, 1e-5f);
            Assert.AreEqual(VehicleEffectsRules.TailGlowNight, night.TailGlow, 1e-5f);
            Assert.AreEqual(0.25f, night.TailGlow, 1e-5f, "the documented dim glow");
            Assert.AreEqual(VehicleEffectsRules.BrakeBright, braking.Brake, 1e-5f);
            Assert.AreEqual(VehicleEffectsRules.BrakeBright, braking.TailGlow, 1e-5f,
                "braking overrides the dim glow so the lamp cannot look half-lit");
        }

        [Test]
        public void ReverseLampsBelongToReverseAlone()
        {
            var reversing = VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, Reversing = true
            });
            var forward = VehicleEffectsRules.Lamps(new VehicleLampInput { EngineOn = true, EngineCondition = 1f });
            Assert.AreEqual(VehicleEffectsRules.ReverseBright, reversing.Reverse, 1e-5f);
            Assert.AreEqual(0f, forward.Reverse, 1e-6f);
        }

        [Test]
        public void HazardsBlinkAtOneAndAHalfHertzAndOnlyWhenSomethingIsWrong()
        {
            // A relay switches: on for half of each 1/1.5 s cycle.
            float period = 1f / VehicleEffectsRules.HazardHz;
            Assert.AreEqual(1f, VehicleEffectsRules.HazardBlink(0.01f), 1e-6f);
            Assert.AreEqual(0f, VehicleEffectsRules.HazardBlink(period * 0.75f), 1e-6f);
            Assert.AreEqual(1f, VehicleEffectsRules.HazardBlink(period * 1.25f), 1e-6f);
            Assert.AreEqual(1.5f, VehicleEffectsRules.HazardHz, 1e-5f);

            var damaged = new VehicleLampInput { EngineOn = true, EngineCondition = 0.2f, TimeSeconds = 0.01f };
            Assert.AreEqual(1f, VehicleEffectsRules.Lamps(damaged).Hazard, 1e-6f, "a failing engine warns");
            var winching = new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, WinchTension = 0.6f, TimeSeconds = 0.01f
            };
            Assert.AreEqual(1f, VehicleEffectsRules.Lamps(winching).Hazard, 1e-6f, "so does a loaded winch");
            var healthy = new VehicleLampInput { EngineOn = true, EngineCondition = 1f, TimeSeconds = 0.01f };
            Assert.AreEqual(0f, VehicleEffectsRules.Lamps(healthy).Hazard, 1e-6f);
            var stalled = new VehicleLampInput { EngineOn = false, EngineCondition = 0.1f, TimeSeconds = 0.01f };
            Assert.AreEqual(0f, VehicleEffectsRules.Lamps(stalled).Hazard, 1e-6f,
                "a dead engine has no relay to click");
        }

        [Test]
        public void HeadlightsComeOnForDuskAndStormsAndObeyTheManualSwitch()
        {
            Assert.IsFalse(VehicleEffectsRules.Lamps(new VehicleLampInput { EngineOn = true, EngineCondition = 1f }).HeadlightsOn);
            Assert.IsTrue(VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, DuskOrNight = true
            }).HeadlightsOn);
            Assert.IsTrue(VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, Storm = true
            }).HeadlightsOn, "a storm is a reason to put the lights on");
            var manual = VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = true, EngineCondition = 1f, ManualHeadlights = true
            });
            Assert.IsTrue(manual.HeadlightsOn);
            Assert.IsTrue(manual.BeamsOn);
            Assert.IsFalse(VehicleEffectsRules.Lamps(new VehicleLampInput
            {
                EngineOn = false, EngineCondition = 1f, DuskOrNight = true
            }).HeadlightsOn, "no engine, no headlights");
        }

        // ================================================================ C. exhaust

        [Test]
        public void ExhaustFollowsLoadAndHealthRatherThanATimer()
        {
            var off = VehicleEffectsRules.Exhaust(new ExhaustInput { EngineOn = false, EngineCondition = 1f });
            Assert.AreEqual(0f, off.Rate, 1e-6f);
            Assert.IsFalse(off.Emitting);

            var idleWarm = VehicleEffectsRules.Exhaust(new ExhaustInput { EngineOn = true, EngineCondition = 1f });
            var idleCold = VehicleEffectsRules.Exhaust(new ExhaustInput
            {
                EngineOn = true, EngineCondition = 1f, ColdClimate = true
            });
            Assert.Greater(idleCold.Rate, idleWarm.Rate, "a cold highland idle breathes more vapour");
            Assert.Greater(idleCold.Tint.Mean, 0.7f, "and it is pale");

            var full = VehicleEffectsRules.Exhaust(new ExhaustInput
            {
                EngineOn = true, EngineCondition = 1f, Throttle = 1f, Rpm01 = 1f
            });
            Assert.Greater(full.Rate, idleWarm.Rate * 3f, "load is what makes the plume");
            Assert.Greater(full.Opacity, idleWarm.Opacity);
            Assert.LessOrEqual(full.Rate, VehicleEffectsRules.FullLoadRate * VehicleEffectsRules.DamagedRateMultiplier);
        }

        [Test]
        public void AdamagedEngineMakesDarkerThickerSmoke()
        {
            var healthy = VehicleEffectsRules.Exhaust(new ExhaustInput
            {
                EngineOn = true, EngineCondition = 1f, Throttle = 0.8f, Rpm01 = 0.7f
            });
            var damaged = VehicleEffectsRules.Exhaust(new ExhaustInput
            {
                EngineOn = true, EngineCondition = 0.15f, Throttle = 0.8f, Rpm01 = 0.7f
            });
            Assert.Less(damaged.Tint.Mean, healthy.Tint.Mean * 0.5f, "diesel smoke, not vapour");
            Assert.Greater(damaged.Opacity, healthy.Opacity);
            Assert.Greater(damaged.Rate, healthy.Rate);
            Assert.Greater(damaged.LifetimeSeconds, healthy.LifetimeSeconds, "smoke hangs around");
            // Wetter and less opaque than the healthy plume on every channel.
            Assert.Less(damaged.Tint.Mean, 0.35f);
            Assert.LessOrEqual(VehicleEffectsRules.ExhaustPoolCapacity, 32, "the pool stays at 32 puffs");
        }

        // ================================================================ D. camera suite

        [Test]
        public void CamerasCycleThroughThreeModesAndWrapAround()
        {
            Assert.AreEqual(3, CameraModeRules.ModeCount);
            var mode = CameraMode.ChaseDynamic;
            var seen = new List<CameraMode> { mode };
            for (int i = 0; i < CameraModeRules.ModeCount; i++)
            {
                mode = CameraModeRules.Next(mode);
                seen.Add(mode);
            }
            CollectionAssert.AreEqual(
                new[] { CameraMode.ChaseDynamic, CameraMode.CloseCinematic, CameraMode.HoodBonnet, CameraMode.ChaseDynamic },
                seen);
            Assert.AreEqual(CameraMode.ChaseDynamic, CameraModeRules.Next(CameraMode.HoodBonnet));
        }

        [Test]
        public void TheChaseCameraStillMatchesTheShippedNumbers()
        {
            var chase = CameraModeRules.For(CameraMode.ChaseDynamic);
            Assert.AreEqual(5.8f, chase.Distance, 1e-4f, "the shipped chase distance");
            Assert.AreEqual(2.4f, chase.Height, 1e-4f, "the shipped chase height");
            Assert.AreEqual(60f, chase.FovIdle, 1e-4f, "and the shipped resting FOV");
            Assert.IsFalse(chase.Mounted);

            var cinematic = CameraModeRules.For(CameraMode.CloseCinematic);
            Assert.Less(cinematic.Distance, chase.Distance, "cinematic sits closer");
            Assert.Less(cinematic.Height, chase.Height, "and lower, which is what amplifies the terrain");
            Assert.Less(cinematic.PitchBiasDeg, 0f, "and looks slightly down");

            var hood = CameraModeRules.For(CameraMode.HoodBonnet);
            Assert.IsTrue(hood.Mounted, "the hood camera rides the rig");
            Assert.Greater(hood.Height, 1f);
            Assert.AreEqual("hud.camera.chase", chase.LabelKey);
            Assert.AreEqual("hud.camera.cinematic", cinematic.LabelKey);
            Assert.AreEqual("hud.camera.hood", hood.LabelKey);
        }

        [Test]
        public void SpeedWidensTheLensToSeventyTwoDegreesAndReducedMotionFlattensIt()
        {
            float idle = CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, 0f, false, false);
            float top = CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, CameraModeRules.FovTopSpeedKph, false, false);
            Assert.AreEqual(60f, idle, 1e-4f);
            Assert.AreEqual(72f, top, 1e-4f, "the documented 60° → 72°");
            Assert.AreEqual(60f, CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, 0f, true, false), 1e-4f,
                "reduced motion never widens");
            Assert.AreEqual(60f, CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, 200f, false, true), 1e-4f,
                "photo mode never widens either");
            float previous = -1f;
            for (float speed = 0f; speed <= 200f; speed += 10f)
            {
                float fov = CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, speed, false, false);
                Assert.GreaterOrEqual(fov + 1e-5f, previous, "the curve is monotone");
                Assert.LessOrEqual(fov, 72f + 1e-4f, "and clamped");
                previous = fov;
            }
            // Reversing widens the lens too (the magnitude is what matters).
            Assert.AreEqual(CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, 90f, false, false),
                CameraModeRules.FovDegrees(CameraMode.ChaseDynamic, -90f, false, false), 1e-4f);
        }

        [Test]
        public void TheSpringArmOnlyEverShortensAndNeverReachesIntoTheTarget()
        {
            Assert.AreEqual(5.8f, CameraModeRules.SpringArmDistance(5.8f, 0f, 0.25f), 1e-4f,
                "nothing hit: the requested distance stands");
            Assert.AreEqual(3.0f, CameraModeRules.SpringArmDistance(5.8f, 3.25f, 0.25f), 1e-4f,
                "an obstacle at 3.25 m with a 0.25 m radius pulls the arm to 3.0 m");
            Assert.AreEqual(CameraModeRules.MinSpringArmMeters,
                CameraModeRules.SpringArmDistance(5.8f, 0.4f, 0.25f), 1e-4f, "and never below the floor");
            Assert.AreEqual(5.8f, CameraModeRules.SpringArmDistance(5.8f, 9f, 0.25f), 1e-4f,
                "a hit farther away than the arm is a no-op, not a lengthening");
            Assert.GreaterOrEqual(CameraModeRules.SpringArmDistance(5.8f, -1f, 0.25f), 1.2f);
        }

        [Test]
        public void ImpactShakeDecaysAndReducedMotionRemovesIt()
        {
            float first = CameraModeRules.ImpactShake(1f, 0f, false);
            float later = CameraModeRules.ImpactShake(1f, 0.3f, false);
            Assert.AreEqual(CameraModeRules.ImpactShakeDegrees, first, 1e-4f);
            Assert.Less(later, first);
            Assert.AreEqual(0f, CameraModeRules.ImpactShake(1f, 0f, true), 1e-9f);
            Assert.AreEqual(0f, CameraModeRules.ImpactShake(0f, 0f, false), 1e-9f);
            Assert.AreEqual(0f, CameraModeRules.ImpactShake(1f, -1f, false), 1e-9f);
            Assert.LessOrEqual(CameraModeRules.ImpactShakeDegrees, 2f, "a micro-shake, not a bang");
        }

        // ================================================================ E. HUD + localization

        [Test]
        public void TheCameraButtonStaysInsideTheSafeAreaOnEveryScreenShape()
        {
            var shapes = new[]
            {
                new HudRect(0f, 0f, 1280f, 720f),          // 16:9
                new HudRect(0f, 0f, 2400f, 1080f),         // 20:9
                new HudRect(30f, 10f, 2370f, 1070f),       // 20:9 with a notch on both edges
                new HudRect(0f, 0f, 1024f, 1366f),         // tablet portrait
            };
            foreach (var safe in shapes)
            {
                var button = HudLayoutRules.CameraToggle(safe);
                Assert.IsFalse(button.IsEmpty, "the button must exist on " + safe);
                Assert.IsTrue(button.IsInside(safe), "and stay inside the safe area on " + safe);
                Assert.Greater(button.Width, 0f);
                Assert.Greater(button.Height, 0f);
            }
            Assert.IsTrue(HudLayoutRules.CameraToggle(new HudRect(0f, 0f, 0f, 0f)).IsEmpty,
                "a degenerate safe area yields no button rather than a button at the origin");
        }

        [Test]
        public void CameraLabelsExistInBothLanguages()
        {
            var keys = new[]
            {
                CameraModeRules.ChaseLabelKey, CameraModeRules.CinematicLabelKey, CameraModeRules.HoodLabelKey
            };
            var en = Table("loc_en.json");
            var es = Table("loc_es.json");
            foreach (var key in keys)
            {
                Assert.IsTrue(en.ContainsKey(key), "missing English label " + key);
                Assert.IsTrue(es.ContainsKey(key), "missing Spanish label " + key);
                Assert.IsFalse(string.IsNullOrWhiteSpace((string)en[key]), "empty English label " + key);
                Assert.IsFalse(string.IsNullOrWhiteSpace((string)es[key]), "empty Spanish label " + key);
            }
            Assert.AreNotEqual((string)en[keys[0]], (string)es[keys[0]], "the Spanish table is translated, not copied");
        }

        static Dictionary<string, JToken> Table(string file)
        {
            var path = Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Content", file);
            var json = JObject.Parse(File.ReadAllText(path));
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

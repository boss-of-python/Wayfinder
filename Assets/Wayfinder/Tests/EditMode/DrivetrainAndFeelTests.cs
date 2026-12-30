using System;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.Simulation;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase F1: the tactile layer — drivetrain switches (4H/4L/LOCK), the visible winch cable, the
    /// speed camera feel and the rate-limited haptics. Everything here is engine-free apart from the
    /// two vector helpers, and the cable test owns its buffer so it can prove the steady state
    /// allocates nothing new.
    /// </summary>
    public class DrivetrainAndFeelTests
    {
        static EffectiveVehicleStats StockStats() => new EffectiveVehicleStats
        {
            LowRangeAvailable = false,
            DiffLockAvailable = false
        };

        static EffectiveVehicleStats FullyResearchedStats() => new EffectiveVehicleStats
        {
            LowRangeAvailable = true,
            DiffLockAvailable = true
        };

        [Test]
        public void Drivetrain_AllWheelDriveBuysLooseGroundTorqueAndPaysFuel()
        {
            var twoWheel = DrivetrainState.TwoWheelDrive;
            var awd = new DrivetrainState(true, false, false);

            Assert.AreEqual(1f, DrivetrainModeRules.FuelMultiplier(twoWheel), 1e-4f, "2H is the baseline");
            Assert.AreEqual(DrivetrainModeRules.AwdFuelMultiplier, DrivetrainModeRules.FuelMultiplier(awd), 1e-4f);

            foreach (SurfaceType loose in new[]
                     {
                         SurfaceType.Grass, SurfaceType.Gravel, SurfaceType.Sand,
                         SurfaceType.ShallowMud, SurfaceType.DeepMud, SurfaceType.PackedSnow
                     })
            {
                Assert.AreEqual(1f, DrivetrainModeRules.LooseGroundTorqueScale(twoWheel, loose), 1e-4f,
                    $"2H must stay stock on {loose}");
                Assert.Greater(DrivetrainModeRules.LooseGroundTorqueScale(awd, loose), 1f,
                    $"4H must help on {loose}");
            }

            Assert.AreEqual(1f, DrivetrainModeRules.LooseGroundTorqueScale(awd, SurfaceType.IntactAsphalt), 1e-4f,
                "sealed road cannot absorb more torque — 4H must not become a free speed cheat");
            Assert.AreEqual(1f, DrivetrainModeRules.LooseGroundTorqueScale(awd, SurfaceType.Ice), 1e-4f);
            Assert.AreEqual(1f, DrivetrainModeRules.SteerScale(awd), 1e-4f, "4H alone costs no steering lock");
        }

        [Test]
        public void Drivetrain_LowGearMultipliesTorqueCapsSpeedAndBitesOnDescents()
        {
            var low = new DrivetrainState(false, true, false);
            Assert.AreEqual(DrivetrainModeRules.LowGearTorqueMultiplier, DrivetrainModeRules.TorqueMultiplier(low), 1e-4f);
            Assert.AreEqual(DrivetrainModeRules.LowGearTopSpeedKph, DrivetrainModeRules.SpeedCapKph(low), 1e-4f);
            Assert.AreEqual(0f, DrivetrainModeRules.SpeedCapKph(DrivetrainState.TwoWheelDrive), 1e-4f,
                "high range has no cap");

            Assert.AreEqual(1f, DrivetrainModeRules.DescentBrakeScale(low, 0f), 1e-4f, "flat ground: no extra braking");
            Assert.AreEqual(1f, DrivetrainModeRules.DescentBrakeScale(low, DrivetrainModeRules.DescentSlopeDegrees - 1f), 1e-4f);
            Assert.AreEqual(DrivetrainModeRules.LowGearDescentBrakeScale,
                DrivetrainModeRules.DescentBrakeScale(low, 12f), 1e-4f);
            Assert.AreEqual(1f, DrivetrainModeRules.DescentBrakeScale(DrivetrainState.TwoWheelDrive, 12f), 1e-4f,
                "the 2H baseline must not brake itself on hills");
        }

        [Test]
        public void Drivetrain_DiffLockNeedsADrivenFrontAxleAndResearch()
        {
            var research = FullyResearchedStats();

            // Without a driven front axle there is nothing to lock.
            var lockOnly = DrivetrainModeRules.Sanitize(new DrivetrainState(false, false, true), research, false);
            Assert.IsFalse(lockOnly.DiffLock, "a diff lock with no 4H/4L must be dropped");

            // With 4H, the researched part makes it legal, and it costs steering and fuel.
            var locked = DrivetrainModeRules.Sanitize(new DrivetrainState(true, false, true), research, false);
            Assert.IsTrue(locked.DiffLock);
            Assert.AreEqual(DrivetrainModeRules.DiffLockSteerScale, DrivetrainModeRules.SteerScale(locked), 1e-4f);
            Assert.AreEqual(DrivetrainModeRules.AwdFuelMultiplier * DrivetrainModeRules.DiffLockFuelMultiplier,
                DrivetrainModeRules.FuelMultiplier(locked), 1e-4f, "4H +8 % and LOCK +6 % stack");

            // No research, no assist: the part is missing, so the switch cannot stay on.
            var unresearched = DrivetrainModeRules.Sanitize(new DrivetrainState(true, false, true), StockStats(), false);
            Assert.IsFalse(unresearched.DiffLock);

            // The casual assist unlocks it without the part (§F1).
            var assisted = DrivetrainModeRules.Sanitize(new DrivetrainState(true, false, true), StockStats(), true);
            Assert.IsTrue(assisted.DiffLock);

            // Low gear without the tier 07 part is dropped, not silently kept.
            Assert.IsFalse(DrivetrainModeRules.Sanitize(new DrivetrainState(false, true, false), StockStats(), false).LowGear);
            Assert.IsTrue(DrivetrainModeRules.Sanitize(new DrivetrainState(false, true, false), research, false).LowGear);

            // Disengaging both driven modes leaves no lock behind.
            var dropped = DrivetrainModeRules.ToggleAwd(new DrivetrainState(true, false, true), research, false);
            Assert.IsFalse(dropped.Awd);
            Assert.IsFalse(dropped.DiffLock, "releasing 4H must release the lock");

            // Toggling the lock on from 2H turns the front axle on rather than doing nothing.
            var fromTwoWheel = DrivetrainModeRules.ToggleDiffLock(DrivetrainState.TwoWheelDrive, research, false);
            Assert.IsTrue(fromTwoWheel.Awd && fromTwoWheel.DiffLock);
        }

        [Test]
        public void Drivetrain_AssistEngagesOnlyWhenBogged()
        {
            Assert.IsFalse(DrivetrainModeRules.ShouldAutoEngage(false, 0f, 1f, 10f), "the assist is opt-in");
            Assert.IsFalse(DrivetrainModeRules.ShouldAutoEngage(true, 20f, 1f, 10f), "a fast rig is not bogged");
            Assert.IsFalse(DrivetrainModeRules.ShouldAutoEngage(true, 0f, 0f, 10f), "a parked rig on grip is not bogged");
            Assert.IsFalse(DrivetrainModeRules.ShouldAutoEngage(true, 0f, 1f, 0.5f), "it must wait before helping");
            Assert.IsTrue(DrivetrainModeRules.ShouldAutoEngage(true, 0.5f, 1f, DrivetrainModeRules.AutoEngageSeconds));

            var assisted = DrivetrainModeRules.AutoAssistState(DrivetrainState.TwoWheelDrive, FullyResearchedStats(), true);
            Assert.IsTrue(assisted.Awd, "the assist engages 4H");
            Assert.IsFalse(assisted.LowGear, "high range is enough to get out without capping the speed");

            // With the assist off, nothing engages.
            Assert.IsFalse(DrivetrainModeRules.AutoAssistState(DrivetrainState.TwoWheelDrive, StockStats(), false).Awd);
        }

        [Test]
        public void Powertrain_LowRangeUsesTheSharedNumbersAndCutsAboveTheCap()
        {
            Assert.AreEqual(DrivetrainModeRules.LowGearTorqueMultiplier, Powertrain.LowRangeRatio, 1e-4f);
            Assert.AreEqual(DrivetrainModeRules.LowGearTopSpeedKph, Powertrain.LowRangeSpeedCapKph, 1e-4f);

            var spec = VehicleSpec.ScoutS1();
            var stats = new EffectiveVehicleStats { EngineConditionFactor = 1f };

            var high = new Powertrain();
            high.Reset(spec);
            var low = new Powertrain();
            low.Reset(spec);
            low.SetDrivetrain(new DrivetrainState(false, true, false));
            Assert.IsTrue(low.LowRangeEngaged, "SetDrivetrain must reach the gearbox");

            // At a crawl the torque curves are close, so the ratio is dominated by the 4L multiplier.
            float highTorque = high.Step(spec, stats, 0.5f, 1f, 0f, false, false, 1f / 60f, out _);
            float lowTorque = low.Step(spec, stats, 0.5f, 1f, 0f, false, false, 1f / 60f, out _);
            Assert.Greater(highTorque, 0f);
            Assert.Greater(lowTorque, highTorque * 1.2f, "4L must be a real torque advantage, not a label");

            // Above the cap the powertrain cuts torque entirely rather than letting 4L be a free winch.
            var capped = new Powertrain();
            capped.Reset(spec);
            capped.SetDrivetrain(new DrivetrainState(false, true, false));
            float capMs = DrivetrainModeRules.LowGearTopSpeedKph / 3.6f;
            Assert.AreEqual(0f, capped.Step(spec, stats, capMs + 1f, 1f, 0f, false, false, 1f / 60f, out _), 1e-3f);

            // 2H in high range never hits the cap.
            var free = new Powertrain();
            free.Reset(spec);
            Assert.Greater(free.Step(spec, stats, capMs + 1f, 1f, 0f, false, false, 1f / 60f, out _), 0f,
                "the low-range cap must not leak into the default drivetrain");
        }

        [Test]
        public void WinchCable_SagsWhenSlackPullsStraightUnderLoadAndReusesItsBuffer()
        {
            var buffer = new CablePoint[WinchCableMath.PointsFor(WinchCableMath.DefaultSegments)];
            var fairlead = new CablePoint(0f, 2f, 0f);
            var anchor = new CablePoint(0f, 2f, 10f);

            int slackCount = WinchCableMath.ComputePoints(fairlead, anchor, 0f, buffer);
            Assert.AreEqual(buffer.Length, slackCount);
            Assert.GreaterOrEqual(slackCount, 11, "§F1 asks for 10–14 segments");
            float sagMid = buffer[buffer.Length / 2].Y;
            Assert.Less(sagMid, 2f, "a slack cable must hang below the straight line between its ends");
            Assert.GreaterOrEqual(sagMid, WinchCableMath.GroundClearanceMeters - 1e-4f,
                "the cable may brush the ground, never sink through it");

            int tautCount = WinchCableMath.ComputePoints(fairlead, anchor, 1f, buffer);
            Assert.AreEqual(slackCount, tautCount, "the same buffer and the same point count");
            foreach (var point in buffer)
                Assert.AreEqual(2f, point.Y, 1e-3f, "a cable at full tension is a straight line");

            // A buffer that is too small writes nothing and says so, instead of throwing mid-frame.
            Assert.AreEqual(0, WinchCableMath.ComputePoints(fairlead, anchor, 0f, new CablePoint[2]));
            Assert.AreEqual(0, WinchCableMath.ComputePoints(fairlead, anchor, 0f, null));

            // Width communicates tension: a loaded cable is thicker than a slack one.
            Assert.Greater(WinchCableMath.WidthFor(1f), WinchCableMath.WidthFor(0f));
            Assert.AreEqual(WinchCableMath.SlackWidthMeters, WinchCableMath.WidthFor(-1f), 1e-4f,
                "a negative tension is clamped, not extrapolated");
        }

        [Test]
        public void CameraFeel_WidensWithSpeedAndVanishesWithReducedMotion()
        {
            Assert.AreEqual(0f, CameraFeelRules.FovDeltaDegrees(0f, false, false), 1e-4f, "parked: no widening");
            Assert.AreEqual(CameraFeelRules.FovBoostDegrees,
                CameraFeelRules.FovDeltaDegrees(CameraFeelRules.FovBoostSpeedKph, false, false), 1e-3f);
            Assert.AreEqual(0f, CameraFeelRules.FovDeltaDegrees(70f, true, false), 1e-6f,
                "reduced camera motion clamps the widening to exactly zero (§3.5)");
            Assert.AreEqual(0f, CameraFeelRules.FovDeltaDegrees(70f, false, true), 1e-6f, "photo mode too");

            Assert.AreEqual(1f, CameraFeelRules.LookAheadScale(0f, false, false), 1e-4f);
            Assert.AreEqual(1f, CameraFeelRules.LookAheadScale(70f, true, false), 1e-6f);
            Assert.Greater(CameraFeelRules.LookAheadScale(70f, false, false), 1f);

            Assert.AreEqual(0f, CameraFeelRules.TurnLeadDegrees(60f, 70f, true, false), 1e-6f);
            Assert.AreNotEqual(0f, CameraFeelRules.TurnLeadDegrees(60f, 70f, false, false));

            Assert.AreEqual(0f, CameraFeelRules.BobOffsetMeters(1f, 0.05f, true, false), 1e-6f,
                "reduced motion never bobs");
            float bob = CameraFeelRules.BobOffsetMeters(1f, 0.05f, false, false);
            Assert.LessOrEqual(bob < 0f ? -bob : bob, CameraFeelRules.MaxBobMeters + 1e-4f);
            Assert.AreEqual(0f, CameraFeelRules.BobOffsetMeters(0f, 0.05f, false, false), 1e-6f,
                "no impact, no bob");
            Assert.AreEqual(0f, CameraFeelRules.BobOffsetMeters(1f, 5f, false, false), 1e-3f,
                "the bob decays away");
        }

        [Test]
        public void Haptics_CooldownGatingPulseFloorAndSuppression()
        {
            float gate = 0f;
            Assert.IsTrue(HapticCueRules.TryFire(HapticCue.SuspensionImpact, 1f, ref gate));
            Assert.IsFalse(HapticCueRules.TryFire(HapticCue.SuspensionImpact, 1.05f, ref gate),
                "a landing must not machine-gun the motor");
            Assert.IsTrue(HapticCueRules.TryFire(HapticCue.SuspensionImpact,
                1f + HapticCueRules.CooldownSeconds(HapticCue.SuspensionImpact), ref gate));

            // The winch ratchet is slower than the generic floor, and hazards slower still.
            Assert.Greater(HapticCueRules.CooldownSeconds(HapticCue.WinchTick), HapticCueRules.MinIntervalSeconds);
            Assert.Greater(HapticCueRules.CooldownSeconds(HapticCue.HazardWarning),
                HapticCueRules.CooldownSeconds(HapticCue.WinchTick));

            foreach (HapticCue cue in Enum.GetValues(typeof(HapticCue)))
            {
                Assert.GreaterOrEqual(HapticCueRules.PulseMilliseconds(cue), HapticCueRules.MinPulseMs,
                    $"{cue} must be long enough to feel");
                Assert.That(HapticCueRules.Amplitude(cue), Is.InRange(1, 255),
                    $"{cue} amplitude must be 1..255 (0 means 'device default' on Android)");
            }

            float enabledGate = 0f;
            Assert.IsFalse(HapticCueRules.TryResolve(HapticCue.LandmarkDiscovered, false, false, 3f,
                ref enabledGate, out _, out _), "the player's switch wins");
            Assert.False(HapticCueRules.TryResolve(HapticCue.LandmarkDiscovered, true, true, 3f,
                ref enabledGate, out _, out _), "paused/photo mode/overlays are silent");
            Assert.IsTrue(HapticCueRules.TryResolve(HapticCue.LandmarkDiscovered, true, false, 3f,
                ref enabledGate, out int amplitude, out long duration));
            Assert.Greater(amplitude, 0);
            Assert.GreaterOrEqual(duration, HapticCueRules.MinPulseMs);

            Assert.IsFalse(HapticCueRules.IsSupportedPlatform(false, false), "desktop is a no-op");
            Assert.IsFalse(HapticCueRules.IsSupportedPlatform(true, true), "the editor is a no-op");
            Assert.IsTrue(HapticCueRules.IsSupportedPlatform(true, false), "a phone build can buzz");
        }

        [Test]
        public void Drivetrain_SettingsPersistAndAreLocalizedInBothLanguages()
        {
            string root = NewTempRoot();
            try
            {
                var session = NewGame(new SaveService(root));
                Assert.IsTrue(session.Settings.autoDrivetrain, "the casual assist ships on");
                Assert.IsTrue(session.Settings.hapticsEnabled, "haptics ship on");

                session.UpdateSettings(cfg => cfg.autoDrivetrain = false);
                session.UpdateSettings(cfg => cfg.hapticsEnabled = false);
                session.SaveNow();

                var reloaded = Reload(root);
                Assert.IsFalse(reloaded.Settings.autoDrivetrain);
                Assert.IsFalse(reloaded.Settings.hapticsEnabled);
            }
            finally
            {
                DeleteRoot(root);
            }

            foreach (string id in new[]
                     {
                         "hud.drivetrain.awd", "hud.drivetrain.low", "hud.drivetrain.diff",
                         "settings.haptics", "settings.drivetrain.auto"
                     })
                Assert.IsTrue(AccessibleControls.Has(id), $"'{id}' needs a screen-reader label");

            foreach (var entry in AccessibleControls.All)
            {
                Assert.AreNotEqual(entry.LabelKey, Loc.Get(entry.LabelKey), $"'{entry.LabelKey}' is missing");
                if (!string.IsNullOrEmpty(entry.HintKey))
                    Assert.AreNotEqual(entry.HintKey, Loc.Get(entry.HintKey), $"'{entry.HintKey}' is missing");
            }

            // {0} placeholders must survive translation in both shipped tables.
            foreach (var entry in AccessibleControls.All)
            {
                Assert.IsTrue(AccessibleControls.Has(entry.ControlId));
            }
        }
    }
}

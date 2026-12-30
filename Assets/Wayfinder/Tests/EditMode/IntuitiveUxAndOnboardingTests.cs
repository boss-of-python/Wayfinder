using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.Simulation;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase F2: the compass ribbon, the three steering modes, cruise, the diegetic edge warnings and the
    /// six-hint onboarding flow. All of it is engine-free, so all of it is asserted here rather than on a
    /// phone nobody has held yet.
    /// </summary>
    public class IntuitiveUxAndOnboardingTests
    {
        // ------------------------------------------------------------------ compass

        [Test]
        public void Compass_BearingWrapsAcrossNorthAndSouth()
        {
            // +Z is north, +X is east: these three anchors fix the convention.
            Assert.AreEqual(0f, CompassRibbonModel.BearingDegrees(0f, 0f, 0f, 10f), 1e-3f);
            Assert.AreEqual(90f, CompassRibbonModel.BearingDegrees(0f, 0f, 10f, 0f), 1e-3f);
            Assert.AreEqual(180f, CompassRibbonModel.BearingDegrees(0f, 0f, 0f, -10f), 1e-3f);
            Assert.AreEqual(270f, CompassRibbonModel.BearingDegrees(0f, 0f, -10f, 0f), 1e-3f);

            // 359° to 1° is two degrees to the right, not 358 to the left.
            Assert.AreEqual(-2f, CompassRibbonModel.RelativeDegrees(359f, 1f), 1e-3f);
            Assert.AreEqual(2f, CompassRibbonModel.RelativeDegrees(1f, 359f), 1e-3f);
            Assert.AreEqual(180f, CompassRibbonModel.RelativeDegrees(180f, 0f), 1e-3f);
            // Exactly behind the rig is ±180°; either sign describes the same direction.
            Assert.AreEqual(180f, System.Math.Abs(CompassRibbonModel.RelativeDegrees(-180f, 0f)), 1e-3f);

            Assert.AreEqual(0f, CompassRibbonModel.Normalise(-360f), 1e-3f);
            Assert.AreEqual(45f, CompassRibbonModel.Normalise(405f), 1e-3f);
            Assert.AreEqual(315f, CompassRibbonModel.Normalise(-45f), 1e-3f);
        }

        [Test]
        public void Compass_ArcIsSeventyFiveDegreesEitherSide()
        {
            Assert.IsTrue(CompassRibbonModel.InArc(0f, out float centre));
            Assert.AreEqual(0f, centre, 1e-4f);
            Assert.IsTrue(CompassRibbonModel.InArc(CompassRibbonModel.HalfArcDegrees, out float edge));
            Assert.AreEqual(1f, edge, 1e-4f);
            Assert.IsTrue(CompassRibbonModel.InArc(-CompassRibbonModel.HalfArcDegrees, out float leftEdge));
            Assert.AreEqual(-1f, leftEdge, 1e-4f);
            Assert.IsFalse(CompassRibbonModel.InArc(CompassRibbonModel.HalfArcDegrees + 0.5f, out _),
                "a target just outside the arc is absent, not pinned to the edge pretending to be ahead");
            Assert.IsFalse(CompassRibbonModel.InArc(-90f, out _), "behind the rig is behind the rig");
        }

        [Test]
        public void Compass_ShowsCardinalsTargetsAndHonestDistances()
        {
            var model = new CompassRibbonModel();
            var candidates = new List<CompassCandidate>
            {
                new CompassCandidate(CompassTargetKind.Objective, "Relay ridge", 0f, 300f),   // due north
                new CompassCandidate(CompassTargetKind.Relay, "Forest relay", 0f, 900f),     // too far for radar
                new CompassCandidate(CompassTargetKind.FieldEvent, "Creek gauge", 0f, 120f), // inside radar
                new CompassCandidate(CompassTargetKind.Waypoint, "Behind me", 0f, -200f)     // out of arc
            };

            model.Build(0f, 0f, 0f, candidates);

            int cardinals = 0, objectives = 0, relays = 0, fieldEvents = 0, waypoints = 0;
            foreach (var target in model.Targets)
            {
                switch (target.Kind)
                {
                    case CompassTargetKind.Cardinal: cardinals++; break;
                    case CompassTargetKind.Objective: objectives++; break;
                    case CompassTargetKind.Relay: relays++; break;
                    case CompassTargetKind.FieldEvent: fieldEvents++; break;
                    case CompassTargetKind.Waypoint: waypoints++; break;
                }
            }

            Assert.AreEqual(1, cardinals,
                "heading north with a ±75° arc shows only the N tick; E and W are 90° away and S is behind");
            Assert.AreEqual(1, objectives, "an objective is shown at any range");
            Assert.AreEqual(0, relays, "a relay 900 m away is beyond radar range");
            Assert.AreEqual(1, fieldEvents);
            Assert.AreEqual(0, waypoints, "the waypoint is behind the rig");

            bool objectiveSeen = false;
            foreach (var target in model.Targets)
            {
                if (target.Kind != CompassTargetKind.Objective) continue;
                objectiveSeen = true;
                Assert.AreEqual("Relay ridge", target.Label);
                Assert.AreEqual(300f, target.DistanceMeters, 0.1f);
                Assert.AreEqual("300 m", target.DistanceText);
                Assert.AreEqual(0f, target.Arc01, 1e-4f);
            }
            Assert.IsTrue(objectiveSeen);

            Assert.AreEqual("90 m", CompassRibbonModel.FormatDistance(92f));
            Assert.AreEqual("1.0 km", CompassRibbonModel.FormatDistance(1000f));
            Assert.AreEqual("1.2 km", CompassRibbonModel.FormatDistance(1234f));
        }

        [Test]
        public void Compass_ReusesItsDistanceStringsAndItsBuffer()
        {
            var model = new CompassRibbonModel();
            var candidates = new List<CompassCandidate>
            {
                new CompassCandidate(CompassTargetKind.Objective, "Ridge", 0f, 300f)
            };
            model.Build(0f, 0f, 0f, candidates);
            string first = FirstObjectiveText(model);

            model.Build(0f, 0f, 0f, candidates);
            string second = FirstObjectiveText(model);
            Assert.AreEqual(first, second);
            Assert.AreSame(first, second,
                "an unchanged distance must reuse the same string, or the ribbon allocates twice a second");

            // A real change does produce a new string.
            candidates[0] = new CompassCandidate(CompassTargetKind.Objective, "Ridge", 0f, 500f);
            model.Build(0f, 0f, 0f, candidates);
            Assert.AreEqual("500 m", FirstObjectiveText(model));
            Assert.AreEqual(1, model.Targets.Count - CountCardinals(model), "one objective, not a growing list");
        }

        static string FirstObjectiveText(CompassRibbonModel model)
        {
            foreach (var target in model.Targets)
                if (target.Kind == CompassTargetKind.Objective) return target.DistanceText;
            return string.Empty;
        }

        static int CountCardinals(CompassRibbonModel model)
        {
            int count = 0;
            foreach (var target in model.Targets)
                if (target.Kind == CompassTargetKind.Cardinal) count++;
            return count;
        }

        // ------------------------------------------------------------------ steering

        [Test]
        public void Steering_ModesParseCycleAndPersistInTheExpectedSpellings()
        {
            Assert.IsTrue(SteeringInputRules.TryParse("buttons", out var buttons));
            Assert.AreEqual(SteeringMode.Buttons, buttons);
            Assert.IsTrue(SteeringInputRules.TryParse("WHEEL", out var wheel));
            Assert.AreEqual(SteeringMode.Wheel, wheel);
            Assert.IsTrue(SteeringInputRules.TryParse("tilt", out var tilt));
            Assert.AreEqual(SteeringMode.Tilt, tilt);
            Assert.IsFalse(SteeringInputRules.TryParse("joystick", out var fallback));
            Assert.AreEqual(SteeringMode.Buttons, fallback, "an unknown mode falls back to the shipped default");
            Assert.IsFalse(SteeringInputRules.TryParse(string.Empty, out _));

            Assert.AreEqual("buttons", SteeringInputRules.ToSetting(SteeringMode.Buttons));
            Assert.AreEqual("wheel", SteeringInputRules.ToSetting(SteeringMode.Wheel));
            Assert.AreEqual("tilt", SteeringInputRules.ToSetting(SteeringMode.Tilt));

            Assert.AreEqual(SteeringMode.Wheel, SteeringInputRules.Next(SteeringMode.Buttons));
            Assert.AreEqual(SteeringMode.Tilt, SteeringInputRules.Next(SteeringMode.Wheel));
            Assert.AreEqual(SteeringMode.Buttons, SteeringInputRules.Next(SteeringMode.Tilt));
        }

        [Test]
        public void Steering_TiltDeadzoneWheelDragAndReturnToCentre()
        {
            // Tilt: ±4° is a dead zone, 22° is full lock, and nothing may exceed ±1.
            Assert.AreEqual(0f, SteeringInputRules.TiltToSteer(0f), 1e-4f);
            Assert.AreEqual(0f, SteeringInputRules.TiltToSteer(3.9f), 1e-4f);
            Assert.AreEqual(0f, SteeringInputRules.TiltToSteer(-3.9f), 1e-4f);
            Assert.AreEqual(0f, SteeringInputRules.TiltToSteer(SteeringInputRules.TiltDeadzoneDegrees), 1e-4f);
            Assert.AreEqual(1f, SteeringInputRules.TiltToSteer(SteeringInputRules.TiltFullLockDegrees), 1e-4f);
            Assert.AreEqual(-1f, SteeringInputRules.TiltToSteer(-SteeringInputRules.TiltFullLockDegrees), 1e-4f);
            Assert.AreEqual(1f, SteeringInputRules.TiltToSteer(90f), 1e-4f, "a phone held sideways must not spin the rig");
            Assert.Greater(SteeringInputRules.TiltToSteer(12f), SteeringInputRules.TiltToSteer(6f),
                "the ramp is monotonic");

            // Wheel: a mis-tap is not steering, and a full drag converges on full lock.
            Assert.AreEqual(0f, SteeringInputRules.WheelDragToSteer(0.005f, 1f / 60f, 0f), 1e-4f,
                "inside the drag dead zone the wheel never leaves centre");
            float wheel = 0f;
            for (int i = 0; i < 120; i++)
                wheel = SteeringInputRules.WheelDragToSteer(SteeringInputRules.WheelFullLockDrag, 1f / 60f, wheel);
            Assert.AreEqual(1f, wheel, 0.02f, "a full-lock drag reaches full lock");

            // ... and lifting the thumb returns it to centre smoothly, never in one frame.
            float returned = SteeringInputRules.WheelReturnToCentre(1f, 1f / 60f);
            Assert.Less(returned, 1f);
            Assert.Greater(returned, 0.5f, "one frame is not a snap to centre");
            for (int i = 0; i < 120; i++) returned = SteeringInputRules.WheelReturnToCentre(returned, 1f / 60f);
            Assert.AreEqual(0f, returned, 0.01f);
        }

        [Test]
        public void Steering_CruiseHoldsThrottleAndDiesTheMomentThePlayerDisagrees()
        {
            Assert.AreEqual(0f, SteeringInputRules.CruiseThrottleFor(false), 1e-4f);
            Assert.AreEqual(SteeringInputRules.CruiseThrottle, SteeringInputRules.CruiseThrottleFor(true), 1e-4f);

            Assert.IsFalse(SteeringInputRules.CruiseShouldCancel(false, false, false, 12f), "cruising on an open climb");
            Assert.IsTrue(SteeringInputRules.CruiseShouldCancel(true, false, false, 12f), "the brake always wins");
            Assert.IsTrue(SteeringInputRules.CruiseShouldCancel(false, true, false, 12f), "pausing cancels");
            Assert.IsTrue(SteeringInputRules.CruiseShouldCancel(false, false, true, 12f), "a water stall cancels");
            Assert.IsTrue(SteeringInputRules.CruiseShouldCancel(false, false, false, 0.1f), "a stopped rig cancels");
        }

        // ------------------------------------------------------------------ edge warnings

        [Test]
        public void EdgeWarnings_PickTheStrongestAndStayQuietWhenAllIsWell()
        {
            Assert.AreEqual(EdgeWarning.None, DiegeticWarningRules.Strongest(1f, 0f, 0.6f, 1f));

            Assert.AreEqual(EdgeWarning.LowFuel, DiegeticWarningRules.Strongest(0.10f, 0f, 0.6f, 1f));
            Assert.AreEqual(EdgeWarning.DeepWater, DiegeticWarningRules.Strongest(1f, 0.55f, 0.6f, 1f));
            Assert.AreEqual(EdgeWarning.Damage, DiegeticWarningRules.Strongest(1f, 0f, 0.6f, 0.2f));

            // Thresholds: 20 % fuel, 75 % of the safe wading depth, 70 % damage.
            Assert.AreEqual(0f, DiegeticWarningRules.LowFuelSeverity(0.20f), 1e-4f);
            Assert.Greater(DiegeticWarningRules.LowFuelSeverity(0.10f), 0f);
            Assert.AreEqual(0f, DiegeticWarningRules.DeepWaterSeverity(0.45f, 0.6f), 1e-4f);
            Assert.Greater(DiegeticWarningRules.DeepWaterSeverity(0.5f, 0.6f), 0f);
            Assert.AreEqual(1f, DiegeticWarningRules.DeepWaterSeverity(0.7f, 0.6f), 1e-4f);
            Assert.AreEqual(1f, DiegeticWarningRules.DeepWaterSeverity(0.1f, 0f), 1e-4f,
                "a rig that cannot wade is warned as soon as there is water at all");
            Assert.AreEqual(0f, DiegeticWarningRules.DamageSeverity(0.31f), 1e-4f);
            Assert.Greater(DiegeticWarningRules.DamageSeverity(0.2f), 0f);

            Assert.AreEqual(0f, DiegeticWarningRules.EdgeAlpha(EdgeWarning.None, 1f, 3f, false), 1e-4f);
            Assert.AreEqual(0f, DiegeticWarningRules.EdgeAlpha(EdgeWarning.LowFuel, 0f, 3f, false), 1e-4f);
            float calm = DiegeticWarningRules.EdgeAlpha(EdgeWarning.LowFuel, 1f, 3f, false);
            Assert.Greater(calm, 0f);
            Assert.LessOrEqual(calm, DiegeticWarningRules.MaxEdgeAlpha + 1e-4f, "the rim never becomes a wash");
        }

        [Test]
        public void EdgeWarnings_AreStaticUnderReducedMotion()
        {
            float atOne = DiegeticWarningRules.EdgeAlpha(EdgeWarning.DeepWater, 0.8f, 1f, true);
            float atTwo = DiegeticWarningRules.EdgeAlpha(EdgeWarning.DeepWater, 0.8f, 2.5f, true);
            Assert.AreEqual(atOne, atTwo, 1e-6f, "reduced motion means a static tint, not a breathing one");

            float pulseOne = DiegeticWarningRules.EdgeAlpha(EdgeWarning.DeepWater, 0.8f, 1f, false);
            float pulseTwo = DiegeticWarningRules.EdgeAlpha(EdgeWarning.DeepWater, 0.8f, 2.5f, false);
            Assert.AreNotEqual(pulseOne, pulseTwo, "without reduced motion the rim breathes slowly");
        }

        // ------------------------------------------------------------------ onboarding

        static OnboardingSignals CalmSignals() => new OnboardingSignals
        {
            MetresDriven = 0f,
            HasRevealedMap = false,
            HasMetLooseGround = false,
            HasBeenStuck = false,
            FuelFraction = 1f,
            EscrowedSalvage = 0,
            IsVeteranSave = false
        };

        [Test]
        public void Onboarding_FiresEachHintOnceInTheOrderAPlayerMeetsThem()
        {
            var rules = new OnboardingPromptRules();
            var signals = CalmSignals();
            Assert.IsFalse(rules.TryAdvance(signals, out _), "nothing has happened yet");

            var fired = new List<OnboardingHint>();
            signals.MetresDriven = OnboardingPromptRules.FirstDriveMeters;
            Assert.IsTrue(rules.TryAdvance(signals, out var first));
            fired.Add(first);
            Assert.IsFalse(rules.TryAdvance(signals, out _), "the same moment never fires twice");

            signals.HasRevealedMap = true;
            Assert.IsTrue(rules.TryAdvance(signals, out var second));
            fired.Add(second);
            signals.HasMetLooseGround = true;
            Assert.IsTrue(rules.TryAdvance(signals, out var third));
            fired.Add(third);
            signals.HasBeenStuck = true;
            Assert.IsTrue(rules.TryAdvance(signals, out var fourth));
            fired.Add(fourth);
            signals.FuelFraction = 0.40f;
            Assert.IsTrue(rules.TryAdvance(signals, out var fifth));
            fired.Add(fifth);
            signals.EscrowedSalvage = OnboardingPromptRules.SalvageHintUnits;
            Assert.IsTrue(rules.TryAdvance(signals, out var sixth));
            fired.Add(sixth);

            CollectionAssert.AreEqual(new[]
            {
                OnboardingHint.FirstDrive, OnboardingHint.MapReveal, OnboardingHint.Drivetrain,
                OnboardingHint.Winch, OnboardingHint.FuelCamp, OnboardingHint.BankSalvage
            }, fired);
            Assert.AreEqual(6, rules.Seen.Count);
            Assert.IsFalse(rules.TryAdvance(signals, out _), "all six are done");

            foreach (OnboardingHint hint in fired)
            {
                string id = OnboardingPromptRules.IdOf(hint);
                Assert.AreEqual(id, OnboardingPromptRules.TextKeyOf(hint));
                Assert.AreEqual(hint, OnboardingPromptRules.Parse(id));
            }
            Assert.IsNull(OnboardingPromptRules.Parse("hint.removed_in_a_later_build"));
        }

        [Test]
        public void Onboarding_VeteranSavesAreNotTouredAndSeenHintsSurviveAReload()
        {
            var veteran = CalmSignals();
            veteran.IsVeteranSave = true;
            veteran.MetresDriven = 500f;
            veteran.HasRevealedMap = true;
            var veteranRules = new OnboardingPromptRules();
            Assert.IsFalse(veteranRules.TryAdvance(veteran, out _),
                "a save with completed missions is not congratulated for driving forward");

            string root = NewTempRoot();
            try
            {
                var session = NewGame(new SaveService(root));
                Assert.IsFalse(session.HasSeenOnboardingHint(OnboardingHint.FirstDrive));
                Assert.IsTrue(session.MarkOnboardingHintSeen(OnboardingHint.FirstDrive));
                Assert.IsFalse(session.MarkOnboardingHintSeen(OnboardingHint.FirstDrive), "marking twice is a no-op");
                session.SaveNow();

                var reloaded = Reload(root);
                Assert.IsTrue(reloaded.HasSeenOnboardingHint(OnboardingHint.FirstDrive),
                    "the hint must stay seen across a save/reload");

                // The rules object the HUD uses is fed from the save, so it starts where the player left off.
                var rules = new OnboardingPromptRules();
                rules.Restore(reloaded.OnboardingHintIds);
                Assert.IsTrue(rules.HasSeen(OnboardingHint.FirstDrive));
                var signals = CalmSignals();
                signals.MetresDriven = 100f;
                Assert.IsFalse(rules.TryAdvance(signals, out _),
                    "the only moment the player has met so far is the one already shown");
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void Onboarding_SettingsAndStringsAreLocalizedAndLabelled()
        {
            string root = NewTempRoot();
            try
            {
                var session = NewGame(new SaveService(root));
                Assert.AreEqual("buttons", session.Settings.steeringMode, "buttons ship as the default");
                session.UpdateSettings(cfg => cfg.steeringMode = "wheel");
                session.SaveNow();
                Assert.AreEqual("wheel", Reload(root).Settings.steeringMode);
            }
            finally
            {
                DeleteRoot(root);
            }

            foreach (string id in new[] { "hud.cruise", "settings.steering" })
                Assert.IsTrue(AccessibleControls.Has(id), $"'{id}' needs a screen-reader label");

            foreach (var entry in AccessibleControls.All)
            {
                Assert.AreNotEqual(entry.LabelKey, Loc.Get(entry.LabelKey), $"'{entry.LabelKey}' is missing");
                if (!string.IsNullOrEmpty(entry.HintKey))
                    Assert.AreNotEqual(entry.HintKey, Loc.Get(entry.HintKey), $"'{entry.HintKey}' is missing");
            }

            // The six hint lines must exist in the active table, not fall back to English keys.
            for (int i = 0; i <= (int)OnboardingHint.BankSalvage; i++)
            {
                string key = OnboardingPromptRules.TextKeyOf((OnboardingHint)i);
                Assert.AreNotEqual(key, Loc.Get(key), $"'{key}' is missing from the string table");
            }
        }
    }
}

using System.Collections.Generic;
using System.IO;
using Newtonsoft.Json.Linq;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase F3: the guided first run. Phase F2 shipped six contextual hints that fire once when a player
    /// meets a moment; a hint teaches a control, not a goal. This suite pins the goal: six ordered steps,
    /// each completed by something the session can observe, each persisted, none of them gating a player.
    ///
    /// Engine-free, like the rest of the campaign suites, so the flow is asserted here rather than on a
    /// phone nobody has held yet.
    /// </summary>
    public class TutorialPlanTests
    {
        static TutorialSignals Nothing => new TutorialSignals { TutorialActive = true };

        static TutorialSignals Everything => new TutorialSignals
        {
            MetresDriven = 500f,
            OpenedMap = true,
            EngagedAllWheelOrLowRange = true,
            AttachedWinch = true,
            BankedSalvage = 40,
            CompletedMissions = 1,
            TutorialActive = true
        };

        // ---------------------------------------------------------------- the plan itself

        [Test]
        public void ThePlanIsSixOrderedStepsAndTheEnumIsItsIndex()
        {
            Assert.AreEqual(TutorialPlan.StepCount, TutorialPlan.Steps.Length);
            for (int i = 0; i < TutorialPlan.Steps.Length; i++)
            {
                Assert.AreEqual(i, (int)TutorialPlan.Steps[i],
                    "the enum value is the step index, so a save flag needs no second numbering scheme");
                Assert.IsFalse(string.IsNullOrEmpty(TutorialPlan.IdOf(TutorialPlan.Steps[i])));
            }

            var ids = new HashSet<string>();
            var texts = new HashSet<string>();
            foreach (var step in TutorialPlan.Steps)
            {
                Assert.IsTrue(ids.Add(TutorialPlan.IdOf(step)), "two steps share an id: " + step);
                Assert.IsTrue(texts.Add(TutorialPlan.TextFor(step)), "two steps share a line: " + step);
                Assert.Greater(TutorialPlan.TextFor(step).Length, 10, step + " has no useful instruction");
            }
        }

        [Test]
        public void AStepCompletesOnlyWhenItsOwnMomentHappens()
        {
            // Driving 39 m teaches nothing; 40 m teaches the first step and only the first step.
            var nearly = Nothing;
            nearly.MetresDriven = TutorialPlan.DrivingTargetMeters - 1f;
            Assert.IsFalse(TutorialPlan.IsSatisfied(TutorialStep.GetMoving, nearly));
            nearly.MetresDriven = TutorialPlan.DrivingTargetMeters;
            Assert.IsTrue(TutorialPlan.IsSatisfied(TutorialStep.GetMoving, nearly));

            // Banking Salvage does not tick the map, the drivetrain or the winch.
            var banker = Nothing;
            banker.BankedSalvage = TutorialPlan.SalvageTargetUnits;
            Assert.IsTrue(TutorialPlan.IsSatisfied(TutorialStep.BankSalvage, banker));
            Assert.IsFalse(TutorialPlan.IsSatisfied(TutorialStep.OpenTheMap, banker));
            Assert.IsFalse(TutorialPlan.IsSatisfied(TutorialStep.EngageFourByFour, banker));
            Assert.IsFalse(TutorialPlan.IsSatisfied(TutorialStep.WinchOut, banker));
            Assert.IsFalse(TutorialPlan.IsSatisfied(TutorialStep.TurnInTheFirstJob, banker));
        }

        [Test]
        public void TheTourOnlyEverWalksForward()
        {
            var all = Everything;
            // A save that has done everything at once jumps straight to the end: nothing is re-taught.
            Assert.AreEqual(TutorialPlan.StepCount, TutorialPlan.NextStepIndex(0, all));

            // And a step count never goes backwards, whatever the world says.
            for (int done = 0; done <= TutorialPlan.StepCount; done++)
                Assert.GreaterOrEqual(TutorialPlan.NextStepIndex(done, Nothing), done,
                    "the tour must never walk backwards from " + done);

            // A corrupt count is clamped rather than indexed past the end of the array.
            Assert.AreEqual(0, TutorialPlan.Clamp(-3));
            Assert.AreEqual(TutorialPlan.StepCount, TutorialPlan.Clamp(TutorialPlan.StepCount + 5));
            Assert.AreEqual(TutorialPlan.StepCount, TutorialPlan.NextStepIndex(99, Nothing));
            Assert.IsTrue(TutorialPlan.IsComplete(99));
            Assert.IsFalse(TutorialPlan.IsComplete(TutorialPlan.StepCount - 1));
        }

        [Test]
        public void TheLabelNumbersTheStepAndClosesWithTheDoneLine()
        {
            string first = TutorialPlan.ProgressLabel(0);
            StringAssert.Contains("1/" + TutorialPlan.StepCount, first);
            StringAssert.Contains(TutorialPlan.TextFor(TutorialStep.GetMoving), first);

            string last = TutorialPlan.ProgressLabel(TutorialPlan.StepCount - 1);
            StringAssert.Contains(TutorialPlan.StepCount + "/" + TutorialPlan.StepCount, last);
            StringAssert.Contains(TutorialPlan.TextFor(TutorialStep.TurnInTheFirstJob), last);

            string done = TutorialPlan.ProgressLabel(TutorialPlan.StepCount);
            Assert.IsNotEmpty(done);
            Assert.AreNotEqual(last, done, "the finished tour says something different from its last step");
        }

        // ---------------------------------------------------------------- the session owns the progress

        [Test]
        public void ANewGameStartsWithNothingTaughtAndRetiresTheTourOnTheLastStep()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var session = CampaignTestKit.NewGame(new SaveService(root));
                Assert.IsTrue(session.TutorialActive, "a new save starts inside the tutorial (§5.6)");
                Assert.AreEqual(0, session.TutorialStepsCompleted);
                Assert.IsTrue(session.TutorialInProgress);

                var hud = HudModel.Build(session);
                StringAssert.Contains("1/" + TutorialPlan.StepCount, hud.TutorialLine,
                    "the HUD shows the first step on the first frame of a new save");

                // Each signal only advances the step it belongs to.
                var signals = Nothing;
                signals.MetresDriven = TutorialPlan.DrivingTargetMeters;
                Assert.AreEqual(1, session.AdvanceTutorial(signals));
                Assert.AreEqual(1, session.TutorialStepsCompleted);
                signals.OpenedMap = true;
                Assert.AreEqual(2, session.AdvanceTutorial(signals));
                signals.EngagedAllWheelOrLowRange = true;
                Assert.AreEqual(3, session.AdvanceTutorial(signals));
                signals.AttachedWinch = true;
                Assert.AreEqual(4, session.AdvanceTutorial(signals));
                signals.BankedSalvage = TutorialPlan.SalvageTargetUnits;
                Assert.AreEqual(5, session.AdvanceTutorial(signals));
                signals.CompletedMissions = 1;
                Assert.AreEqual(TutorialPlan.StepCount, session.AdvanceTutorial(signals));
                Assert.IsFalse(session.TutorialInProgress, "six steps is the whole tour");

                // Finishing the steps empties the HUD line (the closing line is a toast, not a permanent
                // fixture) and leaves the tutorial flag alone: only the first turn-in retires the tour.
                Assert.IsTrue(session.TutorialActive, "the tour itself is retired by the turn-in, not the steps");
                Assert.IsEmpty(HudModel.Build(session).TutorialLine, "a finished tour leaves no HUD line");
                StringAssert.Contains("complete", TutorialPlan.ProgressLabel(TutorialPlan.StepCount).ToLowerInvariant(),
                    "the toast that closes the tour says so");
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        [Test]
        public void ProgressSurvivesASaveAndReloadAndTheRetirementSticks()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var session = CampaignTestKit.NewGame(new SaveService(root));
                var signals = Nothing;
                signals.MetresDriven = TutorialPlan.DrivingTargetMeters;
                signals.OpenedMap = true;
                Assert.AreEqual(2, session.AdvanceTutorial(signals));
                Assert.IsTrue(session.SaveNow().Success);

                var reloaded = CampaignTestKit.Reload(root);
                Assert.AreEqual(2, reloaded.TutorialStepsCompleted,
                    "a reload must not replay the steps this save already did");
                StringAssert.Contains("3/" + TutorialPlan.StepCount, HudModel.Build(reloaded).TutorialLine);

                // Retirement is a save change too: the old inline removal never marked the save dirty.
                Assert.IsTrue(reloaded.MarkTutorialStepComplete(2), "a step is recorded once");
                Assert.IsFalse(reloaded.MarkTutorialStepComplete(2), "and only once");
                Assert.IsTrue(reloaded.FinishTutorial());
                Assert.IsFalse(reloaded.TutorialActive);
                Assert.IsFalse(reloaded.FinishTutorial(), "retiring twice is not a change");
                Assert.IsTrue(reloaded.SaveNow().Success);

                var retired = CampaignTestKit.Reload(root);
                Assert.IsFalse(retired.TutorialActive, "a retired tutorial stays retired");
                Assert.IsFalse(retired.TutorialInProgress);
                Assert.IsEmpty(HudModel.Build(retired).TutorialLine, "a retired tour shows no line");
                Assert.AreEqual(3, retired.TutorialStepsCompleted, "the record of what was taught survives");
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        [Test]
        public void AVeteranSaveIsNeverShownTheTour()
        {
            string root = CampaignTestKit.NewTempRoot();
            try
            {
                var session = CampaignTestKit.NewGame(new SaveService(root));
                // The first contract is the tutorial (§5.6): turning it in retires the flag.
                CampaignTestKit.PlayQ01(session);
                Assert.IsFalse(session.TutorialActive, "Q01 completion retires the tour");
                Assert.IsFalse(session.TutorialInProgress);
                Assert.IsEmpty(HudModel.Build(session).TutorialLine);

                // And the tick is a no-op once retired, whatever the world reports.
                int before = session.TutorialStepsCompleted;
                Assert.AreEqual(before, session.AdvanceTutorial(Everything));
                Assert.AreEqual(before, session.TutorialStepsCompleted);
            }
            finally
            {
                CampaignTestKit.DeleteRoot(root);
            }
        }

        // ---------------------------------------------------------------- localization

        /// <summary>The eight keys the tutorial asks for — the same literals TutorialPlan.cs passes to Loc.</summary>
        static readonly string[] TutorialKeys =
        {
            "tutorial.header", "tutorial.done", "tutorial.step.drive", "tutorial.step.map",
            "tutorial.step.drivetrain", "tutorial.step.winch", "tutorial.step.bank", "tutorial.step.turn_in"
        };

        [Test]
        public void EveryTutorialLineExistsInBothLanguagesAndIsTranslated()
        {
            var en = LoadLoc("loc_en.json");
            var es = LoadLoc("loc_es.json");
            Assert.AreEqual(TutorialPlan.StepCount + 2, TutorialKeys.Length,
                "one line per step, plus the header and the closing line");

            foreach (string key in TutorialKeys)
            {
                Assert.IsTrue(en.ContainsKey(key), "loc_en is missing '" + key + "'");
                Assert.IsTrue(es.ContainsKey(key), "loc_es is missing '" + key + "'");
                Assert.IsNotEmpty(en[key], key + " is empty in English");
                Assert.IsNotEmpty(es[key], key + " is empty in Spanish");
            }

            // The step lines are instructions, so Spanish must not still be English. The header is the same
            // word in both languages ("Tutorial"), which is why it is not in this list.
            foreach (string key in TutorialKeys)
            {
                if (key == "tutorial.header") continue;
                Assert.AreNotEqual(en[key], es[key], "'" + key + "' is still English in loc_es.json");
            }

            // And the plan's own text function is reading the table, not falling back to its English default.
            // Content has to be loaded first (Loc.UseLanguage before load is the G3 regression), and the
            // previous language is restored so this test cannot leak state into the rest of the suite.
            _ = CampaignTestKit.Content;
            string previous = Loc.Language;
            try
            {
                Assert.IsTrue(Loc.UseLanguage("en"), "loc_en.json must be registered by content load");
                foreach (var step in TutorialPlan.Steps)
                    Assert.AreEqual(en[KeyFor(step)], TutorialPlan.TextFor(step),
                        "the plan must use the table for " + step);
            }
            finally
            {
                Loc.UseLanguage(previous);
            }
        }

        static string KeyFor(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.GetMoving: return "tutorial.step.drive";
                case TutorialStep.OpenTheMap: return "tutorial.step.map";
                case TutorialStep.EngageFourByFour: return "tutorial.step.drivetrain";
                case TutorialStep.WinchOut: return "tutorial.step.winch";
                case TutorialStep.BankSalvage: return "tutorial.step.bank";
                default: return "tutorial.step.turn_in";
            }
        }

        static Dictionary<string, string> LoadLoc(string file)
        {
            var json = JObject.Parse(File.ReadAllText(Path.Combine(CampaignTestKit.ContentDir, file)));
            var table = new Dictionary<string, string>();
            foreach (var pair in json)
                if (!pair.Key.StartsWith("_")) table[pair.Key] = pair.Value?.ToString() ?? string.Empty;
            return table;
        }
    }
}

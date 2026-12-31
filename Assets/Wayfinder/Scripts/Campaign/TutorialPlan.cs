using System;
using Wayfinder.Core;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// The six moments that teach the loop in under ten minutes (§2.3), in the order a new player meets
    /// them. The enum values are the step indices, so a save can persist "step N done" as a flag without a
    /// second numbering scheme.
    /// </summary>
    public enum TutorialStep
    {
        GetMoving = 0,
        OpenTheMap = 1,
        EngageFourByFour = 2,
        WinchOut = 3,
        BankSalvage = 4,
        TurnInTheFirstJob = 5
    }

    /// <summary>
    /// What the running session can tell the tutorial. Deliberately plain numbers and booleans: the rules
    /// below are engine-free, so the flow is asserted in EditMode instead of on a phone nobody has held.
    /// </summary>
    public struct TutorialSignals
    {
        /// <summary>Metres driven since the save was created (never decreases).</summary>
        public float MetresDriven;
        /// <summary>The player has opened the map at least once.</summary>
        public bool OpenedMap;
        /// <summary>All-wheel drive or low range has been engaged.</summary>
        public bool EngagedAllWheelOrLowRange;
        /// <summary>The winch has been attached to an anchor at least once.</summary>
        public bool AttachedWinch;
        /// <summary>Salvage currently banked (never decreases except on a purchase).</summary>
        public int BankedSalvage;
        /// <summary>Missions completed on this save.</summary>
        public int CompletedMissions;
        /// <summary>False once the first job has been turned in (§5.6 clears the tutorial flag).</summary>
        public bool TutorialActive;
    }

    /// <summary>
    /// Phase F3: the guided first run. Phase F2 shipped six contextual hints that fire once when a player
    /// happens to meet a moment; a hint teaches a control, not a goal. This plan is the goal: one ordered
    /// step at a time, each with a completion the session can observe, each persisted so a reload does not
    /// replay the tour and a returning player is never congratulated for driving forward.
    ///
    /// It is deliberately not a corridor: nothing is gated, nothing pauses, and every step can be satisfied
    /// out of order by simply doing the thing — a player who banks Salvage before touching the map sees the
    /// map step vanish rather than being told to un-bank it. That is the whole "skip what already happened"
    /// rule in one sentence.
    /// </summary>
    public static class TutorialPlan
    {
        /// <summary>How many steps the guided first run has.</summary>
        public const int StepCount = 6;

        /// <summary>
        /// Distance that counts as "you are driving now". Deliberately the same number the first Phase F2
        /// hint uses: the hint and the step describe one moment, so they must not drift apart.
        /// </summary>
        public const float DrivingTargetMeters = OnboardingPromptRules.FirstDriveMeters;

        /// <summary>Banked units that make "you can bank Salvage" true.</summary>
        public const int SalvageTargetUnits = 1;

        /// <summary>The steps in play order. Index == enum value, asserted by a test.</summary>
        public static readonly TutorialStep[] Steps =
        {
            TutorialStep.GetMoving,
            TutorialStep.OpenTheMap,
            TutorialStep.EngageFourByFour,
            TutorialStep.WinchOut,
            TutorialStep.BankSalvage,
            TutorialStep.TurnInTheFirstJob
        };

        /// <summary>A step's stable save spelling, e.g. <c>tutorial.step.winch_out</c>.</summary>
        public static string IdOf(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.GetMoving: return "tutorial.step.get_moving";
                case TutorialStep.OpenTheMap: return "tutorial.step.open_the_map";
                case TutorialStep.EngageFourByFour: return "tutorial.step.engage_four_by_four";
                case TutorialStep.WinchOut: return "tutorial.step.winch_out";
                case TutorialStep.BankSalvage: return "tutorial.step.bank_salvage";
                default: return "tutorial.step.turn_in";
            }
        }

        /// <summary>True when the world already proves this step: it is then skipped, never re-taught.</summary>
        public static bool IsSatisfied(TutorialStep step, in TutorialSignals signals)
        {
            switch (step)
            {
                case TutorialStep.GetMoving:
                    return signals.MetresDriven >= DrivingTargetMeters;
                case TutorialStep.OpenTheMap:
                    return signals.OpenedMap;
                case TutorialStep.EngageFourByFour:
                    return signals.EngagedAllWheelOrLowRange;
                case TutorialStep.WinchOut:
                    return signals.AttachedWinch;
                case TutorialStep.BankSalvage:
                    return signals.BankedSalvage >= SalvageTargetUnits;
                default:
                    return signals.CompletedMissions > 0;
            }
        }

        /// <summary>
        /// The step the player should be looking at, given how many are already done and what the world
        /// proves. Returns <see cref="StepCount"/> when the tour is over. Monotonic in
        /// <paramref name="completedSteps"/>: a step is only ever skipped forward, so a reload can never
        /// walk the tour backwards.
        /// </summary>
        public static int NextStepIndex(int completedSteps, in TutorialSignals signals)
        {
            int index = Clamp(completedSteps);
            while (index < StepCount && IsSatisfied(Steps[index], signals)) index++;
            return index;
        }

        /// <summary>True when every step is behind the player.</summary>
        public static bool IsComplete(int completedSteps) => Clamp(completedSteps) >= StepCount;

        /// <summary>Clamps a persisted step count into range, so a corrupt save cannot index past the end.</summary>
        public static int Clamp(int completedSteps) => completedSteps < 0 ? 0 : (completedSteps > StepCount ? StepCount : completedSteps);

        /// <summary>
        /// One line per step. The keys are spelled out literally at the call site on purpose: the
        /// localization linter only credits a key it can see there, and a tutorial step that silently falls
        /// back to English is exactly the bug nobody notices until a Spanish player reports it.
        /// </summary>
        public static string TextFor(TutorialStep step)
        {
            switch (step)
            {
                case TutorialStep.GetMoving:
                    return Loc.Get("tutorial.step.drive", "Drive forward — the ridge marker starts your map.");
                case TutorialStep.OpenTheMap:
                    return Loc.Get("tutorial.step.map", "Open the map (M) to see the ground you have covered.");
                case TutorialStep.EngageFourByFour:
                    return Loc.Get("tutorial.step.drivetrain", "Loose ground: switch to 4H, or 4L on a climb.");
                case TutorialStep.WinchOut:
                    return Loc.Get("tutorial.step.winch", "Stuck? Attach the winch to an anchor and reel out.");
                case TutorialStep.BankSalvage:
                    return Loc.Get("tutorial.step.bank", "Bank your loose Salvage at the garage before it is lost.");
                default:
                    return Loc.Get("tutorial.step.turn_in", "Turn in your first job at the garage board.");
            }
        }

        /// <summary>
        /// The one line the HUD and the toast share: "Tutorial 2/6 · Open the map (M) …", or the closing
        /// line once all six are done.
        /// </summary>
        public static string ProgressLabel(int completedSteps)
        {
            int done = Clamp(completedSteps);
            if (done >= StepCount) return Loc.Get("tutorial.done", "Tutorial complete — the map is yours.");
            return Loc.Get("tutorial.header", "Tutorial") + " " + (done + 1) + "/" + StepCount + " · " +
                   TextFor(Steps[done]);
        }
    }
}

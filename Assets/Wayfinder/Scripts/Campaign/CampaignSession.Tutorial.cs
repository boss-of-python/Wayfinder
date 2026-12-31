using System;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// Phase F3: the guided first run, as progression rather than as a HUD state. "Have I been taught the
    /// winch yet?" has to survive a reload and a device restart, so it lives in the save — the same
    /// <c>TutorialFlags</c> set that already carries <c>tutorial.active</c>, which means no save-schema bump
    /// and no migration for the saves shipped before this batch.
    ///
    /// One flag per completed step (<c>tutorial.step.0</c> … <c>tutorial.step.5</c>). The count is derived,
    /// not stored: a corrupt or hand-edited save can at worst re-teach a step, never skip one, because the
    /// reader stops at the first missing index.
    /// </summary>
    public sealed partial class CampaignSession
    {
        /// <summary>Flag prefix for one completed tutorial step.</summary>
        public const string TutorialStepFlagPrefix = "tutorial.step.";

        /// <summary>
        /// How many tutorial steps this save has completed, counting from the first. Stops at the first gap,
        /// so the tour can never be half-skipped by a stray flag.
        /// </summary>
        public int TutorialStepsCompleted
        {
            get
            {
                int done = 0;
                while (done < TutorialPlan.StepCount && TutorialFlags.Contains(TutorialStepFlagPrefix + done))
                    done++;
                return done;
            }
        }

        /// <summary>True while there is still something to teach and the tutorial has not been retired.</summary>
        public bool TutorialInProgress => TutorialActive && !TutorialPlan.IsComplete(TutorialStepsCompleted);

        /// <summary>
        /// Records one completed step. Returns false when it was already recorded, so a caller can never
        /// double-count and the autosave is only marked dirty on a real change.
        /// </summary>
        public bool MarkTutorialStepComplete(int stepIndex)
        {
            if (stepIndex < 0 || stepIndex >= TutorialPlan.StepCount) return false;
            if (!TutorialFlags.Add(TutorialStepFlagPrefix + stepIndex)) return false;
            _autosave.MarkDirty();
            return true;
        }

        /// <summary>
        /// One tutorial tick. Advances past every step the world already proves (in order) and records the
        /// new ones. Returns the new step count, so the caller can compare with what it had and only speak
        /// when something actually changed.
        /// </summary>
        public int AdvanceTutorial(in TutorialSignals signals)
        {
            int before = TutorialStepsCompleted;
            if (!TutorialActive || TutorialPlan.IsComplete(before)) return before;

            // A signal wrapped in the struct by the caller may be stale on TutorialActive; the session
            // owns that decision, so it is restated here rather than trusted from the driver.
            var current = signals;
            current.TutorialActive = true;

            int next = TutorialPlan.NextStepIndex(before, current);
            for (int step = before; step < next; step++) MarkTutorialStepComplete(step);
            return next;
        }

        /// <summary>
        /// Retires the tour: called when the first job is turned in (§5.6). The completed-step flags stay, so
        /// the save still records what was taught; only <c>tutorial.active</c> goes, which is what stops a
        /// replayed Q01 from restarting the tour. Marks the save dirty — the old inline removal did not, so
        /// the retirement could be lost to the next load.
        /// </summary>
        public bool FinishTutorial()
        {
            if (!TutorialFlags.Remove(TutorialFlag)) return false;
            _autosave.MarkDirty();
            return true;
        }
    }
}

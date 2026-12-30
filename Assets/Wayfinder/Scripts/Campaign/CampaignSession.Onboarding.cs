using System;
using System.Collections.Generic;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// Phase F2: the onboarding hints the player has already seen. Kept on the session (not in the HUD)
    /// because "have I been told this?" is progression, and progression must survive a reload.
    /// </summary>
    public sealed partial class CampaignSession
    {
        readonly SortedSet<string> _seenOnboardingHints = new SortedSet<string>(StringComparer.Ordinal);

        /// <summary>The hints this save has already shown, in their persisted spelling.</summary>
        public IReadOnlyCollection<string> OnboardingHintIds => _seenOnboardingHints;

        /// <summary>
        /// True for a save that already has a completed mission: a returning player does not need the
        /// first-minute tour, and showing it would read as the game having forgotten them.
        /// </summary>
        public bool IsVeteranSave => Missions.CompletedCodeSet.Count > 0;

        /// <summary>
        /// Fills the engine-free rules object with what this save already knows. Allocation-light: the
        /// rules object keeps its own set and only copies the ids once.
        /// </summary>
        public void RestoreOnboardingHints(IEnumerable<string> ids)
        {
            _seenOnboardingHints.Clear();
            if (ids == null) return;
            foreach (var id in ids)
                if (OnboardingPromptRules.Parse(id) != null) _seenOnboardingHints.Add(id);
        }

        public bool HasSeenOnboardingHint(OnboardingHint hint) =>
            _seenOnboardingHints.Contains(OnboardingPromptRules.IdOf(hint));

        /// <summary>
        /// Records that a hint was shown. Returns false when it was already known, so a caller can never
        /// double-count (and the autosave is only marked dirty on a real change).
        /// </summary>
        public bool MarkOnboardingHintSeen(OnboardingHint hint)
        {
            string id = OnboardingPromptRules.IdOf(hint);
            if (!_seenOnboardingHints.Add(id)) return false;
            _autosave.MarkDirty();
            return true;
        }
    }
}

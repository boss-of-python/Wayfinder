using System;

namespace Wayfinder.Campaign
{
    /// <summary>Frontier Trial medal tiers.</summary>
    public enum TrialMedal
    {
        None = 0,
        Bronze = 1,
        Silver = 2,
        Gold = 3
    }

    /// <summary>
    /// Bronze / Silver / Gold from a personal best and the trial's par time (Phase F4.2). Engine-free and pure:
    /// a medal is a function of the saved best time, so no new save field is needed and an old save with best
    /// times in it immediately shows the medals it earned.
    /// </summary>
    public static class TrialMedalRules
    {
        /// <summary>A run at or under 85 % of par is Gold.</summary>
        public const float GoldFactor = 0.85f;

        /// <summary>
        /// Gold ≤ par × 0.85, Silver ≤ par, Bronze for any slower completed run. No par (or no completed run)
        /// means no medal — a trial that has never been finished cannot have earned one.
        /// </summary>
        public static TrialMedal Evaluate(float? bestSeconds, float parSeconds)
        {
            if (!bestSeconds.HasValue || parSeconds <= 0f) return TrialMedal.None;
            float best = bestSeconds.Value;
            if (best <= 0f || float.IsNaN(best) || float.IsInfinity(best)) return TrialMedal.None;
            if (best <= parSeconds * GoldFactor) return TrialMedal.Gold;
            if (best <= parSeconds) return TrialMedal.Silver;
            return TrialMedal.Bronze;
        }

        /// <summary>True when the medal improved (or was earned for the first time).</summary>
        public static bool IsUpgrade(TrialMedal from, TrialMedal to) => to > from;

        /// <summary>An index into the medal row for tests and sorting; None is 0.</summary>
        public static int Rank(TrialMedal medal) => (int)medal;
    }
}

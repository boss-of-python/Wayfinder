using System.Collections.Generic;

namespace Wayfinder.Core
{
    /// <summary>
    /// Phase G3 (KI-064): the numbers a screen reader needs to react to, sampled from the run. A struct, so the
    /// poll itself allocates nothing.
    /// </summary>
    public struct AccessibilitySnapshot
    {
        public float Fuel01;
        public float EngineCondition01;
        public int ContractsCompleted;
        public int RelaysRestored;
        public int TrialsCompleted;

        /// <summary>True while the low-fuel warning is armed: it fires once, then stays quiet until re-armed.</summary>
        public bool FuelArmed;

        /// <summary>True while the engine-damage warning is armed.</summary>
        public bool DamageArmed;

        public AccessibilitySnapshot(float fuel01, float engineCondition01, int contractsCompleted,
            int relaysRestored, int trialsCompleted)
        {
            Fuel01 = fuel01;
            EngineCondition01 = engineCondition01;
            ContractsCompleted = contractsCompleted;
            RelaysRestored = relaysRestored;
            TrialsCompleted = trialsCompleted;
            // A state that starts already past the threshold is quiet: nothing has *changed* yet.
            FuelArmed = fuel01 > ScreenReaderRules.LowFuelThreshold;
            DamageArmed = engineCondition01 > ScreenReaderRules.DamageThreshold;
        }
    }

    /// <summary>
    /// Phase G3: when the game should *say* something, decided without a device.
    ///
    /// Two rules, both deliberate:
    ///
    /// * **Transitions, not states.** A warning is announced when it starts, and not again until it has cleared
    ///   past a recovery threshold. Otherwise a blind player hears "fuel low" every poll for ten minutes.
    /// * **Rate limit.** The same message may not repeat inside <see cref="DedupeSeconds"/> (the brief's 1.5 s),
    ///   and no two messages may fire within <see cref="MinIntervalSeconds"/> of each other, because TalkBack
    ///   queues announcements and a burst becomes an unintelligible pile.
    ///
    /// The message *keys* live here; the localized text is looked up by the caller, so this stays engine-free and
    /// the Spanish table is checked by the same loc parity tests as everything else.
    /// </summary>
    public static class ScreenReaderRules
    {
        /// <summary>Announce "fuel low" at or below this fraction.</summary>
        public const float LowFuelThreshold = 0.15f;
        /// <summary>…and do not repeat it until fuel climbs back above this fraction.</summary>
        public const float FuelRecoverThreshold = 0.25f;
        /// <summary>Announce engine damage at or below this condition fraction.</summary>
        public const float DamageThreshold = 0.30f;
        /// <summary>Damage is only re-armed once the engine is above this fraction.</summary>
        public const float DamageRecoverThreshold = 0.45f;

        public const double DedupeSeconds = 1.5;
        public const double MinIntervalSeconds = 0.4;

        public const string LowFuelKey = "a11y.announce.fuel_low";
        public const string EngineDamageKey = "a11y.announce.engine_damage";
        public const string ContractCompleteKey = "a11y.announce.contract_complete";
        public const string RelayRestoredKey = "a11y.announce.relay_restored";
        public const string TrialCompleteKey = "a11y.announce.trial_complete";

        /// <summary>Every key this rule can produce, so a coverage test can demand a translation for each.</summary>
        public static readonly string[] AllKeys =
        {
            LowFuelKey, EngineDamageKey, ContractCompleteKey, RelayRestoredKey, TrialCompleteKey,
        };

        /// <summary>
        /// Compares two snapshots and appends the keys that should be spoken now. <paramref name="previous"/> is
        /// updated so the next call compares against this one. Reuses the caller's list: no allocation per poll.
        /// </summary>
        public static void Observe(ref AccessibilitySnapshot previous, AccessibilitySnapshot current,
            List<string> announcements)
        {
            if (announcements == null) return;

            bool fuelArmed = previous.FuelArmed;
            bool damageArmed = previous.DamageArmed;

            // Fuel: fires once on the way down through 0.15, and is only re-armed after climbing past 0.25.
            // Hysteresis, not a threshold, so a tank sloshing on a climb cannot machine-gun the screen reader.
            if (fuelArmed && current.Fuel01 <= LowFuelThreshold)
            {
                announcements.Add(LowFuelKey);
                fuelArmed = false;
            }
            else if (!fuelArmed && current.Fuel01 >= FuelRecoverThreshold)
            {
                fuelArmed = true;
            }

            if (damageArmed && current.EngineCondition01 <= DamageThreshold)
            {
                announcements.Add(EngineDamageKey);
                damageArmed = false;
            }
            else if (!damageArmed && current.EngineCondition01 >= DamageRecoverThreshold)
            {
                damageArmed = true;
            }

            if (current.ContractsCompleted > previous.ContractsCompleted) announcements.Add(ContractCompleteKey);
            if (current.RelaysRestored > previous.RelaysRestored) announcements.Add(RelayRestoredKey);
            if (current.TrialsCompleted > previous.TrialsCompleted) announcements.Add(TrialCompleteKey);

            previous = current;
            previous.FuelArmed = fuelArmed;
            previous.DamageArmed = damageArmed;
        }

        /// <summary>
        /// Localized text for a key, with a plain English fallback if a table is missing it.
        ///
        /// The keys are written as literals here on purpose: the localization linter credits a literal
        /// <c>Loc.Get("…")</c> and cannot see through a constant, so the consts above and these literals are held
        /// together by a test instead (<c>ScreenReaderAnnouncementTests</c>).
        /// </summary>
        public static string Text(string key)
        {
            switch (key)
            {
                case LowFuelKey: return Loc.Get("a11y.announce.fuel_low", "Fuel is low");
                case EngineDamageKey: return Loc.Get("a11y.announce.engine_damage", "Engine damage");
                case ContractCompleteKey: return Loc.Get("a11y.announce.contract_complete", "Contract complete");
                case RelayRestoredKey: return Loc.Get("a11y.announce.relay_restored", "Relay restored");
                case TrialCompleteKey: return Loc.Get("a11y.announce.trial_complete", "Frontier trial complete");
                default: return string.Empty;
            }
        }
    }

    /// <summary>
    /// The dedupe/cooldown gate. Kept separate from the bridge so it can be proven without an engine: feed it a
    /// clock and it answers yes or no.
    /// </summary>
    public sealed class AnnouncementGate
    {
        string _lastMessage = string.Empty;
        double _lastTimeSeconds = double.NegativeInfinity;

        /// <summary>Announcements actually allowed through (tests and the debug overlay read this).</summary>
        public int SpokenCount { get; private set; }

        /// <summary>Announcements dropped as duplicates or too soon after the previous one.</summary>
        public int SuppressedCount { get; private set; }

        /// <summary>
        /// True when this message should reach the bridge now. Empty/whitespace is never announced, the same
        /// message inside <see cref="ScreenReaderRules.DedupeSeconds"/> is dropped, and any message inside
        /// <see cref="ScreenReaderRules.MinIntervalSeconds"/> is dropped.
        /// </summary>
        public bool ShouldSpeak(string message, double nowSeconds)
        {
            if (string.IsNullOrWhiteSpace(message))
            {
                SuppressedCount++;
                return false;
            }

            double since = nowSeconds - _lastTimeSeconds;
            bool sameMessage = string.Equals(message, _lastMessage, System.StringComparison.Ordinal);
            if (sameMessage && since < ScreenReaderRules.DedupeSeconds)
            {
                SuppressedCount++;
                return false;
            }
            if (!sameMessage && since < ScreenReaderRules.MinIntervalSeconds)
            {
                SuppressedCount++;
                return false;
            }

            _lastMessage = message;
            _lastTimeSeconds = nowSeconds;
            SpokenCount++;
            return true;
        }

        public void Reset()
        {
            _lastMessage = string.Empty;
            _lastTimeSeconds = double.NegativeInfinity;
            SpokenCount = 0;
            SuppressedCount = 0;
        }
    }
}

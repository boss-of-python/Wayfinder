using System;
using System.Collections.Generic;

namespace Wayfinder.Campaign
{
    /// <summary>The six first-time moments worth one line of help (Phase F2).</summary>
    public enum OnboardingHint
    {
        FirstDrive = 0,
        MapReveal = 1,
        Drivetrain = 2,
        Winch = 3,
        FuelCamp = 4,
        BankSalvage = 5
    }

    /// <summary>What the world looks like from the hint engine's point of view.</summary>
    public struct OnboardingSignals
    {
        public float MetresDriven;
        public bool HasRevealedMap;
        public bool HasMetLooseGround;
        public bool HasBeenStuck;
        public float FuelFraction;
        public int EscrowedSalvage;
        /// <summary>True for a save that already has completed missions — a veteran needs no tour.</summary>
        public bool IsVeteranSave;
    }

    /// <summary>
    /// The 60-second onboarding flow (Phase F2). Engine-free and deliberately tiny: six hints, each fired
    /// once, each a single line, none of them blocking a control or pausing the game.
    ///
    /// A hint fires the first time the player actually hits the moment it describes — not on a timer, not
    /// in a queue at the start. A save that already knows its way around (completed missions) is treated as
    /// a veteran save and never sees the early hints, which is what stops a returning player being
    /// congratulated for driving forward.
    /// </summary>
    public sealed class OnboardingPromptRules
    {
        /// <summary>Distance that counts as "you are driving now" (§F2).</summary>
        public const float FirstDriveMeters = 40f;
        /// <summary>Fuel below which the camp hint fires (§F2: 45 %).</summary>
        public const float FuelHintFraction = 0.45f;
        /// <summary>Escrowed salvage that makes banking worth a hint.</summary>
        public const int SalvageHintUnits = 25;
        /// <summary>A hint disappears on its own after this long.</summary>
        public const float HintLifetimeSeconds = 6f;

        readonly HashSet<string> _seen = new HashSet<string>(StringComparer.Ordinal);

        /// <summary>Hints already shown, in the save's spelling ("hint.first_drive", …).</summary>
        public IReadOnlyCollection<string> Seen => _seen;

        public static string IdOf(OnboardingHint hint)
        {
            switch (hint)
            {
                case OnboardingHint.FirstDrive: return "hint.first_drive";
                case OnboardingHint.MapReveal: return "hint.map_reveal";
                case OnboardingHint.Drivetrain: return "hint.drivetrain";
                case OnboardingHint.Winch: return "hint.winch";
                case OnboardingHint.FuelCamp: return "hint.fuel_camp";
                default: return "hint.bank_salvage";
            }
        }

        /// <summary>The localization key for a hint's text (mirrors <see cref="IdOf"/>).</summary>
        public static string TextKeyOf(OnboardingHint hint) => IdOf(hint);

        public static OnboardingHint? Parse(string id)
        {
            if (string.IsNullOrEmpty(id)) return null;
            for (int i = 0; i <= (int)OnboardingHint.BankSalvage; i++)
            {
                var hint = (OnboardingHint)i;
                if (string.Equals(IdOf(hint), id, StringComparison.Ordinal)) return hint;
            }
            return null;
        }

        /// <summary>Loads the seen set from the save, ignoring anything this build no longer knows.</summary>
        public void Restore(IEnumerable<string> ids)
        {
            _seen.Clear();
            if (ids == null) return;
            foreach (var id in ids)
                if (Parse(id) != null) _seen.Add(id);
        }

        public bool HasSeen(OnboardingHint hint) => _seen.Contains(IdOf(hint));

        /// <summary>
        /// Fires at most one hint per call, in the order a player would meet them. Returns false when
        /// nothing new is due — which is the steady state for almost every frame of the game.
        /// </summary>
        public bool TryAdvance(in OnboardingSignals signals, out OnboardingHint hint)
        {
            hint = OnboardingHint.FirstDrive;
            // A veteran save has already learned all of this the hard way.
            if (signals.IsVeteranSave) return false;

            if (IsDue(OnboardingHint.FirstDrive, signals.MetresDriven >= FirstDriveMeters)) return Take(OnboardingHint.FirstDrive, out hint);
            if (IsDue(OnboardingHint.MapReveal, signals.HasRevealedMap)) return Take(OnboardingHint.MapReveal, out hint);
            if (IsDue(OnboardingHint.Drivetrain, signals.HasMetLooseGround)) return Take(OnboardingHint.Drivetrain, out hint);
            if (IsDue(OnboardingHint.Winch, signals.HasBeenStuck)) return Take(OnboardingHint.Winch, out hint);
            if (IsDue(OnboardingHint.FuelCamp, signals.FuelFraction > 0f && signals.FuelFraction <= FuelHintFraction))
                return Take(OnboardingHint.FuelCamp, out hint);
            if (IsDue(OnboardingHint.BankSalvage, signals.EscrowedSalvage >= SalvageHintUnits))
                return Take(OnboardingHint.BankSalvage, out hint);
            return false;
        }

        bool IsDue(OnboardingHint hint, bool condition) => condition && !_seen.Contains(IdOf(hint));

        bool Take(OnboardingHint hint, out OnboardingHint taken)
        {
            _seen.Add(IdOf(hint));
            taken = hint;
            return true;
        }
    }
}

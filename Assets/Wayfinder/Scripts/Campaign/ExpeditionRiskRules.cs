using System;

namespace Wayfinder.Campaign
{
    /// <summary>What is riding on the current trip, in Salvage.</summary>
    public struct ExpeditionRiskSummary
    {
        public bool OnExpedition;
        /// <summary>Salvage earned in the field and not yet banked at a hub or camp.</summary>
        public int EscrowedSalvage;
        /// <summary>Sell value of the cargo hold, which is lost if the rig has to be rescued.</summary>
        public int CargoValue;
        /// <summary>Escrow + cargo: everything a failed push would put at risk.</summary>
        public int AtRisk;
        /// <summary>What a rescue would cost: 25 % of the bundle (§12.4), rounded to a whole Salvage.</summary>
        public int RescueLoss;
    }

    /// <summary>
    /// The live "At Risk" haul (Phase F4.1). Engine-free so the arithmetic is tested rather than trusted: the
    /// point of the line is to make the choice between pushing deeper and banking at camp feel concrete, which
    /// only works if the number is honest.
    /// </summary>
    public static class ExpeditionRiskRules
    {
        /// <summary>Rescue loses this share of the unbanked bundle (§12.4).</summary>
        public const float RescueLossFraction = 0.25f;

        public static ExpeditionRiskSummary Evaluate(bool onExpedition, int escrowedSalvage, int cargoValue)
        {
            int escrow = Math.Max(0, escrowedSalvage);
            int cargo = Math.Max(0, cargoValue);
            int atRisk = escrow + cargo;
            return new ExpeditionRiskSummary
            {
                OnExpedition = onExpedition,
                EscrowedSalvage = escrow,
                CargoValue = cargo,
                AtRisk = atRisk,
                RescueLoss = RescueLossFor(atRisk)
            };
        }

        /// <summary>25 % of the bundle, floored — never rounds a loss up into a punishment.</summary>
        public static int RescueLossFor(int atRisk) =>
            atRisk <= 0 ? 0 : (int)Math.Floor(atRisk * RescueLossFraction);

        /// <summary>
        /// Show the HUD line only when there is something to lose and the player is actually in the field:
        /// "At risk: 0 Salvage" sitting on the tarmac is noise, not information.
        /// </summary>
        public static bool ShouldSurface(in ExpeditionRiskSummary summary) =>
            summary.OnExpedition && summary.AtRisk > 0;
    }
}

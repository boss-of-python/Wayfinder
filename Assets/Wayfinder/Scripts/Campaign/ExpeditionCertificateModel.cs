using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// The post-Q20 completion certificate: every number the campaign accumulated, in one localized card that
    /// the finale can show and the Journal can re-open (§2.5, §8.4, §13.1).
    /// <para>
    /// Derived from a save payload, not stored in one: every field here already exists in schema v2, so an old
    /// save that finished the story shows the same certificate it would have earned, and nothing had to be
    /// migrated. The one thing that cannot come from the payload — a trial's par time — is passed in from
    /// content, because par times live in `missions.json`, not in the save.
    /// </para>
    /// </summary>
    public sealed class ExpeditionCertificate
    {
        public bool CampaignCompleted;

        public int SalvageBanked;
        public int AtlasPercent;
        public int RelaysRestored;
        public int RelaysTotal;
        public int RelicsFound;
        public int RelicsTotal;
        public int ContractsCompleted;
        public int TrialsRated;
        public int TrialsGold;
        public int TrialsSilver;
        public int TrialsBronze;
        public int VehiclesOwned;
        public int VehiclesTotal;
        public bool Hardcore;

        public string Title = string.Empty;
        public string Subtitle = string.Empty;
        public string Footer = string.Empty;

        /// <summary>The localized body lines, in the order the card shows them.</summary>
        public string[] Lines = Array.Empty<string>();

        /// <summary>Total medals earned, which is what the footer and the tests care about.</summary>
        public int MedalsEarned => TrialsGold + TrialsSilver + TrialsBronze;

        /// <summary>A plain-text certificate: what the credits scroll and any a11y reader will use.</summary>
        public string ToPlainText(string newline = "\n")
        {
            var sb = new StringBuilder();
            sb.Append(Title).Append(newline);
            if (!string.IsNullOrEmpty(Subtitle)) sb.Append(Subtitle).Append(newline);
            for (int i = 0; i < Lines.Length; i++) sb.Append(Lines[i]).Append(newline);
            if (!string.IsNullOrEmpty(Footer)) sb.Append(Footer);
            return sb.ToString();
        }

        public override string ToString() => ToPlainText(" | ");
    }

    /// <summary>
    /// Builds <see cref="ExpeditionCertificate"/> deterministically from a save payload. No schema migration:
    /// every input is an existing field, and every missing one reads as zero rather than throwing, so a
    /// half-written or older save still produces a (sparse) certificate.
    /// </summary>
    public static class ExpeditionCertificateModel
    {
        /// <summary>Relays in the shipped slice: forest, canyon, city, wetlands, highlands.</summary>
        public const int RelayTarget = 5;

        /// <summary>Relics in `relics.json`: five per biome.</summary>
        public const int RelicTarget = 25;

        /// <summary>Vehicles in `vehicles.json`.</summary>
        public const int VehicleTarget = 4;

        public static ExpeditionCertificate Derive(SavePayload payload,
            IReadOnlyDictionary<string, float> trialParSeconds = null)
        {
            var certificate = new ExpeditionCertificate
            {
                Title = Loc.Get("journal.certificate.title"),
                Subtitle = Loc.Get("journal.certificate.subtitle"),
                Footer = Loc.Get("journal.certificate.footer"),
                RelaysTotal = RelayTarget,
                RelicsTotal = RelicTarget,
                VehiclesTotal = VehicleTarget
            };
            if (payload == null)
            {
                certificate.Lines = BuildLines(certificate);
                return certificate;
            }

            certificate.CampaignCompleted = payload.campaignCompleted;
            certificate.Hardcore = payload.hardcoreMode;
            certificate.SalvageBanked = payload.wallet?.salvage ?? 0;
            certificate.AtlasPercent = AtlasPercentOf(payload.world);
            certificate.RelaysRestored = CountRelays(payload.infrastructureFlags);
            certificate.RelicsFound = CountRelics(payload);
            certificate.ContractsCompleted = payload.completedContractIds?.Count ?? 0;
            certificate.VehiclesOwned = payload.ownedVehicleIds?.Count ?? 0;

            CountMedals(payload.bestTrialTimesSec, trialParSeconds, ref certificate);
            certificate.Lines = BuildLines(certificate);
            return certificate;
        }

        /// <summary>
        /// Atlas mapping percent from the save's own bit grids: revealed cells that the countable mask counts.
        /// An absent or unreadable grid reads as 0 %, never as a full map.
        /// </summary>
        public static int AtlasPercentOf(WorldStateDto world)
        {
            if (world == null) return 0;
            int side = WorldConstants.MapCellsPerSide;
            BitGrid revealed, countable;
            try
            {
                revealed = BitGrid.FromBase64(side, side, world.revealedCellsBase64 ?? string.Empty);
                countable = BitGrid.FromBase64(side, side, world.countableMaskBase64 ?? string.Empty);
            }
            catch (Exception)
            {
                return 0;   // a corrupt grid must not take the title screen down with it
            }
            if (revealed == null || countable == null) return 0;
            int countableCells = countable.CountSet();
            if (countableCells <= 0) return 0;
            int found = revealed.CountSetInMask(countable);
            if (found <= 0) return 0;
            if (found >= countableCells) return 100;
            return (int)Math.Floor((double)found / countableCells * 100.0 + 0.0001);
        }

        /// <summary>Restored relays are infrastructure flags written by <c>ActivateRelay</c>.</summary>
        public static int CountRelays(List<string> infrastructureFlags)
        {
            if (infrastructureFlags == null) return 0;
            int count = 0;
            for (int i = 0; i < infrastructureFlags.Count; i++)
            {
                string flag = infrastructureFlags[i];
                if (!string.IsNullOrEmpty(flag) && flag.StartsWith("relay.", StringComparison.Ordinal)) count++;
            }
            return count;
        }

        /// <summary>Relics live in the world block; the older top-level list is read as a fallback.</summary>
        public static int CountRelics(SavePayload payload)
        {
            int world = payload?.world?.relicIds?.Count ?? 0;
            int legacy = payload?.relicIds?.Count ?? 0;
            return Math.Max(world, legacy);
        }

        /// <summary>
        /// Medals are a function of the saved best time and the trial's par (Phase F4.2), so no new save field is
        /// involved. A trial with no par in the dictionary is left unrated rather than guessed at.
        /// </summary>
        static void CountMedals(List<TrialTimeDto> bestTimes, IReadOnlyDictionary<string, float> pars,
            ref ExpeditionCertificate certificate)
        {
            if (bestTimes == null || pars == null) return;
            for (int i = 0; i < bestTimes.Count; i++)
            {
                var entry = bestTimes[i];
                if (entry == null || string.IsNullOrEmpty(entry.id)) continue;
                if (!pars.TryGetValue(entry.id, out float par) || par <= 0f) continue;
                switch (TrialMedalRules.Evaluate(entry.seconds, par))
                {
                    case TrialMedal.Gold:
                        certificate.TrialsGold++;
                        certificate.TrialsRated++;
                        break;
                    case TrialMedal.Silver:
                        certificate.TrialsSilver++;
                        certificate.TrialsRated++;
                        break;
                    case TrialMedal.Bronze:
                        certificate.TrialsBronze++;
                        certificate.TrialsRated++;
                        break;
                    default:
                        break;   // no medal: the run does not count as rated
                }
            }
        }

        static string[] BuildLines(ExpeditionCertificate c) => new[]
        {
            Loc.Format("journal.certificate.salvage", "Salvage banked: {0}",
                c.SalvageBanked.ToString("N0", CultureInfo.InvariantCulture)),
            Loc.Format("journal.certificate.atlas", "Atlas mapped: {0}%", c.AtlasPercent),
            Loc.Format("journal.certificate.relays", "Relays restored: {0}/{1}", c.RelaysRestored, c.RelaysTotal),
            Loc.Format("journal.certificate.relics", "Relics recovered: {0}/{1}", c.RelicsFound, c.RelicsTotal),
            Loc.Format("journal.certificate.contracts", "Contracts completed: {0}", c.ContractsCompleted),
            Loc.Format("journal.certificate.medals", "Trial medals: {0} gold · {1} silver · {2} bronze",
                c.TrialsGold, c.TrialsSilver, c.TrialsBronze),
            Loc.Format("journal.certificate.vehicles", "Vehicles owned: {0}/{1}", c.VehiclesOwned, c.VehiclesTotal),
            c.Hardcore ? Loc.Get("journal.certificate.hardcore") : Loc.Get("journal.certificate.standard")
        };

        /// <summary>The Journal shows the entry only once the last mission is in (§2.5); before that it explains itself.</summary>
        public static string JournalLine(bool campaignCompleted) => campaignCompleted
            ? Loc.Get("journal.certificate.open")
            : Loc.Get("journal.certificate.locked");
    }
}

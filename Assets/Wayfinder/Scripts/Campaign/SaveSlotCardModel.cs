using System;
using System.Globalization;
using Wayfinder.Core;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// What the title screen knows about one save slot, as plain values so this stays engine-free and pure
    /// (KI-nothing: it must be unit-testable without a session, a scene or a save file).
    /// </summary>
    public struct SaveSlotCardInput
    {
        /// <summary>Zero-based slot index; the card shows index + 1.</summary>
        public int SlotIndex;

        /// <summary>False for an empty slot: every other field is then ignored.</summary>
        public bool HasSave;

        /// <summary>Vehicle id from the save's <c>activeVehicleId</c> (<c>vehicle.scout.s1</c>, …).</summary>
        public string VehicleId;

        /// <summary>Garage id of the hub the save belongs to (<c>garage.canyon</c>, …).</summary>
        public string HubId;

        /// <summary>True when the save is mid-expedition rather than parked at a hub.</summary>
        public bool ExpeditionActive;

        /// <summary>Atlas mapping percent, 0–100 (already computed by the caller from the save's bit grids).</summary>
        public int AtlasPercent;

        public int RelaysRestored;
        public int RelaysTotal;

        /// <summary>
        /// Time shown as playtime. The only time a save carries is <c>expedition.elapsedSimulationSeconds</c>,
        /// which restarts when a new expedition departs — there is no lifetime counter in the schema, and this
        /// model does not invent one.
        /// </summary>
        public float PlaytimeSeconds;

        public bool Hardcore;

        /// <summary>ISO-8601 UTC stamp from the save envelope; formatted for display only.</summary>
        public string SavedAtUtc;
    }

    /// <summary>One title-screen slot card, already localized and ready to be dropped into labels.</summary>
    public sealed class SaveSlotCard
    {
        public int SlotIndex;

        /// <summary>"Slot 2" — the card's heading.</summary>
        public string Heading = string.Empty;

        /// <summary>"Continue" for an occupied slot, "New game" for an empty one.</summary>
        public string Action = string.Empty;

        /// <summary>Vehicle · biome, e.g. "Scout S1 · Canyon".</summary>
        public string ProfileLine = string.Empty;

        /// <summary>"Atlas 62% · Relays 3/5", or "Never played" for an empty slot.</summary>
        public string ProgressLine = string.Empty;

        /// <summary>"Playtime 12h 34m", or the empty-slot placeholder.</summary>
        public string PlaytimeLine = string.Empty;

        /// <summary>"[Hardcore]" or empty; never null so a label can be assigned unconditionally.</summary>
        public string Badge = string.Empty;

        /// <summary>The armed two-tap delete prompt, or empty when this card is not armed.</summary>
        public string DeletePrompt = string.Empty;

        public bool HasSave;
        public bool Hardcore;
        public int Revision;
        public string SavedAtUtc = string.Empty;

        /// <summary>Every visible line, in display order, for a plain-text view (tests, journal, a11y).</summary>
        public string[] Lines() => new[]
        {
            Heading, ProfileLine, ProgressLine, PlaytimeLine, Badge, Action
        };
    }

    /// <summary>
    /// The title screen's slot summary (§13.1, §1.4): slots show enough that a player can tell two saves apart
    /// without loading either. Pure and localized — feed it <see cref="SlotSummary"/> values from
    /// <c>CampaignSession.PeekSlot</c> and it produces every string the card needs.
    /// </summary>
    public static class SaveSlotCardModel
    {
        /// <summary>Shown for a slot nobody has played (the literal is used at the call site, so the linter sees it).</summary>
        public const string EmptyPlaceholderKey = "title.slot.never";

        /// <summary>Garage ids are <c>garage.&lt;biome&gt;</c>; this strips the prefix for the biome label.</summary>
        public const string GaragePrefix = "garage.";

        public static SaveSlotCard Build(in SaveSlotCardInput input, bool deleteArmed = false)
        {
            var card = new SaveSlotCard
            {
                SlotIndex = input.SlotIndex,
                HasSave = input.HasSave,
                Hardcore = input.HasSave && input.Hardcore,
                SavedAtUtc = input.SavedAtUtc ?? string.Empty
            };

            string slot = (input.SlotIndex + 1).ToString(CultureInfo.InvariantCulture);
            card.Heading = Loc.Format("title.slot", "Slot {0}", slot);
            if (!input.HasSave)
            {
                card.Action = Loc.Get("title.new_game");
                card.ProfileLine = Loc.Get("title.empty_slot");
                card.ProgressLine = Loc.Get("title.slot.never", "Never played");
                card.PlaytimeLine = string.Empty;
                card.Badge = string.Empty;
                if (deleteArmed) card.DeletePrompt = Loc.Format("title.slot.delete_armed", "Tap again to delete slot {0}", slot);
                return card;
            }

            card.Action = Loc.Get("title.continue");
            card.Badge = input.Hardcore ? Loc.Get("title.slot.hardcore") : string.Empty;
            card.ProfileLine = Loc.Format("title.slot.vehicle_biome", "{0} · {1}",
                VehicleName(input.VehicleId), BiomeName(input.HubId));
            card.ProgressLine = Loc.Format("title.slot.atlas", "Atlas {0}%", ClampPercent(input.AtlasPercent)) + " · " +
                                Loc.Format("title.slot.relays", "Relays {0}/{1}",
                                    Math.Max(0, input.RelaysRestored), Math.Max(0, input.RelaysTotal));
            card.PlaytimeLine = Loc.Format("title.slot.playtime", "Playtime {0}h {1}m",
                Hours(input.PlaytimeSeconds), Minutes(input.PlaytimeSeconds));
            if (deleteArmed)
                card.DeletePrompt = Loc.Format("title.slot.delete_armed", "Tap again to delete slot {0}", slot);
            return card;
        }

        /// <summary>The card for a slot, straight from the title screen's peek (§13.1).</summary>
        public static SaveSlotCard FromSummary(SlotSummary summary, bool deleteArmed = false)
        {
            if (summary == null) return Build(new SaveSlotCardInput { SlotIndex = 0 }, deleteArmed);
            return Build(new SaveSlotCardInput
            {
                SlotIndex = summary.Slot.Index,
                HasSave = summary.HasSave,
                VehicleId = summary.ActiveVehicleId,
                HubId = summary.HubId,
                ExpeditionActive = summary.ExpeditionActive,
                AtlasPercent = summary.AtlasPercent,
                RelaysRestored = summary.RelaysRestored,
                RelaysTotal = summary.RelaysTotal > 0 ? summary.RelaysTotal : ExpeditionCertificateModel.RelayTarget,
                PlaytimeSeconds = summary.PlaytimeSeconds,
                Hardcore = summary.Hardcore,
                SavedAtUtc = summary.SavedAtUtc
            }, deleteArmed);
        }

        /// <summary>"12h 34m" → whole hours and the minutes left over; a negative or NaN time reads as 0h 0m.</summary>
        public static string FormatPlaytime(float seconds)
        {
            int h = Hours(seconds);
            int m = Minutes(seconds);
            return Loc.Format("title.slot.playtime", "Playtime {0}h {1}m", h, m);
        }

        public static int Hours(float seconds) => WholeMinutes(seconds) / 60;

        public static int Minutes(float seconds) => WholeMinutes(seconds) % 60;

        static int WholeMinutes(float seconds)
        {
            if (float.IsNaN(seconds) || float.IsInfinity(seconds) || seconds <= 0f) return 0;
            double total = Math.Floor(seconds / 60.0);
            return total > int.MaxValue ? int.MaxValue : (int)total;
        }

        static int ClampPercent(int percent) => percent < 0 ? 0 : (percent > 100 ? 100 : percent);

        /// <summary>
        /// The localized vehicle name. Unknown ids fall back to the id's last segment so a save written by a
        /// newer build still reads as something ("s9" rather than "vehicle.foo.s9").
        /// </summary>
        public static string VehicleName(string vehicleId)
        {
            // The four shipped vehicles are named with literals so the localization linter can see the keys
            // (Tools/Validation/validate_content.py fails on a key no code requests).
            switch (vehicleId)
            {
                case "vehicle.scout.s1": return Loc.Get("vehicle.scout.s1.name", "Scout S1");
                case "vehicle.mule.m2": return Loc.Get("vehicle.mule.m2.name", "Mule M2");
                case "vehicle.lynx.l3": return Loc.Get("vehicle.lynx.l3.name", "Lynx L3");
                case "vehicle.atlas.a4": return Loc.Get("vehicle.atlas.a4.name", "Atlas A4");
            }
            if (string.IsNullOrEmpty(vehicleId)) return Loc.Get("title.slot.unknown_vehicle", "Unknown vehicle");
            // A save written by a newer build: read as the id's last segment rather than the whole dotted id.
            int dot = vehicleId.LastIndexOf('.');
            return dot >= 0 && dot + 1 < vehicleId.Length ? vehicleId.Substring(dot + 1) : vehicleId;
        }

        /// <summary>
        /// The biome a hub sits in. Most garage ids are <c>garage.&lt;biome&gt;</c>, but the home garage is
        /// <c>garage.home</c> and sits in the forest (`garages.json`), so that one is mapped explicitly. The
        /// biome labels already exist (<c>journal.biome.*</c>), so the card needs no second content file.
        /// </summary>
        public static string BiomeName(string hubId)
        {
            if (string.IsNullOrEmpty(hubId)) return Loc.Get("title.slot.unknown_place", "Unknown place");
            string token = hubId.StartsWith(GaragePrefix, StringComparison.Ordinal)
                ? hubId.Substring(GaragePrefix.Length)
                : hubId;
            if (string.Equals(token, "home", StringComparison.Ordinal)) token = "forest";
            string name = Loc.Get("journal.biome." + token, string.Empty);
            return string.IsNullOrEmpty(name) ? token : name;
        }
    }
}

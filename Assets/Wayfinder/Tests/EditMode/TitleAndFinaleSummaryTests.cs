using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// PR 3 of the final build: the two summary surfaces the player reads at the very start and the very end —
    /// the title screen's save-slot cards (with their two-tap delete guard) and the post-Q20 expedition
    /// certificate — plus the Atlas percentage both of them quote.
    /// <para>
    /// Everything here is derived from save fields that already exist, so these tests double as the proof that
    /// no schema migration was needed: a payload captured from a live session is enough to produce both cards.
    /// </para>
    /// </summary>
    public class TitleAndFinaleSummaryTests
    {
        string _root;
        LocalizationTable _previousTable;
        string _previousLanguage;

        [SetUp]
        public void SetUp()
        {
            _root = NewTempRoot();
            _previousTable = Loc.Table;
            _previousLanguage = Loc.Language;
            UseLanguage("en");
        }

        [TearDown]
        public void TearDown()
        {
            Loc.Use(_previousTable, _previousLanguage);
            DeleteRoot(_root);
        }

        // ------------------------------------------------------------------ helpers

        static void UseLanguage(string code) =>
            Loc.Load(File.ReadAllText(Path.Combine(ContentDir, "loc_" + code + ".json")), code);

        static SaveSlotCardInput Occupied(int slot = 1) => new SaveSlotCardInput
        {
            SlotIndex = slot,
            HasSave = true,
            VehicleId = "vehicle.lynx.l3",
            HubId = "garage.canyon",
            ExpeditionActive = false,
            AtlasPercent = 62,
            RelaysRestored = 3,
            RelaysTotal = 5,
            PlaytimeSeconds = 12f * 3600f + 34f * 60f,
            Hardcore = false,
            SavedAtUtc = "2026-12-31T15:28:52Z"
        };

        SavePayload CompletedPayload()
        {
            var saves = new SaveService(_root);
            var session = NewGame(saves);
            var payload = session.CaptureSnapshot();
            payload.campaignCompleted = true;
            payload.wallet.salvage = 12345;
            payload.infrastructureFlags.Add("relay.forest");
            payload.infrastructureFlags.Add("relay.canyon");
            payload.infrastructureFlags.Add("relay.city");
            payload.ownedVehicleIds.Add("vehicle.mule.m2");
            payload.ownedVehicleIds.Add("vehicle.lynx.l3");
            payload.completedContractIds.AddRange(new[] { "contract.a", "contract.b", "contract.c", "contract.d" });
            payload.world.relicIds.AddRange(new[] { "relic.1", "relic.2", "relic.3", "relic.4", "relic.5", "relic.6", "relic.7" });

            var side = WorldConstants.MapCellsPerSide;
            var revealed = new BitGrid(side, side);
            var countable = new BitGrid(side, side);
            for (int z = 0; z < side; z++)
            {
                for (int x = 0; x < side; x++)
                {
                    bool half = x < side / 2;
                    countable.Set(x, z, true);
                    revealed.Set(x, z, half);
                }
            }
            payload.world.countableMaskBase64 = countable.ToBase64();
            payload.world.revealedCellsBase64 = revealed.ToBase64();

            payload.bestTrialTimesSec.Add(new TrialTimeDto { id = "trial.gold", seconds = 80f });
            payload.bestTrialTimesSec.Add(new TrialTimeDto { id = "trial.silver", seconds = 98f });
            payload.bestTrialTimesSec.Add(new TrialTimeDto { id = "trial.bronze", seconds = 140f });
            payload.bestTrialTimesSec.Add(new TrialTimeDto { id = "trial.unrated", seconds = 90f });
            return payload;
        }

        static readonly Dictionary<string, float> Pars = new Dictionary<string, float>
        {
            { "trial.gold", 100f },
            { "trial.silver", 100f },
            { "trial.bronze", 100f }
        };

        // ------------------------------------------------------------------ Part A: the slot card

        [Test]
        public void AnOccupiedSlotNamesTheVehicleTheBiomeTheAtlasAndTheRelays()
        {
            var card = SaveSlotCardModel.Build(Occupied());

            Assert.AreEqual("Slot 2", card.Heading);
            Assert.AreEqual("Continue", card.Action);
            StringAssert.Contains("Lynx L3", card.ProfileLine);
            StringAssert.Contains("Canyon", card.ProfileLine,
                "a garage id names its biome, so the card needs no second content file");
            Assert.AreEqual("Atlas 62% · Relays 3/5", card.ProgressLine);
            Assert.AreEqual("Playtime 12h 34m", card.PlaytimeLine);
            Assert.IsTrue(card.HasSave);
            StringAssert.DoesNotContain("[", card.Badge == null ? string.Empty : card.Badge,
                "a standard save shows no hardcore badge");
        }

        [Test]
        public void TheSameCardReadsInSpanish()
        {
            UseLanguage("es");
            var card = SaveSlotCardModel.Build(Occupied());

            StringAssert.Contains("Cañón", card.ProfileLine, "the biome label is translated too");
            Assert.AreEqual("Atlas 62% · Repetidores 3/5", card.ProgressLine);
            Assert.AreEqual("Tiempo de juego 12h 34m", card.PlaytimeLine);
            Assert.AreEqual("Continuar", card.Action);
            Assert.AreEqual("Ranura 2", card.Heading);
        }

        [Test]
        public void TheHardcoreBadgeAppearsOnlyForAHardcoreSave()
        {
            var standard = SaveSlotCardModel.Build(Occupied());
            var input = Occupied();
            input.Hardcore = true;
            var hardcore = SaveSlotCardModel.Build(input);

            Assert.AreEqual(string.Empty, standard.Badge);
            Assert.AreEqual("[Hardcore]", hardcore.Badge);
            CollectionAssert.Contains(hardcore.Lines(), "[Hardcore]");
            Assert.IsTrue(hardcore.Hardcore);
        }

        [Test]
        public void AnEmptySlotInvitesANewGameAndShowsNothingElse()
        {
            var card = SaveSlotCardModel.Build(new SaveSlotCardInput { SlotIndex = 2, HasSave = false });

            Assert.AreEqual("Slot 3", card.Heading);
            Assert.AreEqual("New game", card.Action);
            Assert.AreEqual("Empty slot", card.ProfileLine);
            Assert.AreEqual("Never played", card.ProgressLine);
            Assert.AreEqual(string.Empty, card.PlaytimeLine);
            Assert.AreEqual(string.Empty, card.Badge);
            Assert.IsFalse(card.HasSave);
        }

        [Test]
        public void PlaytimeRoundsDownAndNeverShowsJunk()
        {
            Assert.AreEqual("Playtime 0h 0m", SaveSlotCardModel.FormatPlaytime(0f));
            Assert.AreEqual("Playtime 0h 0m", SaveSlotCardModel.FormatPlaytime(59.9f));
            Assert.AreEqual("Playtime 0h 1m", SaveSlotCardModel.FormatPlaytime(60f));
            Assert.AreEqual("Playtime 1h 1m", SaveSlotCardModel.FormatPlaytime(3661f));
            Assert.AreEqual("Playtime 0h 0m", SaveSlotCardModel.FormatPlaytime(-500f));
            Assert.AreEqual("Playtime 0h 0m", SaveSlotCardModel.FormatPlaytime(float.NaN));
            Assert.AreEqual("Playtime 0h 0m", SaveSlotCardModel.FormatPlaytime(float.PositiveInfinity));
            Assert.AreEqual(23, SaveSlotCardModel.Hours(23.9f * 3600f));
            Assert.AreEqual(54, SaveSlotCardModel.Minutes(23.9f * 3600f));
        }

        [Test]
        public void AnUnknownVehicleOrHubStillReadsAsSomething()
        {
            var input = Occupied();
            input.VehicleId = "vehicle.hauler.s9";
            input.HubId = "garage.orbital";
            var card = SaveSlotCardModel.Build(input);

            StringAssert.Contains("s9", card.ProfileLine);
            StringAssert.Contains("orbital", card.ProfileLine);

            input.VehicleId = null;
            input.HubId = null;
            var bare = SaveSlotCardModel.Build(input);
            StringAssert.Contains("Unknown vehicle", bare.ProfileLine);
            StringAssert.Contains("Unknown place", bare.ProfileLine);
        }

        [Test]
        public void TheCardComesStraightFromATitleScreenPeek()
        {
            var saves = new SaveService(_root);
            var session = NewGame(saves, slot: 1);
            session.Depart();       // the expedition clock only runs while an expedition is active
            var pose = session.Expedition.Pose;
            DriveTo(session, pose.Position.X + 900f, pose.Position.Z, deltaSeconds: 600f);
            Assert.IsNotNull(session.OnSuspend(), "driving must have dirtied the save");

            // the peek reads the file, so the ten minutes have to reach the disk

            var summary = CampaignSession.PeekSlot(saves, new SaveSlotId(1));
            var card = SaveSlotCardModel.FromSummary(summary);

            Assert.IsTrue(summary.HasSave);
            Assert.IsTrue(card.HasSave);
            Assert.AreEqual("Slot 2", card.Heading);
            Assert.AreEqual(summary.ActiveVehicleId, "vehicle.scout.s1");
            StringAssert.Contains("Forest", card.ProfileLine);
            Assert.AreEqual(ExpeditionCertificateModel.RelayTarget, summary.RelaysTotal);
            StringAssert.Contains("Playtime 0h 10m", card.PlaytimeLine,
                "the saved expedition clock is the only time a save carries");
        }

        [Test]
        public void APeekOfAnEmptySlotProducesAnEmptyCard()
        {
            var saves = new SaveService(_root);
            var summary = CampaignSession.PeekSlot(saves, new SaveSlotId(0));
            var card = SaveSlotCardModel.FromSummary(summary);

            Assert.IsFalse(card.HasSave);
            Assert.AreEqual("New game", card.Action);
        }

        // ------------------------------------------------------------------ Part A: the delete guard

        [Test]
        public void OneTapNeverDeletesASlot()
        {
            var guard = new SlotDeleteGuard();
            var decision = guard.Tap(1);

            Assert.IsFalse(decision.Delete, "a single tap must never destroy a campaign");
            Assert.IsTrue(decision.Armed);
            Assert.IsTrue(guard.IsArmedFor(1));
            Assert.AreEqual(1, guard.PendingSlot);
            Assert.AreEqual(SlotDeleteGuard.DefaultTimeoutSeconds, guard.SecondsRemaining, 0.001f);
        }

        [Test]
        public void TheSecondTapDeletesTheArmedSlotAndNothingElse()
        {
            var guard = new SlotDeleteGuard();
            guard.Tap(2);
            var confirmed = guard.Tap(2);

            Assert.IsTrue(confirmed.Delete);
            Assert.AreEqual(2, confirmed.Slot);
            Assert.IsFalse(guard.IsArmed, "confirming consumes the arm");
        }

        [Test]
        public void TappingADifferentSlotMovesTheArmInsteadOfDeleting()
        {
            var guard = new SlotDeleteGuard();
            guard.Tap(0);
            var decision = guard.Tap(2);

            Assert.IsFalse(decision.Delete, "the tap armed slot 2, it did not confirm slot 0");
            Assert.IsTrue(guard.IsArmedFor(2));
            Assert.IsFalse(guard.IsArmedFor(0));

            var confirm = guard.Tap(2);
            Assert.IsTrue(confirm.Delete);
            Assert.AreEqual(2, confirm.Slot);
        }

        [Test]
        public void ATapOutsideAnySlotDisarms()
        {
            var guard = new SlotDeleteGuard();
            guard.Tap(1);
            var decision = guard.Tap(-1);

            Assert.IsFalse(decision.Delete);
            Assert.IsFalse(guard.IsArmed);
            Assert.IsTrue(decision.Changed, "the card must repaint without its confirmation");
        }

        [Test]
        public void CancelDisarmsAndAnIdleGuardReportsNothing()
        {
            var guard = new SlotDeleteGuard();
            Assert.AreEqual(SlotDeleteDecision.None.Delete, guard.Cancel().Delete);
            Assert.IsFalse(guard.Cancel().Changed, "cancelling an idle guard changes nothing");

            guard.Tap(0);
            Assert.IsTrue(guard.CancelExplicit().Changed);
            Assert.IsFalse(guard.IsArmed);
        }

        [Test]
        public void WaitingOutTheArmExpiresIt()
        {
            var guard = new SlotDeleteGuard(timeoutSeconds: 4f);
            guard.Tap(1);

            Assert.IsFalse(guard.Tick(1.5f).Delete, "ticking never deletes");
            Assert.IsFalse(guard.Tick(1.5f).Delete);
            Assert.IsTrue(guard.IsArmed, "3 s in, the arm still stands");
            var expired = guard.Tick(1.5f);
            Assert.IsTrue(expired.Changed, "an expired arm must repaint the confirmation away");
            Assert.IsFalse(expired.Delete);
            Assert.IsFalse(guard.IsArmed);

            Assert.IsFalse(guard.Tick(1f).Changed, "an idle guard ignores time");
        }

        [Test]
        public void TickIgnoresJunkDeltas()
        {
            var guard = new SlotDeleteGuard();
            guard.Tap(0);
            guard.Tick(float.NaN);
            guard.Tick(float.PositiveInfinity);
            guard.Tick(-1f);
            guard.Tick(0f);
            Assert.IsTrue(guard.IsArmed);
            Assert.AreEqual(4f, guard.SecondsRemaining, 0.001f);
        }

        [Test]
        public void AnArmedCardShowsTheLocalizedConfirmation()
        {
            var card = SaveSlotCardModel.Build(Occupied(2), deleteArmed: true);
            Assert.AreEqual("Tap again to delete slot 3", card.DeletePrompt);

            UseLanguage("es");
            var spanish = SaveSlotCardModel.Build(Occupied(2), deleteArmed: true);
            Assert.AreEqual("Toca otra vez para borrar la ranura 3", spanish.DeletePrompt);

            var unarmed = SaveSlotCardModel.Build(Occupied(2));
            Assert.AreEqual(string.Empty, unarmed.DeletePrompt);
        }

        // ------------------------------------------------------------------ Part B: the certificate

        [Test]
        public void ACompletedCampaignDerivesEveryNumberOnTheCertificate()
        {
            var certificate = ExpeditionCertificateModel.Derive(CompletedPayload(), Pars);
            var text = certificate.ToPlainText();

            Assert.IsTrue(certificate.CampaignCompleted);
            Assert.AreEqual(12345, certificate.SalvageBanked);
            Assert.AreEqual(50, certificate.AtlasPercent, "half the countable grid is revealed");
            Assert.AreEqual(3, certificate.RelaysRestored);
            Assert.AreEqual(5, certificate.RelaysTotal);
            Assert.AreEqual(7, certificate.RelicsFound);
            Assert.AreEqual(25, certificate.RelicsTotal);
            Assert.AreEqual(4, certificate.ContractsCompleted);
            Assert.AreEqual(1, certificate.TrialsGold);
            Assert.AreEqual(1, certificate.TrialsSilver);
            Assert.AreEqual(1, certificate.TrialsBronze);
            Assert.AreEqual(3, certificate.MedalsEarned, "a trial with no par in content stays unrated");
            Assert.AreEqual(3, certificate.VehiclesOwned);
            Assert.AreEqual(4, certificate.VehiclesTotal);
            Assert.IsFalse(certificate.Hardcore);

            StringAssert.Contains("Expedition certificate", text);
            StringAssert.Contains("Salvage banked: 12,345", text);
            StringAssert.Contains("Atlas mapped: 50%", text);
            StringAssert.Contains("Relays restored: 3/5", text);
            StringAssert.Contains("Relics recovered: 7/25", text);
            StringAssert.Contains("Contracts completed: 4", text);
            StringAssert.Contains("Trial medals: 1 gold · 1 silver · 1 bronze", text);
            StringAssert.Contains("Vehicles owned: 3/4", text);
            StringAssert.Contains("Hardcore mode: off", text);
            Assert.AreEqual(8, certificate.Lines.Length);
        }

        [Test]
        public void TheCertificateReadsInSpanish()
        {
            var payload = CompletedPayload();
            UseLanguage("es");            // the session load above re-activates the English table
            var text = ExpeditionCertificateModel.Derive(payload, Pars).ToPlainText();

            StringAssert.Contains("Certificado de expedición", text);
            StringAssert.Contains("Chatarra guardada: 12,345", text,
                "numbers are formatted with the invariant culture so a device locale cannot change a save's numbers");
            StringAssert.Contains("Repetidores restaurados: 3/5", text);
            StringAssert.Contains("Medallas de prueba: 1 oro · 1 plata · 1 bronce", text);
        }

        [Test]
        public void AHardcoreRunSaysSoOnTheCertificate()
        {
            var payload = CompletedPayload();
            payload.hardcoreMode = true;
            var certificate = ExpeditionCertificateModel.Derive(payload, Pars);

            Assert.IsTrue(certificate.Hardcore);
            StringAssert.Contains("Hardcore mode: completed", certificate.ToPlainText());
        }

        [Test]
        public void APartialSaveStillProducesAFormattedCertificate()
        {
            var payload = CompletedPayload();
            payload.campaignCompleted = false;
            payload.wallet.salvage = 0;
            payload.world.revealedCellsBase64 = string.Empty;
            payload.bestTrialTimesSec.Clear();
            payload.completedContractIds.Clear();

            var certificate = ExpeditionCertificateModel.Derive(payload, Pars);

            Assert.IsFalse(certificate.CampaignCompleted);
            Assert.AreEqual(0, certificate.AtlasPercent, "no revealed grid is 0 %, never a full map");
            Assert.AreEqual(0, certificate.MedalsEarned);
            StringAssert.Contains("Trial medals: 0 gold · 0 silver · 0 bronze", certificate.ToPlainText());
            Assert.AreEqual(8, certificate.Lines.Length, "every line is present even when it reads zero");
        }

        [Test]
        public void ANullPayloadOrAGarbageGridCannotThrow()
        {
            var empty = ExpeditionCertificateModel.Derive(null, null);
            Assert.AreEqual(8, empty.Lines.Length);
            Assert.AreEqual(0, empty.AtlasPercent);

            var payload = CompletedPayload();
            payload.world.revealedCellsBase64 = "not base64 at all ~~~";
            payload.world.countableMaskBase64 = "also not base64";
            var certificate = ExpeditionCertificateModel.Derive(payload, null);
            Assert.AreEqual(0, certificate.AtlasPercent);
            Assert.AreEqual(0, certificate.MedalsEarned);
        }

        [Test]
        public void AtlasPercentIsRevealedIntersectCountable()
        {
            const int side = WorldConstants.MapCellsPerSide;
            var world = new WorldStateDto
            {
                revealedCellsBase64 = new BitGrid(side, side).ToBase64(),
                countableMaskBase64 = new BitGrid(side, side).ToBase64()
            };
            Assert.AreEqual(0, ExpeditionCertificateModel.AtlasPercentOf(world), "nothing revealed is 0 %");
            Assert.AreEqual(0, ExpeditionCertificateModel.AtlasPercentOf(new WorldStateDto()),
                "an untouched save has no countable mask, so it cannot be 100 %");

            var revealed = new BitGrid(side, side);
            var countable = new BitGrid(side, side);
            revealed.Set(0, 0, true);
            revealed.Set(1, 0, true);            // revealed but not countable: must not count
            countable.Set(0, 0, true);
            countable.Set(5, 5, true);
            countable.Set(6, 5, true);
            countable.Set(7, 5, true);
            world.revealedCellsBase64 = revealed.ToBase64();
            world.countableMaskBase64 = countable.ToBase64();
            Assert.AreEqual(25, ExpeditionCertificateModel.AtlasPercentOf(world), 1);

            // Revealing everything countable is exactly 100 %, not 99 % from a rounding floor.
            revealed = countable.Clone();
            world.revealedCellsBase64 = revealed.ToBase64();
            Assert.AreEqual(100, ExpeditionCertificateModel.AtlasPercentOf(world));
        }

        [Test]
        public void TheJournalOffersTheCertificateOnlyAfterTheLastMission()
        {
            Assert.AreEqual("The certificate is written when the last mission is done.",
                ExpeditionCertificateModel.JournalLine(false));
            Assert.AreEqual("View the expedition certificate", ExpeditionCertificateModel.JournalLine(true));
        }
    }
}

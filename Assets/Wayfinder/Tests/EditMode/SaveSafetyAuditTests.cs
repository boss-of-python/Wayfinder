using System;
using System.Collections.Generic;
using System.IO;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;

namespace Wayfinder.Tests
{
    /// <summary>
    /// The save-safety audit (DEF-AUDIT 1, 2, 9, 19). Each test reproduces the concrete data-loss path the audit
    /// described and asserts the hardened behaviour: an unreadable save is never deleted by a "New game" tap, a
    /// newer-schema file anywhere in the slot opens read-only recovery instead of being rotated away, rotation never
    /// promotes a corrupt file into the backup chain, and a failed settings write reports rather than throws.
    /// </summary>
    public class SaveSafetyAuditTests
    {
        string _root;

        [SetUp]
        public void SetUp()
        {
            _root = Path.Combine(Path.GetTempPath(), "wayfinder-savesafety-" + Guid.NewGuid().ToString("N"));
            Directory.CreateDirectory(_root);
        }

        [TearDown]
        public void TearDown()
        {
            CampaignTestKit.DeleteRoot(_root);
        }

        static readonly SaveSlotId Slot0 = new SaveSlotId(0);

        string SlotDir => Path.Combine(_root, Slot0.FileName);
        string Current => Path.Combine(SlotDir, SaveService.CurrentFileName);
        string Backup1 => Path.Combine(SlotDir, SaveService.Backup1FileName);

        static SavePayload Payload(int salvage = 100) => new SavePayload
        {
            wallet = new WalletDto { salvage = salvage },
            completedMissionIds = new List<string> { "mission.Q01" }
        };

        /// <summary>Rewrites the on-disk schema version so the file reads as one written by a newer build.</summary>
        void MakeNewerSchema(string path)
        {
            string text = File.ReadAllText(path);
            string from = $"\"schemaVersion\": {SaveService.CurrentSchemaVersion}";
            Assert.IsTrue(text.Contains(from), "the fixture really targeted the version field");
            File.WriteAllText(path, text.Replace(from, $"\"schemaVersion\": {SaveService.CurrentSchemaVersion + 1}"));
        }

        /// <summary>Copies current.json over backup1.json so a slot has two generations without a second save.</summary>
        void SeedBackupFromCurrent()
        {
            Directory.CreateDirectory(SlotDir);
            File.Copy(Current, Backup1, overwrite: true);
        }

        // ------------------------------------------------------------------ DEF-AUDIT 1: New game must not delete

        [Test]
        public void NewGame_InASlotHoldingAnUnreadableSave_AsksFirstAndDeletesNothing()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(777), 4).Success);
            SeedBackupFromCurrent();          // a good backup exists…
            File.WriteAllText(Backup1, "{\"mission\": \"half-written\"");  // …and it is unreadable too
            File.WriteAllText(Current, "{ this is not a save");
            string before = File.ReadAllText(Current);

            // Nothing in this slot loads, so it peeks as "no save" — but it is emphatically not empty.
            var peek = CampaignSession.PeekSlot(saves, Slot0);
            Assert.AreEqual(LoadResultStatus.NoSave, peek.Status, peek.Detail);
            Assert.IsFalse(peek.HasSave, "nothing loads");
            Assert.IsTrue(peek.Occupied, "but the slot still holds files, so the title screen must confirm");

            var refused = CampaignSession.StartNew(saves, CampaignTestKit.Content, Slot0);
            Assert.AreEqual(CampaignOpenStatus.SlotOccupied, refused.Status, refused.Detail);
            Assert.AreEqual(before, File.ReadAllText(Current), "the unreadable file is byte-identical afterwards");
            Assert.IsTrue(File.Exists(Backup1), "and no backup was swept away either");
        }

        [Test]
        public void NewGame_InASlotHoldingANewerSchemaSave_IsReadOnlyForever()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(900), 3).Success);
            MakeNewerSchema(Current);
            string before = File.ReadAllText(Current);
            Assert.IsTrue(saves.SlotHasNewerSchema(Slot0));

            // Even with the overwrite confirmation granted, a newer build's save stays.
            var refused = CampaignSession.StartNew(saves, CampaignTestKit.Content, Slot0, confirmedOverwrite: true);
            Assert.AreEqual(CampaignOpenStatus.SchemaTooNew, refused.Status, refused.Detail);
            Assert.AreEqual(before, File.ReadAllText(Current), "the newer file was not replaced");
        }

        [Test]
        public void NewGame_OnAnEmptySlot_NeedsNoConfirmation()
        {
            var result = CampaignSession.StartNew(new SaveService(_root), CampaignTestKit.Content, Slot0);
            Assert.AreEqual(CampaignOpenStatus.NewGameSaved, result.Status, result.Detail);
            Assert.IsTrue(CampaignSession.PeekSlot(new SaveService(_root), Slot0).Occupied,
                "and the slot reads as occupied from then on");
        }

        [Test]
        public void NewGame_WithConfirmation_StillReplacesAnOrdinarySave()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(900), 9).Success);
            var result = CampaignSession.StartNew(saves, CampaignTestKit.Content, Slot0, confirmedOverwrite: true);
            Assert.AreEqual(CampaignOpenStatus.NewGameSaved, result.Status, result.Detail);
            Assert.AreEqual(1, result.Session.Revision, "a confirmed overwrite starts a fresh revision history");
        }

        // ------------------------------------------------------------------ DEF-AUDIT 2: newer schema wins the load

        [Test]
        public void LoadBestValid_ANewerSchemaFileAnywhere_StopsTheLoadInsteadOfLoadingAnOlderBackup()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(120), 2).Success);
            SeedBackupFromCurrent();          // backup1 is a good, older, *current-schema* file
            MakeNewerSchema(Current);         // …and current.json was written by a newer build

            var (status, envelope, detail) = saves.LoadBestValid(Slot0);
            Assert.AreEqual(LoadResultStatus.SchemaTooNewReadOnly, status, detail);
            Assert.IsNull(envelope, "no payload is handed back, so nothing can be re-saved over the newer file");

            var opened = CampaignSession.Continue(saves, CampaignTestKit.Content, Slot0);
            Assert.AreEqual(CampaignOpenStatus.SchemaTooNew, opened.Status, opened.Detail);
            Assert.IsNull(opened.Session);
        }

        [Test]
        public void LoadBestValid_AValidCurrentStillOutranksANewerBackup()
        {
            // The reverse case must not regress: a good current file is the answer even if a stale backup is newer.
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(50), 1).Success);
            SeedBackupFromCurrent();
            MakeNewerSchema(Backup1);

            var (status, envelope, detail) = saves.LoadBestValid(Slot0);
            Assert.AreNotEqual(LoadResultStatus.NoSave, status, detail);
            Assert.AreEqual(LoadResultStatus.LoadedCurrent, status, "a readable current save is still the pick");
            Assert.AreEqual(50, envelope.payload.wallet.salvage);
        }

        // ------------------------------------------------------------------ DEF-AUDIT 9: rotate only verified files

        [Test]
        public void Save_DoesNotRotateACorruptCurrentIntoTheBackupChain()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(10), 1).Success);
            Assert.IsTrue(saves.Save(Slot0, Payload(20), 2).Success);
            Assert.IsTrue(File.Exists(Backup1), "the second save rotated the first into backup1");

            string goodBackup = File.ReadAllText(Backup1);
            File.WriteAllText(Current, "{ corrupted by a power cut");
            Assert.IsTrue(saves.Save(Slot0, Payload(30), 3).Success);

            Assert.AreEqual(goodBackup, File.ReadAllText(Backup1),
                "the verified backup1 was kept rather than overwritten by the corrupt current file");
            var (status, envelope, detail) = saves.LoadBestValid(Slot0);
            Assert.AreEqual(LoadResultStatus.LoadedCurrent, status, detail);
            Assert.AreEqual(30, envelope.payload.wallet.salvage);
        }

        [Test]
        public void Save_StillRotatesAGoodCurrentFile()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.Save(Slot0, Payload(11), 1).Success);
            string first = File.ReadAllText(Current);
            Assert.IsTrue(saves.Save(Slot0, Payload(22), 2).Success);
            Assert.AreEqual(first, File.ReadAllText(Backup1), "a valid current file is promoted unchanged");
        }

        // ------------------------------------------------------------------ DEF-AUDIT 19: settings write never throws

        [Test]
        public void SaveSettings_AWriteThatCannotHappen_ReturnsFalseWithAReason()
        {
            // Replace the (already created) root directory with a file of the same name: the write path's
            // Directory.CreateDirectory then throws IOException, exactly as a yanked SD card or a revoked
            // permission would.
            string blocked = Path.Combine(_root, "blocked");
            var saves = new SaveService(blocked);
            Directory.Delete(blocked);
            File.WriteAllText(blocked, "not a directory");

            bool ok = true;
            Assert.DoesNotThrow(() => ok = saves.SaveSettings(new SettingsFile { musicVolume = .5f }),
                "a failed settings write must not throw into the settings screen");
            Assert.IsFalse(ok);
            Assert.IsNotEmpty(saves.LastSettingsError);
        }

        [Test]
        public void SaveSettings_TheHappyPathStillWritesAndReloads()
        {
            var saves = new SaveService(_root);
            Assert.IsTrue(saves.SaveSettings(new SettingsFile { sfxVolume = .33f, language = "es" }));
            var loaded = new SaveService(_root).LoadSettings();
            Assert.AreEqual(.33f, loaded.sfxVolume, 1e-4);
            Assert.AreEqual("es", loaded.language);
        }
    }
}

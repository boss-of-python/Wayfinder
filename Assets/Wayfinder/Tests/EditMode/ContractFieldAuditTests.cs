using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Field contracts, audited (DEF-AUDIT 11, 12, 13, 20): per-target progress and the gentle-damage flag must
    /// survive a reload, a repeatable job's sockets must be fixed at acceptance, a failed save on the last target
    /// must leave the job completable, and the transaction-level CompleteContract entry point must not pay out a
    /// contract whose targets are still outstanding.
    /// </summary>
    public class ContractFieldAuditTests
    {
        string _root;
        SaveService _saves;
        CampaignSession _session;

        const string Triangulate = "C_F01";      // three sockets, one-time
        const string Gentle = "C_F02";           // one socket, one-time, +100 for undamaged
        const string HiddenVista = "C_F03";      // one socket, one-time

        [SetUp]
        public void SetUp()
        {
            _root = CampaignTestKit.NewTempRoot();
            _saves = new SaveService(_root);
            _session = CampaignTestKit.NewGame(_saves);
        }

        [TearDown]
        public void TearDown() => CampaignTestKit.DeleteRoot(_root);

        CampaignSession Accept(string contractId)
        {
            CampaignTestKit.Ok(_session.AcceptContract(contractId), "accept " + contractId);
            CampaignTestKit.Ok(_session.Depart(), "depart");
            return _session;
        }

        void Hit(string contractId, string targetId) =>
            CampaignTestKit.Ok(_session.InteractContractTarget(contractId, targetId), "target " + targetId);

        /// <summary>Flushes the debounced autosave, which is what carries a non-critical change to disk.</summary>
        void Flush()
        {
            var save = _session.SaveNow();
            Assert.IsTrue(save.Success, save.Detail);
        }

        // ------------------------------------------------------------------ DEF-AUDIT 11: progress is persisted

        [Test]
        public void SurveyedTargetsSurviveAReload()
        {
            Accept(Triangulate);
            var targets = _session.ContractTargetsFor(Triangulate);
            Assert.AreEqual(3, targets.Count);
            Hit(Triangulate, targets[0]);
            Hit(Triangulate, targets[1]);
            Flush();   // the debounced autosave is what writes a non-critical change

            var reloaded = CampaignTestKit.Reload(_root);
            Assert.AreEqual(targets, reloaded.ContractTargetsFor(Triangulate).ToList(),
                "the contract keeps the sockets it was accepted with");
            Assert.IsTrue(reloaded.IsContractTargetDone(Triangulate, targets[0]));
            Assert.IsTrue(reloaded.IsContractTargetDone(Triangulate, targets[1]));
            Assert.IsFalse(reloaded.IsContractTargetDone(Triangulate, targets[2]));

            // And the job can be finished after the reload instead of starting over.
            CampaignTestKit.Ok(reloaded.InteractContractTarget(Triangulate, targets[2]), "last target");
            Assert.IsTrue(reloaded.Contracts.IsCompleted(Triangulate));
        }

        [Test]
        public void AHeavyImpactOnAGentleDeliveryIsNotForgottenAcrossAReload()
        {
            var session = Accept(Gentle);
            session.NotifyHeavyImpact();
            Assert.AreEqual(0, session.Economy.EscrowedSalvage);
            Flush();

            var reloaded = CampaignTestKit.Reload(_root);
            var target = reloaded.ContractTargetsFor(Gentle).Single();
            CampaignTestKit.Ok(reloaded.InteractContractTarget(Gentle, target), "deliver");

            Assert.AreEqual(reloaded.Content.Contracts[Gentle].RewardSalvage, reloaded.Economy.EscrowedSalvage,
                "a heavy impact voids the careful bonus even if it happened before a reload");
        }

        [Test]
        public void AnUndamagedGentleDeliveryStillPaysTheCarefulBonus()
        {
            var session = Accept(Gentle);
            var target = session.ContractTargetsFor(Gentle).Single();
            CampaignTestKit.Ok(session.InteractContractTarget(Gentle, target), "deliver");
            Assert.AreEqual(session.Content.Contracts[Gentle].RewardSalvage + CampaignSession.GentleDeliveryCarefulBonusSalvage,
                session.Economy.EscrowedSalvage);
        }

        // ------------------------------------------------------------------ DEF-AUDIT 13: targets fixed at acceptance

        [Test]
        public void ATargetListIsPinnedToTheSaveAndDoesNotFollowTheHub()
        {
            Accept(Triangulate);
            var pinned = _session.ContractTargetsFor(Triangulate).ToList();
            Assert.IsNotEmpty(pinned);
            Flush();

            var reloaded = CampaignTestKit.Reload(_root);
            Assert.AreEqual(pinned, reloaded.ContractTargetsFor(Triangulate).ToList(),
                "the same sockets are offered after a load, whatever the hub or job count say");
        }

        // ------------------------------------------------------------------ DEF-AUDIT 12: a failed save cannot stick

        [Test]
        public void AFailedSaveOnTheLastTargetLeavesTheContractFinishable()
        {
            Accept(Triangulate);
            var targets = _session.ContractTargetsFor(Triangulate);
            Hit(Triangulate, targets[0]);
            Hit(Triangulate, targets[1]);

            // Make the next write impossible: the save root becomes a file, so the atomic write fails cleanly.
            Directory.Delete(_root, recursive: true);
            File.WriteAllText(_root, "not a save directory");
            var failed = _session.InteractContractTarget(Triangulate, targets[2]);
            Assert.IsFalse(failed.Success, "the save failed, so the target is not acknowledged");
            Assert.IsFalse(_session.IsContractTargetDone(Triangulate, targets[2]),
                "the final target is rolled back with the failed save, so a retry is not 'already completed'");
            Assert.IsFalse(_session.Contracts.IsCompleted(Triangulate));
            Assert.AreEqual(0, _session.Economy.EscrowedSalvage);

            // Heal the disk and retry: the job completes exactly once.
            File.Delete(_root);
            CampaignTestKit.Ok(_session.InteractContractTarget(Triangulate, targets[2]), "retry the last target");
            Assert.IsTrue(_session.Contracts.IsCompleted(Triangulate));
            Assert.AreEqual(_session.Content.Contracts[Triangulate].RewardSalvage, _session.Economy.EscrowedSalvage);
            Assert.AreEqual(_session.Content.Contracts[Triangulate].RewardSalvage, _session.Economy.EscrowedSalvage,
                "and pays once");
        }

        // ------------------------------------------------------------------ DEF-AUDIT 20: no payout without targets

        [Test]
        public void CompleteContractRefusesAContractWithOutstandingTargets()
        {
            Accept(Triangulate);
            var targets = _session.ContractTargetsFor(Triangulate);
            Hit(Triangulate, targets[0]);

            var refused = _session.CompleteContract(Triangulate);
            Assert.IsFalse(refused.Success, "two targets are still outstanding");
            Assert.AreEqual(0, _session.Economy.EscrowedSalvage);
            Assert.IsFalse(_session.Contracts.IsCompleted(Triangulate));

            Hit(Triangulate, targets[1]);
            Hit(Triangulate, targets[2]);
            Assert.IsTrue(_session.Contracts.IsCompleted(Triangulate), "finishing the targets is what completes it");
        }

        [Test]
        public void CompleteContractStillRefusesAnAcceptedContractItCannotSeeTargetsFor()
        {
            // A contract with no targets at all is not payable through this entry point either — the audit asked
            // for a guard, not a second reward path, and the field path is the one the game uses.
            var fresh = CampaignTestKit.NewGame(_saves, slot: 1);
            CampaignTestKit.Ok(fresh.AcceptContract(HiddenVista), "accept on another slot");
            var refused = fresh.CompleteContract(HiddenVista);
            Assert.IsFalse(refused.Success, "a target that was never visited is not complete");
            Assert.AreEqual(0, fresh.Economy.EscrowedSalvage);
        }
    }
}

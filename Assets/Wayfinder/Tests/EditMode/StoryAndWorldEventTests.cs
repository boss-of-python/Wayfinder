using System;
using System.Collections.Generic;
using System.Linq;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase E3: "The Meridian Silence" story logs and the optional offline world events.
    /// </summary>
    public class StoryAndWorldEventTests
    {
        [Test]
        public void TheStoryTableHasThirtyLogsAcrossFourVoicesAndFourTriggerKinds_PHASE_E3()
        {
            var story = StoryLogService.Load(Content.StoryLogsJson);
            Assert.IsTrue(story.HasAny, "story_logs.json ships with the campaign content");
            Assert.AreEqual(30, story.All.Count, "the prompt asks for exactly thirty logs");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var voices = new HashSet<StoryVoice>();
            var triggers = new HashSet<StoryTriggerType>();
            foreach (var log in story.All)
            {
                Assert.IsTrue(ids.Add(log.Id), $"duplicate story log id '{log.Id}'");
                voices.Add(log.Voice);
                triggers.Add(log.TriggerType);
                Assert.IsNotEmpty(log.Title, $"{log.Id}: title required");
                Assert.IsNotEmpty(log.Text, $"{log.Id}: text required");
                Assert.IsNotEmpty(log.TargetId, $"{log.Id}: trigger target required");
            }

            Assert.AreEqual(4, voices.Count, "four expedition voices");
            Assert.AreEqual(4, triggers.Count, "mission accepted / completed, relays and relic sets");

            Assert.AreEqual(5, story.All.Count(l => l.TriggerType == StoryTriggerType.RelayActivated));
            Assert.AreEqual(5, story.All.Count(l => l.TriggerType == StoryTriggerType.RelicSetCompleted));
        }

        [Test]
        public void EveryStoryTriggerPointsAtRealContent_PHASE_E3()
        {
            var story = StoryLogService.Load(Content.StoryLogsJson);
            foreach (var log in story.All)
            {
                switch (log.TriggerType)
                {
                    case StoryTriggerType.MissionAccepted:
                    case StoryTriggerType.MissionCompleted:
                        Assert.IsTrue(Content.MissionDefinitions.Any(m => m.DisplayCode == log.TargetId),
                            $"{log.Id}: unknown mission '{log.TargetId}'");
                        break;
                    case StoryTriggerType.RelicSetCompleted:
                        Assert.IsTrue(Content.RelicSets.ContainsKey(log.TargetId),
                            $"{log.Id}: unknown relic set '{log.TargetId}'");
                        break;
                    case StoryTriggerType.RelayActivated:
                        Assert.IsTrue(Content.Sites.Values.Any(s => s.Id == log.TargetId && s.Kind == "relay") ||
                                      Content.Slice.Relays.Any(r => r.Id == log.TargetId),
                            $"{log.Id}: unknown relay '{log.TargetId}'");
                        break;
                }
            }
        }

        [Test]
        public void StoryLogsFireOnceInFileOrderAndNeverReSpam_PHASE_E3()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                // Q01 is accepted when the campaign starts, so its two logs are already heard and queued.
                var q01 = s.Story.TriggeredBy(StoryTriggerType.MissionAccepted, "Q01");
                Assert.AreEqual(2, q01.Count, "the opening has a radio log from each of two voices");
                Assert.IsTrue(s.Story.HasHeard(q01[0].Id), "the opening transmission is heard on a new game");
                Assert.AreEqual(2, s.PendingStoryLogs.Count);
                s.AcknowledgePendingStoryLogs();

                var relay = s.UnlockStory(StoryTriggerType.RelayActivated, "relay.forest");
                Assert.AreEqual(1, relay.Count);
                Assert.AreEqual(StoryVoice.Hale, relay[0].Voice);
                Assert.AreEqual(1, s.PendingStoryLogs.Count);

                // Idempotent: the same trigger never queues or returns anything again.
                var again = s.UnlockStory(StoryTriggerType.RelayActivated, "relay.forest");
                Assert.AreEqual(0, again.Count);
                Assert.AreEqual(1, s.PendingStoryLogs.Count, "an already-heard log must not re-queue");

                s.AcknowledgePendingStoryLogs();
                Assert.AreEqual(0, s.PendingStoryLogs.Count);

                var unknown = s.UnlockStory(StoryTriggerType.MissionCompleted, "Q99");
                Assert.AreEqual(0, unknown.Count, "an unknown trigger target unlocks nothing");
                Assert.AreEqual(3, s.Story.HeardCount, "two opening logs plus the relay log");
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void HeardStoryLogsSurviveSaveAndReload_PHASE_E3()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                s.UnlockStory(StoryTriggerType.RelicSetCompleted, "canyon");
                s.UnlockStory(StoryTriggerType.RelicSetCompleted, "highlands");
                int heard = s.Story.HeardCount;
                Assert.AreEqual(4, heard, "two opening logs + two journal entries");
                s.SaveNow();

                var reloaded = Reload(root);
                Assert.AreEqual(heard, reloaded.Story.HeardCount, "the journal survives a reload");
                Assert.IsTrue(reloaded.Story.HasHeard(s.Story.HeardOrder[1]));
                Assert.AreEqual(0, reloaded.PendingStoryLogs.Count, "a reload must not replay the banner");

                // Re-firing an already heard trigger after a reload still yields nothing.
                Assert.AreEqual(0, reloaded.UnlockStory(StoryTriggerType.RelicSetCompleted, "canyon").Count);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void AContentSetWithoutTheOptionalFilesDegradesGracefully_PHASE_E3()
        {
            var files = new Dictionary<string, string>();
            foreach (string name in CampaignContent.RequiredFiles)
                files[name] = System.IO.File.ReadAllText(System.IO.Path.Combine(ContentDir, name));
            if (files.ContainsKey("routes.json")) files["routes.json"] = files["routes.json"];

            var minimal = CampaignContent.FromJson(files);
            Assert.AreEqual(string.Empty, minimal.StoryLogsJson, "story_logs.json is optional");
            Assert.AreEqual(string.Empty, minimal.WorldEventsJson, "world_events.json is optional");

            var story = StoryLogService.Load(minimal.StoryLogsJson);
            Assert.IsFalse(story.HasAny);
            Assert.AreEqual(0, story.Unlock(StoryTriggerType.MissionAccepted, "Q01").Count);

            var events = WorldEventDirector.Load(minimal.WorldEventsJson);
            Assert.IsFalse(events.HasAny);
            Assert.AreEqual(0, events.ActiveFor(WorldBiome.Forest, 0, 0).Count);
        }

        [Test]
        public void TheEventTableHasFifteenToTwentyEventsAndOneTrialPerBiome_PHASE_E3()
        {
            var events = WorldEventDirector.Load(Content.WorldEventsJson);
            Assert.IsTrue(events.HasAny);
            Assert.That(events.All.Count, Is.InRange(15, 20), "the prompt asks for 15–20 events");

            var ids = new HashSet<string>(StringComparer.Ordinal);
            var keys = new HashSet<string>(StringComparer.Ordinal);
            foreach (var e in events.All)
            {
                Assert.IsTrue(ids.Add(e.Id), $"duplicate event id '{e.Id}'");
                Assert.AreEqual("reward.event." + e.Id, e.RewardKey, $"{e.Id}: reward key must be its own id");
                Assert.IsTrue(keys.Add(e.RewardKey), $"{e.Id}: duplicate reward key");
                Assert.IsNotEmpty(e.Title);
                Assert.IsNotEmpty(e.Text);
                Assert.Greater(e.RewardSalvage, 0);
                Assert.LessOrEqual(e.RewardSalvage, 100, $"{e.Id}: an event bonus must stay modest");
                Assert.Greater(e.DurationSeconds, 0f);
            }

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                Assert.AreEqual(1, events.All.Count(e => e.Biome == biome && e.Type == WorldEventType.FrontierTrial),
                    $"{biome} needs exactly one Frontier Trial");
                Assert.GreaterOrEqual(events.All.Count(e => e.Biome == biome), 3, $"{biome} needs a few events");
            }

            Assert.AreEqual(5, events.All.Count(e => e.Type == WorldEventType.FrontierTrial));
            Assert.IsTrue(events.All.Where(e => e.IsTrial).All(e => e.ParSeconds > 0f), "trials need a par time");
        }

        [Test]
        public void EventRotationIsDeterministicInDayBiomeAndProgress_PHASE_E3()
        {
            var a = WorldEventDirector.Load(Content.WorldEventsJson);
            var b = WorldEventDirector.Load(Content.WorldEventsJson);

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            for (int day = 0; day < 4; day++)
            for (int progress = 0; progress < 4; progress++)
            {
                var windowA = a.ActiveFor(biome, day, progress);
                var windowB = b.ActiveFor(biome, day, progress);
                CollectionAssert.AreEqual(windowA.Select(e => e.Id), windowB.Select(e => e.Id),
                    "same seed, day, biome and progress must offer the same events");
                Assert.LessOrEqual(windowA.Count, WorldEventDirector.EventsPerBiomeWindow);
                Assert.AreEqual(windowA.Count, windowA.Select(e => e.Id).Distinct().Count(), "no duplicates in a window");
            }
        }

        [Test]
        public void ResolvedEventsPayExactlyOnceEvenIfTheAppDiesAndReplays_PHASE_E3()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                int before = s.Economy.BankedSalvage;
                var def = s.WorldEvents.All.First(e => !e.IsTrial && e.Biome == WorldBiome.Forest);

                Ok(s.CompleteWorldEvent(def.Id), "resolve the forest event");
                Assert.AreEqual(before + def.RewardSalvage, s.Economy.BankedSalvage);
                Assert.IsTrue(s.WorldEvents.IsCompleted(def.Id));

                var replay = s.CompleteWorldEvent(def.Id);
                Assert.IsFalse(replay.Success, "a resolved event cannot be resolved again");
                Assert.AreEqual(before + def.RewardSalvage, s.Economy.BankedSalvage, "no second payout");

                s.SaveNow();
                var reloaded = Reload(root);
                Assert.IsTrue(reloaded.WorldEvents.IsCompleted(def.Id), "completion survives a reload");
                Assert.AreEqual(before + def.RewardSalvage, reloaded.Economy.BankedSalvage);
                Assert.IsFalse(reloaded.CompleteWorldEvent(def.Id).Success, "and still cannot be farmed");

                // The ledger is what actually guarantees it: claiming the same key again is refused.
                Assert.IsFalse(reloaded.Discovery.RewardLedger.TryClaim(def.RewardKey));
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void TrialsTrackAPersonalBestButPayOnlyOnce_PHASE_E3()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                var trial = s.WorldEvents.All.First(e => e.IsTrial);
                int before = s.Economy.BankedSalvage;

                Ok(s.RecordTrialRun(trial.Id, 120f, out bool firstBest), "first trial run");
                Assert.IsTrue(firstBest);
                Assert.AreEqual(120f, s.BestTrialTime(trial.Id).Value, 0.001f);
                Assert.AreEqual(before + trial.RewardSalvage, s.Economy.BankedSalvage, "first completion pays");

                Ok(s.RecordTrialRun(trial.Id, 130f, out bool slower), "slower run");
                Assert.IsFalse(slower, "a slower run is not a personal best");
                Assert.AreEqual(120f, s.BestTrialTime(trial.Id).Value, 0.001f, "the best time stands");

                Ok(s.RecordTrialRun(trial.Id, 110f, out bool faster), "faster run");
                Assert.IsTrue(faster);
                Assert.AreEqual(110f, s.BestTrialTime(trial.Id).Value, 0.001f);
                Assert.AreEqual(before + trial.RewardSalvage, s.Economy.BankedSalvage,
                    "re-running a trial never pays twice");

                s.SaveNow();
                var reloaded = Reload(root);
                Assert.AreEqual(110f, reloaded.BestTrialTime(trial.Id).Value, 0.001f, "best time is saved");
                Assert.AreEqual(before + trial.RewardSalvage, reloaded.Economy.BankedSalvage);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void AnOlderSaveWithoutTheNewFieldsLoadsCleanly_PHASE_E3()
        {
            string root = NewTempRoot();
            try
            {
                var saves = new SaveService(root);
                var s = NewGame(saves);
                var payload = s.CaptureSnapshot();
                payload.heardStoryLogIds = null;
                payload.completedWorldEventIds = null;
                payload.bestTrialTimesSec = null;
                saves.Save(new SaveSlotId(0), payload, s.Revision + 1);

                var reloaded = CampaignSession.Continue(saves, Content, new SaveSlotId(0)).Session;
                Assert.AreEqual(0, reloaded.Story.HeardCount, "a save without story fields has an empty journal");
                Assert.AreEqual(0, reloaded.CompletedWorldEventCount);
                Assert.IsNull(reloaded.BestTrialTime("event.trial.forest_creek_sprint"));
                Assert.IsTrue(reloaded.Story.HasAny, "the content still offers logs to unlock");
            }
            finally
            {
                DeleteRoot(root);
            }
        }
    }
}

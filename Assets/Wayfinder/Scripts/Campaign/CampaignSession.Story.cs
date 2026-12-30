using System;
using System.Collections.Generic;
using System.Linq;
using Wayfinder.Core;
using Wayfinder.Progression;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// Phase E3: the story layer ("The Meridian Silence") and the optional field events, added to the
    /// session without touching the campaign spine.
    /// <para>
    /// Both services are content-driven and optional. A build with no <c>story_logs.json</c> has no logs;
    /// a build with no <c>world_events.json</c> has no events; the campaign plays exactly as before. Save
    /// state is three additive lists, so an older save loads with an empty journal.
    /// </para>
    /// </summary>
    public partial class CampaignSession
    {
        /// <summary>Authored story logs plus the heard set (Phase E3).</summary>
        public StoryLogService Story { get; private set; } = new StoryLogService();

        /// <summary>Authored optional field events plus completion/best-time state (Phase E3).</summary>
        public WorldEventDirector WorldEvents { get; private set; } = new WorldEventDirector();

        /// <summary>Logs unlocked by the most recent trigger, newest last — what the radio banner shows.</summary>
        public IReadOnlyList<StoryLogDefinition> PendingStoryLogs => _pendingStoryLogs;
        readonly List<StoryLogDefinition> _pendingStoryLogs = new List<StoryLogDefinition>();

        /// <summary>Clears the banner queue once the UI has shown it (never touches the heard set).</summary>
        public void AcknowledgePendingStoryLogs() => _pendingStoryLogs.Clear();

        /// <summary>Day index used by the event rotation — the simulation clock, never wall time.</summary>
        public int WorldEventDay => (int)(Clock.ElapsedSimulationSeconds / 900.0);

        void InitializeStoryAndEvents()
        {
            Story = StoryLogService.Load(Content.StoryLogsJson);
            WorldEvents = WorldEventDirector.Load(Content.WorldEventsJson);

            // Starting a new campaign opens the first notebook page: the logs a fresh session has
            // already earned by existing (none yet) plus anything the content marks for day zero.
            if (Story.HasAny) _pendingStoryLogs.Clear();
        }

        /// <summary>
        /// Fires a story trigger. Returns the logs that were new; they are also queued for the radio
        /// banner. Already-heard logs are never returned again, so a reload cannot re-spam the player.
        /// </summary>
        public IReadOnlyList<StoryLogDefinition> UnlockStory(StoryTriggerType type, string targetId)
        {
            var fresh = Story.Unlock(type, targetId);
            if (fresh.Count == 0) return fresh;

            foreach (var log in fresh)
            {
                _pendingStoryLogs.Add(log);
                Notice(log.Kind == StoryLogKind.Radio ? CampaignNoticeKind.Info : CampaignNoticeKind.Info,
                    log.Title, 0, log.Id);
            }
            _autosave.MarkDirty();
            return fresh;
        }

        /// <summary>Mission acceptance hook (§Phase E3): story logs keyed to a mission being taken on.</summary>
        internal void OnStoryMissionAccepted(string code) => UnlockStory(StoryTriggerType.MissionAccepted, code);

        /// <summary>Mission completion hook: story logs keyed to a mission being finished.</summary>
        internal void OnStoryMissionCompleted(string code) => UnlockStory(StoryTriggerType.MissionCompleted, code);

        /// <summary>Relay activation hook: one regional voice per relay.</summary>
        internal void OnStoryRelayActivated(string relayId) => UnlockStory(StoryTriggerType.RelayActivated, relayId);

        /// <summary>Relic-set completion hook: one journal entry per biome set.</summary>
        internal void OnStoryRelicSetCompleted(string biome) => UnlockStory(StoryTriggerType.RelicSetCompleted, biome);

        /// <summary>Events a biome is offering right now (deterministic in day, biome and progress).</summary>
        public IReadOnlyList<WorldEventDefinition> ActiveWorldEvents(WorldBiome biome) =>
            WorldEvents.ActiveFor(biome, WorldEventDay, Missions.CompletedCodes.Count());

        /// <summary>
        /// Resolves a winch obstacle / hazard surge / supply drone: banks its one-time salvage through the
        /// verified-save transaction path with the event's own <c>reward.event.&lt;id&gt;</c> key, so
        /// replaying the event can never pay twice. Trials go through <see cref="RecordTrialRun"/>.
        /// </summary>
        public CommandResult CompleteWorldEvent(string eventId)
        {
            var def = WorldEvents.Find(eventId);
            if (def == null) return CommandResult.Fail(FailureReason.InvalidTarget, $"unknown world event '{eventId}'");
            if (def.IsTrial) return CommandResult.Fail(FailureReason.WrongState, "trials are timed, not resolved");
            if (WorldEvents.IsCompleted(eventId)) return CommandResult.Fail(FailureReason.AlreadyApplied, "event already resolved");

            return RunCritical(() =>
            {
                WorldEvents.MarkCompleted(eventId);
                if (def.RewardSalvage > 0 && Discovery.RewardLedger.TryClaim(def.RewardKey))
                {
                    Economy.Grant(def.RewardSalvage);
                    Notice(CampaignNoticeKind.MappingReward, $"{def.Title}: +{def.RewardSalvage} Salvage", def.RewardSalvage, def.RewardKey);
                }
                else
                {
                    Notice(CampaignNoticeKind.Info, def.Title, 0, def.Id);
                }
                _autosave.MarkDirty();
                return CommandResult.Ok();
            });
        }

        /// <summary>
        /// Records a Frontier Trial run. Returns true when it is a new personal best. The one-time
        /// completion bonus is banked on the first completed run only (idempotent reward key); later
        /// improvements update the personal best and pay nothing.
        /// </summary>
        public CommandResult RecordTrialRun(string eventId, float elapsedSeconds, out bool newBest)
        {
            newBest = false;
            var def = WorldEvents.Find(eventId);
            if (def == null) return CommandResult.Fail(FailureReason.InvalidTarget, $"unknown world event '{eventId}'");
            if (!def.IsTrial) return CommandResult.Fail(FailureReason.WrongState, "not a timed trial");
            if (elapsedSeconds <= 0f) return CommandResult.Fail(FailureReason.InvalidTarget, "elapsed time must be positive");
            // BUG 5 (PR #58 hotfix): a parked double-tap used to bank the bonus with a 0.1 s "best". The
            // presentation layer also requires real distance (TrialRun); this is the last line of defence.
            if (elapsedSeconds < TrialRun.MinimumElapsedSeconds)
                return CommandResult.Fail(FailureReason.WrongState,
                    $"a trial run of {elapsedSeconds:0.0}s is too short to count");

            bool first = false;
            bool best = false;
            CommandResult result = RunCritical(() =>
            {
                best = WorldEvents.RecordTrialTime(eventId, elapsedSeconds, out first);
                if (first && def.RewardSalvage > 0 && Discovery.RewardLedger.TryClaim(def.RewardKey))
                {
                    Economy.Grant(def.RewardSalvage);
                    Notice(CampaignNoticeKind.MappingReward,
                        $"{def.Title}: +{def.RewardSalvage} Salvage", def.RewardSalvage, def.RewardKey);
                }
                else if (best)
                {
                    Notice(CampaignNoticeKind.Info, $"{def.Title}: new personal best {elapsedSeconds:0.0}s", 0, def.Id);
                }
                _autosave.MarkDirty();
                return CommandResult.Ok();
            });
            newBest = best;
            return result;
        }

        /// <summary>Best time for a trial, or null when it has never been completed.</summary>
        public float? BestTrialTime(string eventId) =>
            WorldEvents.TryGetBestTrialTime(eventId, out float seconds) ? seconds : (float?)null;

        /// <summary>How many optional events the player has resolved (trials included).</summary>
        public int CompletedWorldEventCount => WorldEvents.CompletedCount;
    }
}

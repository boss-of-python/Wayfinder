using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;

namespace Wayfinder.Campaign
{
    /// <summary>What unlocks a story log.</summary>
    public enum StoryTriggerType
    {
        MissionAccepted = 0,
        MissionCompleted = 1,
        RelayActivated = 2,
        RelicSetCompleted = 3
    }

    /// <summary>Which expedition voice a log belongs to.</summary>
    public enum StoryVoice
    {
        Reyes = 0,
        Vance = 1,
        Nair = 2,
        Hale = 3
    }

    /// <summary>How a log is delivered: a radio transmission or a written field-journal entry.</summary>
    public enum StoryLogKind
    {
        Radio = 0,
        Journal = 1
    }

    /// <summary>One authored story log ("The Meridian Silence"): a trigger, a voice and its text.</summary>
    public sealed class StoryLogDefinition
    {
        public string Id = string.Empty;
        public StoryVoice Voice;
        public StoryLogKind Kind;
        public StoryTriggerType TriggerType;
        public string TargetId = string.Empty;
        public string Title = string.Empty;
        public string Text = string.Empty;

        public string SpeakerId => Voice switch
        {
            StoryVoice.Reyes => "reyes",
            StoryVoice.Vance => "vance",
            StoryVoice.Nair => "nair",
            _ => "hale"
        };
    }

    /// <summary>
    /// The story layer: 30 authored logs across four expedition voices, unlocked deterministically by
    /// campaign milestones (§Phase E3). Engine-free and content-driven, so a build with no
    /// <c>story_logs.json</c> simply has no logs instead of failing.
    /// <para>
    /// Everything here is a pure function of the trigger plus the already-heard set: the same trigger
    /// always unlocks the same logs in file order, and a log that has been heard is never handed out
    /// again — the journal replays it from <see cref="Heard"/> instead.
    /// </para>
    /// </summary>
    public sealed class StoryLogService
    {
        readonly List<StoryLogDefinition> _definitions = new List<StoryLogDefinition>();
        readonly HashSet<string> _heard = new HashSet<string>(StringComparer.Ordinal);
        readonly List<string> _heardOrder = new List<string>();

        public IReadOnlyList<StoryLogDefinition> All => _definitions;
        public int HeardCount => _heard.Count;
        public IReadOnlyList<string> HeardOrder => _heardOrder;
        public bool HasAny => _definitions.Count > 0;

        /// <summary>Loads the authored table. An absent or empty document leaves the service inert.</summary>
        public static StoryLogService Load(string json)
        {
            var service = new StoryLogService();
            if (string.IsNullOrWhiteSpace(json)) return service;

            foreach (JObject o in JArray.Parse(json))
            {
                var trigger = o["trigger"] as JObject;
                var def = new StoryLogDefinition
                {
                    Id = (string)o["id"] ?? string.Empty,
                    Voice = ParseVoice((string)o["speaker"]),
                    Kind = string.Equals((string)o["kind"], "journal", StringComparison.Ordinal)
                        ? StoryLogKind.Journal : StoryLogKind.Radio,
                    TriggerType = ParseTrigger((string)trigger?["type"]),
                    TargetId = (string)trigger?["targetId"] ?? string.Empty,
                    Title = (string)o["title"] ?? string.Empty,
                    Text = (string)o["text"] ?? string.Empty
                };
                if (def.Id.Length == 0) continue;
                service._definitions.Add(def);
            }
            return service;
        }

        /// <summary>Logs this trigger unlocks, in file order (whether or not they were already heard).</summary>
        public IReadOnlyList<StoryLogDefinition> TriggeredBy(StoryTriggerType type, string targetId)
        {
            var matches = new List<StoryLogDefinition>();
            string target = targetId ?? string.Empty;
            foreach (var def in _definitions)
                if (def.TriggerType == type && string.Equals(def.TargetId, target, StringComparison.Ordinal))
                    matches.Add(def);
            return matches;
        }

        /// <summary>
        /// Fires a trigger: marks its logs heard and returns only the ones that were new. Calling it again
        /// with the same trigger returns an empty list — a reload can never re-spam the player.
        /// </summary>
        public IReadOnlyList<StoryLogDefinition> Unlock(StoryTriggerType type, string targetId)
        {
            var fresh = new List<StoryLogDefinition>();
            foreach (var def in TriggeredBy(type, targetId))
            {
                if (!_heard.Add(def.Id)) continue;
                _heardOrder.Add(def.Id);
                fresh.Add(def);
            }
            return fresh;
        }

        /// <summary>Marks a single log heard (journal replay / debug). Returns false when it already was.</summary>
        public bool MarkHeard(string id)
        {
            if (string.IsNullOrEmpty(id) || !_heard.Add(id)) return false;
            _heardOrder.Add(id);
            return true;
        }

        public bool HasHeard(string id) => !string.IsNullOrEmpty(id) && _heard.Contains(id);

        /// <summary>Heard logs in the order they were first heard — the journal's reading order.</summary>
        public IReadOnlyList<StoryLogDefinition> Heard()
        {
            var list = new List<StoryLogDefinition>(_heardOrder.Count);
            foreach (string id in _heardOrder)
            {
                var def = Find(id);
                if (def != null) list.Add(def);
            }
            return list;
        }

        public StoryLogDefinition Find(string id)
        {
            for (int i = 0; i < _definitions.Count; i++)
                if (string.Equals(_definitions[i].Id, id, StringComparison.Ordinal)) return _definitions[i];
            return null;
        }

        /// <summary>Restores the heard set from a save. Unknown ids are kept so a newer save is not lost.</summary>
        public void Restore(IEnumerable<string> heardIds)
        {
            _heard.Clear();
            _heardOrder.Clear();
            if (heardIds == null) return;
            foreach (string id in heardIds)
                if (!string.IsNullOrEmpty(id) && _heard.Add(id)) _heardOrder.Add(id);
        }

        public List<string> Snapshot() => new List<string>(_heardOrder);

        static StoryVoice ParseVoice(string value) => (value ?? string.Empty).ToLowerInvariant() switch
        {
            "vance" => StoryVoice.Vance,
            "nair" => StoryVoice.Nair,
            "hale" => StoryVoice.Hale,
            _ => StoryVoice.Reyes
        };

        static StoryTriggerType ParseTrigger(string value) => (value ?? string.Empty) switch
        {
            "missionCompleted" => StoryTriggerType.MissionCompleted,
            "relayActivated" => StoryTriggerType.RelayActivated,
            "relicSetCompleted" => StoryTriggerType.RelicSetCompleted,
            _ => StoryTriggerType.MissionAccepted
        };
    }
}

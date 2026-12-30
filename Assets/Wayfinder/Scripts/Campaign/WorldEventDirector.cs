using System;
using System.Collections.Generic;
using Newtonsoft.Json.Linq;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>What kind of optional field event this is.</summary>
    public enum WorldEventType
    {
        WinchObstacle = 0,
        HazardSurge = 1,
        SupplyDrone = 2,
        FrontierTrial = 3
    }

    /// <summary>One authored optional field event.</summary>
    public sealed class WorldEventDefinition
    {
        public string Id = string.Empty;
        public WorldEventType Type;
        public WorldBiome Biome;
        public string Title = string.Empty;
        public string Text = string.Empty;
        public int RewardSalvage;
        public string RewardKey = string.Empty;
        public float DurationSeconds;
        /// <summary>Frontier Trials only: the par time the completion bonus is tuned against (seconds).</summary>
        public float ParSeconds;

        /// <summary>
        /// Where the event stands in the world (Phase E4, KI-069). Trials are driven from wherever the rig
        /// already is, so only winch obstacles, hazard surges and supply drones author coordinates; a minimal
        /// fixture that authors none must still load (and then simply has no in-world props).
        /// </summary>
        public float X, Z;

        public bool HasPosition;

        public bool IsTrial => Type == WorldEventType.FrontierTrial;
    }

    /// <summary>
    /// Phase E3 optional world events: seeded, biome-aware, offline. Fifteen to twenty authored events
    /// rotate deterministically from (world seed, day, biome, campaign progress) — never from wall-clock
    /// time or the network, so two machines with the same save see the same frontier, and nothing here can
    /// lock a story mission or soft-lock the player (events are additive content beside the campaign, not
    /// gates in it).
    /// <para>
    /// Rewards are paid by the session through <see cref="ClaimedRewardLedger"/> with the event's own
    /// <c>reward.event.&lt;id&gt;</c> key, so a trial can be re-run for a personal best but its salvage can
    /// only ever be banked once.
    /// </para>
    /// </summary>
    public sealed class WorldEventDirector
    {
        /// <summary>How many events a biome offers at a time.</summary>
        public const int EventsPerBiomeWindow = 2;

        readonly List<WorldEventDefinition> _definitions = new List<WorldEventDefinition>();
        readonly HashSet<string> _completed = new HashSet<string>(StringComparer.Ordinal);
        readonly List<string> _completedOrder = new List<string>();
        readonly Dictionary<string, float> _bestTrialTimes = new Dictionary<string, float>(StringComparer.Ordinal);

        public IReadOnlyList<WorldEventDefinition> All => _definitions;
        public bool HasAny => _definitions.Count > 0;
        public IReadOnlyList<string> CompletedIds => _completedOrder;
        public int CompletedCount => _completed.Count;

        public static WorldEventDirector Load(string json)
        {
            var director = new WorldEventDirector();
            if (string.IsNullOrWhiteSpace(json)) return director;

            foreach (JObject o in JArray.Parse(json))
            {
                var def = new WorldEventDefinition
                {
                    Id = (string)o["id"] ?? string.Empty,
                    Type = ParseType((string)o["type"]),
                    Biome = ParseBiome((string)o["biome"]),
                    Title = (string)o["title"] ?? string.Empty,
                    Text = (string)o["text"] ?? string.Empty,
                    RewardSalvage = o.Value<int?>("rewardSalvage") ?? 0,
                    RewardKey = (string)o["rewardKey"] ?? string.Empty,
                    DurationSeconds = o.Value<float?>("durationSeconds") ?? 0f,
                    ParSeconds = o.Value<float?>("parSeconds") ?? 0f
                };

                // Optional: a fixture without coordinates stays valid, it just has nothing to place.
                var position = o["position"] as JObject;
                if (position != null && position["x"] != null && position["z"] != null)
                {
                    def.X = position.Value<float>("x");
                    def.Z = position.Value<float>("z");
                    def.HasPosition = !float.IsNaN(def.X) && !float.IsNaN(def.Z);
                }
                if (def.Id.Length == 0) continue;
                if (def.RewardKey.Length == 0) def.RewardKey = "reward.event." + def.Id;
                director._definitions.Add(def);
            }
            return director;
        }

        public WorldEventDefinition Find(string id)
        {
            for (int i = 0; i < _definitions.Count; i++)
                if (string.Equals(_definitions[i].Id, id, StringComparison.Ordinal)) return _definitions[i];
            return null;
        }

        public bool IsCompleted(string eventId) => !string.IsNullOrEmpty(eventId) && _completed.Contains(eventId);

        /// <summary>
        /// Every event that has world coordinates, is not a trial, and has not been resolved yet — what the
        /// streamer may place props for and the sensor may pulse for (Phase E4).
        /// </summary>
        public List<WorldEventDefinition> PlacedAndUnresolved()
        {
            // Called from the HUD every frame, so the buffer is reused: consume it before the next call.
            _placedScratch.Clear();
            foreach (var def in _definitions)
                if (def.HasPosition && !def.IsTrial && !_completed.Contains(def.Id)) _placedScratch.Add(def);
            return _placedScratch;
        }

        readonly List<WorldEventDefinition> _placedScratch = new List<WorldEventDefinition>(16);

        /// <summary>Events with coordinates that have been resolved — the streamer hides their props.</summary>
        public bool HasAnyPosition
        {
            get
            {
                foreach (var def in _definitions) if (def.HasPosition) return true;
                return false;
            }
        }

        /// <summary>
        /// The events a biome is offering right now. Deterministic in (seed, day, biome, completed count):
        /// the same save at the same day sees the same events, and progress reshuffles the window so a
        /// long campaign keeps finding something new.
        /// </summary>
        public List<WorldEventDefinition> ActiveFor(WorldBiome biome, int day, int completedMissionCount, int worldSeed = WorldConstants.CanonicalWorldSeed)
        {
            var pool = new List<WorldEventDefinition>();
            foreach (var def in _definitions)
                if (def.Biome == biome) pool.Add(def);
            if (pool.Count == 0) return pool;

            var result = new List<WorldEventDefinition>(Math.Min(EventsPerBiomeWindow, pool.Count));
            var taken = new HashSet<string>(StringComparer.Ordinal);
            int rotation = StableHash.RotationIndex(worldSeed, day, (int)biome, completedMissionCount, pool.Count);
            for (int i = 0; i < Math.Min(EventsPerBiomeWindow, pool.Count); i++)
            {
                int index = (rotation + i) % pool.Count;
                if (!taken.Add(pool[index].Id)) continue;
                result.Add(pool[index]);
            }
            return result;
        }

        /// <summary>
        /// Records a trial run. Returns true when this run is a new personal best (or the first run);
        /// <paramref name="remainsUnclaimed"/> tells the caller whether the one-time salvage is still owed.
        /// </summary>
        public bool RecordTrialTime(string eventId, float seconds, out bool firstCompletion)
        {
            firstCompletion = false;
            var def = Find(eventId);
            if (def == null || !def.IsTrial || seconds <= 0f) return false;

            firstCompletion = _completed.Add(eventId);
            if (firstCompletion) _completedOrder.Add(eventId);

            if (!_bestTrialTimes.TryGetValue(eventId, out float best))
            {
                _bestTrialTimes[eventId] = seconds;
                return true;
            }
            if (seconds >= best) return false;
            _bestTrialTimes[eventId] = seconds;
            return true;
        }

        /// <summary>Marks a winch/surge/drone event complete. Returns false when it already was.</summary>
        public bool MarkCompleted(string eventId)
        {
            if (string.IsNullOrEmpty(eventId) || Find(eventId) == null) return false;
            if (!_completed.Add(eventId)) return false;
            _completedOrder.Add(eventId);
            return true;
        }

        public bool TryGetBestTrialTime(string eventId, out float seconds) =>
            _bestTrialTimes.TryGetValue(eventId ?? string.Empty, out seconds);

        public IReadOnlyDictionary<string, float> BestTrialTimes => _bestTrialTimes;

        public int TrialsCompleted
        {
            get
            {
                int count = 0;
                foreach (var def in _definitions)
                    if (def.IsTrial && _completed.Contains(def.Id)) count++;
                return count;
            }
        }

        public void Restore(IEnumerable<string> completedIds, IEnumerable<KeyValuePair<string, float>> bestTimes)
        {
            _completed.Clear();
            _completedOrder.Clear();
            if (completedIds != null)
                foreach (string id in completedIds)
                    if (!string.IsNullOrEmpty(id) && _completed.Add(id)) _completedOrder.Add(id);
            _bestTrialTimes.Clear();
            if (bestTimes != null)
                foreach (var pair in bestTimes)
                    if (!string.IsNullOrEmpty(pair.Key) && pair.Value > 0f) _bestTrialTimes[pair.Key] = pair.Value;
        }

        static WorldEventType ParseType(string value) => (value ?? string.Empty) switch
        {
            "hazardSurge" => WorldEventType.HazardSurge,
            "supplyDrone" => WorldEventType.SupplyDrone,
            "frontierTrial" => WorldEventType.FrontierTrial,
            _ => WorldEventType.WinchObstacle
        };

        static WorldBiome ParseBiome(string value) => (value ?? string.Empty).ToLowerInvariant() switch
        {
            "canyon" => WorldBiome.Canyon,
            "city" => WorldBiome.City,
            "wetlands" => WorldBiome.Wetlands,
            "highlands" => WorldBiome.Highlands,
            _ => WorldBiome.Forest
        };
    }
}

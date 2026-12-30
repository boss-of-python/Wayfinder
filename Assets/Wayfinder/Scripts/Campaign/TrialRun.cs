using System;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// One Frontier Trial attempt, timed from the simulation clock and gated on distance driven
    /// (PR #58 hotfix, BUG 5).
    /// <para>
    /// The bug this exists to kill: tapping "start" and immediately tapping again while parked used to
    /// finish the trial, bank its Salvage and save a 0.1 s personal best. A run now needs real distance
    /// before it can be finished, and every way a run stops being a run (back to the garage, a rescue, a
    /// different biome) cancels it instead of leaving the clock ticking into the next expedition.
    /// </para>
    /// Engine-free, so every rule below is testable outside Unity.
    /// </summary>
    public sealed class TrialRun
    {
        /// <summary>Absolute floor: even the shortest authored trial needs this much driving.</summary>
        public const float MinimumDistanceMeters = 200f;

        /// <summary>Distance a run must cover per second of its par time, on top of the floor.</summary>
        public const float MetersPerParSecond = 2.5f;

        /// <summary>No completion is ever accepted this soon after a start (a parked double-tap).</summary>
        public const double MinimumElapsedSeconds = 1.5;

        /// <summary>The trial being run, or empty when no run is active.</summary>
        public string EventId { get; private set; } = string.Empty;

        public bool Active => !string.IsNullOrEmpty(EventId);

        /// <summary>Simulation-clock reading when the run started.</summary>
        public double StartedAtSeconds { get; private set; }

        /// <summary>Metres driven since the start (fed by the presentation layer each frame).</summary>
        public float DistanceMeters { get; private set; }

        public void Start(string eventId, double simulationSeconds)
        {
            if (string.IsNullOrEmpty(eventId)) throw new ArgumentException("event id required", nameof(eventId));
            EventId = eventId;
            StartedAtSeconds = simulationSeconds;
            DistanceMeters = 0f;
        }

        /// <summary>Adds driven distance. Negative or non-finite deltas are ignored, never subtracted.</summary>
        public void AddDistance(float meters)
        {
            if (!Active || float.IsNaN(meters) || float.IsInfinity(meters) || meters <= 0f) return;
            DistanceMeters += meters;
        }

        public float ElapsedSeconds(double simulationSeconds) =>
            Active ? (float)Math.Max(0.0, simulationSeconds - StartedAtSeconds) : 0f;

        /// <summary>How far this trial asks the player to drive: a floor, scaled by its own par time.</summary>
        public static float RequiredDistanceMeters(WorldEventDefinition trial)
        {
            if (trial == null) return MinimumDistanceMeters;
            float scaled = trial.ParSeconds * MetersPerParSecond;
            return Math.Max(MinimumDistanceMeters, scaled);
        }

        public float RequiredDistanceMeters()
        {
            var trial = TrialDefinition;
            if (trial != null) return RequiredDistanceMeters(trial);
            return MinimumDistanceMeters;
        }

        /// <summary>Set by the caller when the run starts so the rules can be asked without the content.</summary>
        public WorldEventDefinition TrialDefinition { get; private set; }

        public void Start(WorldEventDefinition trial, double simulationSeconds)
        {
            if (trial == null) throw new ArgumentNullException(nameof(trial));
            TrialDefinition = trial;
            Start(trial.Id, simulationSeconds);
        }

        /// <summary>Distance still owed before the run may be finished (0 when it may be finished now).</summary>
        public float RemainingDistanceMeters()
        {
            float required = RequiredDistanceMeters();
            return Math.Max(0f, required - DistanceMeters);
        }

        /// <summary>Whether a tap right now may finish the run and bank anything.</summary>
        public bool CanFinish(double simulationSeconds) =>
            Active &&
            DistanceMeters >= RequiredDistanceMeters() &&
            ElapsedSeconds(simulationSeconds) >= (float)MinimumElapsedSeconds;

        /// <summary>
        /// Stops the run without paying anything. Called when the expedition ends, the player is rescued,
        /// or the vehicle leaves the trial's biome — never leaves a clock running into the next trip.
        /// </summary>
        public void Cancel()
        {
            EventId = string.Empty;
            TrialDefinition = null;
            DistanceMeters = 0f;
            StartedAtSeconds = 0;
        }
    }
}

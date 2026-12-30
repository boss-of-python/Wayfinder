using System;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>Why an in-world field event can or cannot be resolved right now.</summary>
    public enum FieldEventAvailability
    {
        /// <summary>Close enough and equipped: interacting resolves it.</summary>
        Ready = 0,
        /// <summary>Not close enough yet.</summary>
        TooFar = 1,
        /// <summary>A winch obstacle and this rig has no winch fitted.</summary>
        NeedsWinch = 2,
        /// <summary>Already resolved (paid once, through the reward ledger).</summary>
        AlreadyResolved = 3,
        /// <summary>Nothing there: unknown id, a trial, or no authored coordinates.</summary>
        NotPlaced = 4
    }

    /// <summary>
    /// Phase E4 (KI-069): the rules that turn "the driver is here" into "this event can be resolved".
    /// <para>
    /// Kept engine-free so the whole interaction is testable without a scene: the distance, the winch
    /// requirement and the already-resolved state are the only inputs, and the driver is only allowed to call
    /// <see cref="CampaignSession.CompleteWorldEvent"/> when this says <see cref="FieldEventAvailability.Ready"/>.
    /// </para>
    /// </summary>
    public static class WorldEventInteractionRules
    {
        /// <summary>How close the rig must be to survey a drone or read a surge gauge (metres).</summary>
        public const float SurveyRangeMeters = 22f;

        /// <summary>Winch obstacles sit a little further out, because the cable does the reaching.</summary>
        public const float WinchRangeMeters = 30f;

        public static bool IsPlaced(WorldEventDefinition def) =>
            def != null && def.HasPosition && !def.IsTrial;

        /// <summary>The range this event is resolved from, in metres.</summary>
        public static float RangeFor(WorldEventDefinition def) =>
            def != null && def.Type == WorldEventType.WinchObstacle ? WinchRangeMeters : SurveyRangeMeters;

        /// <summary>Distance from the rig to a placed event; +∞ when the event has no coordinates.</summary>
        public static float DistanceTo(WorldEventDefinition def, float x, float z)
        {
            if (def == null || !def.HasPosition) return float.PositiveInfinity;
            float dx = def.X - x, dz = def.Z - z;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>
        /// The single decision the HUD needs. <paramref name="hasWinch"/> is the fitted winch tier; a winch
        /// obstacle is only resolvable with one, which is what keeps the prompt honest instead of offering an
        /// action the rig cannot perform.
        /// </summary>
        public static FieldEventAvailability Evaluate(WorldEventDefinition def, float distanceMeters,
            bool hasWinch, bool alreadyResolved)
        {
            if (!IsPlaced(def)) return FieldEventAvailability.NotPlaced;
            if (alreadyResolved) return FieldEventAvailability.AlreadyResolved;
            if (def.Type == WorldEventType.WinchObstacle && !hasWinch) return FieldEventAvailability.NeedsWinch;
            if (float.IsNaN(distanceMeters) || distanceMeters > RangeFor(def)) return FieldEventAvailability.TooFar;
            return FieldEventAvailability.Ready;
        }

        /// <summary>True when the event's prop should exist in the world right now.</summary>
        public static bool ShouldBePlaced(WorldEventDefinition def, bool alreadyResolved) =>
            IsPlaced(def) && !alreadyResolved;

        /// <summary>
        /// The catalog asset a placed prop uses. Every id here is one of the 60 verified models; the caller
        /// still resolves it through the streaming catalog, so an unknown id degrades to "no prop".
        /// </summary>
        public static string PropAssetId(WorldEventDefinition def)
        {
            if (def == null) return string.Empty;
            switch (def.Type)
            {
                case WorldEventType.WinchObstacle: return "env.forest.fallen_log_bridge";
                case WorldEventType.SupplyDrone: return "env.prop.solar_beacon_pod";
                case WorldEventType.HazardSurge: return "env.prop.creek_gauge";
                default: return string.Empty;
            }
        }

        /// <summary>True when the prop may take a collider (a log you winch is solid; a gauge is scenery).</summary>
        public static bool PropIsSolid(WorldEventDefinition def) =>
            def != null && def.Type == WorldEventType.WinchObstacle;
    }
}

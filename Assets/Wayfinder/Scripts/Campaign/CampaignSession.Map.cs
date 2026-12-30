using System.Collections.Generic;
using System;
using Wayfinder.Core;
using Wayfinder.Progression;

namespace Wayfinder.Campaign
{
    /// <summary>Exploration-map state owned by the session (§8.1, §13.4): terrain source and custom markers.</summary>
    public sealed partial class CampaignSession
    {
        IMapTerrainSource _mapTerrain;
        Func<float, float, float> _heightSampler;

        /// <summary>Up to ten player markers + route target; persisted in the save (D-027).</summary>
        public MapMarkerService MapMarkers { get; } = new MapMarkerService();

        /// <summary>
        /// Terrain used for reveal line-of-sight AND for drawing the map, so the map never shows
        /// relief the reveal ignored. Defaults to the slice greybox profile; the M3 terrain bake will
        /// supply baked heights here (KI-029). Runtime dependency only — never saved.
        /// </summary>
        public IMapTerrainSource MapTerrain
        {
            get => _mapTerrain ??= new MainlandMapTerrain(Content);
            set
            {
                _mapTerrain = value;
                _heightSampler = null;
            }
        }

        Func<float, float, float> HeightSampler => _heightSampler ??= MapTerrain.HeightAt;

        /// <summary>
        /// §8.3: the passive sensor sweep. Signals are the world's placed sites — relays, quest items,
        /// inspect targets, deliveries and routes — and the radius is the resolved
        /// <c>SignalRadiusM</c>, so Radar I (140 m) and Radar II (220 m) actually extend what pulses.
        /// Before this the stat was composed by research and read by nothing. Pure: the observer
        /// position is a parameter, so the sweep is testable without a vehicle.
        /// </summary>
        public List<SensorLoop.Reading> SensorScan(float observerX, float observerZ)
        {
            var signals = new List<SensorLoop.Signal>();
            foreach (var site in Content.Sites.Values)
                signals.Add(new SensorLoop.Signal(site.Id, site.Position.X, site.Position.Z));
            foreach (var relic in Content.Relics.Values)
            {
                if (!Discovery.HasRelic(relic.Id))
                    signals.Add(new SensorLoop.Signal(relic.Id, relic.Position.X, relic.Position.Z));
            }
            // Phase E4 (KI-069): a lost supply drone is a beacon, so the same passive sweep hears it — and
            // stops hearing it the moment it is resolved.
            foreach (var def in WorldEvents.PlacedAndUnresolved())
            {
                if (def.Type != WorldEventType.SupplyDrone) continue;
                signals.Add(new SensorLoop.Signal(def.Id, def.X, def.Z));
            }
            return SensorLoop.Scan(signals, observerX, observerZ, ResolveStats().SignalRadiusM);
        }

        /// <summary>The same sweep from the vehicle's pose; empty when parked, since there is no field.</summary>
        public List<SensorLoop.Reading> SensorScan() =>
            Expedition.IsActive
                ? SensorScan(Expedition.Pose.Position.X, Expedition.Pose.Position.Z)
                : new List<SensorLoop.Reading>();

        /// <summary>
        /// Long-press → confirm → place (§13.4). Allowed in the garage and while the map pauses an
        /// expedition. Field-progress persistence: marks the autosave dirty, never a critical save.
        /// </summary>
        public CommandResult PlaceMapMarker(float x, float z, string label, out string markerId)
        {
            var result = MapMarkers.TryAdd(x, z, label, out var marker);
            markerId = result.Success ? marker.Id : string.Empty;
            if (result.Success) _autosave.MarkDirty();
            return result;
        }

        public CommandResult RemoveMapMarker(string markerId)
        {
            var result = MapMarkers.Remove(markerId);
            if (result.Success) _autosave.MarkDirty();
            return result;
        }

        /// <summary>
        /// The authored mainland road network, when the host has one (§13.4, ISS-026).
        /// Runtime dependency only — never saved, exactly like <see cref="MapTerrain"/>.
        /// Left null in tests and in scenes without the baked routes, in which case the
        /// map falls back to its straight-line estimate (KI-030).
        /// </summary>
        public Wayfinder.World.MainlandRouteGraph Routes { get; set; }

        /// <summary>
        /// The route network this session plans over: the streamed world's graph when one
        /// was attached, otherwise the authored network shipped with the content
        /// (KI-030). Null only when the content has no routes at all.
        /// </summary>
        public Wayfinder.World.MainlandRouteGraph EnsureRoutes()
        {
            if (Routes == null && !string.IsNullOrEmpty(Content.RoutesJson))
            {
                try { Routes = Wayfinder.World.MainlandRouteGraph.FromJson(Content.RoutesJson); }
                catch (ArgumentException) { /* malformed network: stay off-road, never throw into the map */ }
            }

            // Phase E2: the authored network is also the terrain corridor source, so relief never
            // moves the ground under a road whose waypoint heights were authored against it.
            if (Routes != null) Wayfinder.World.TerrainCorridors.Bind(Routes);
            return Routes;
        }

        /// <summary>Which authored roads the player has driven (§13.4); saved with the world.</summary>
        public RouteKnowledge RouteKnowledge { get; } = new RouteKnowledge();

        /// <summary>Capability band the vehicle can drive (defaults to the light-4×4 band).</summary>
        public Wayfinder.World.CapabilityBand RouteCapabilityBand { get; set; } = Wayfinder.World.CapabilityBand.Technical;

        /// <summary>Depth the rig will wade before a flooded edge is closed to it (§7.3, 0.55 m).</summary>
        public const float WadingCeilingMeters = 0.55f;

        /// <summary>
        /// Plans a route from the player's current pose to a world point. With a road
        /// network this is a real authored route (drawn solid); without one it is the
        /// straight-line off-road estimate (drawn dashed) — the map never draws a road
        /// the vehicle cannot drive.
        /// </summary>
        public RouteEstimate EstimateRouteTo(float targetX, float targetZ)
        {
            var pose = Expedition.IsActive && Expedition.Pose.IsSet ? Expedition.Pose : ResumePose;
            var position = pose.Position;
            // The garage exposes a read-only collection; the graph queries a set.
            var unlocked = new HashSet<string>(StringComparer.Ordinal);
            foreach (var flag in Garage.InfrastructureFlags) unlocked.Add(flag);
            return RoutePlanner.Plan(EnsureRoutes(), position.X, position.Z, targetX, targetZ,
                RouteCapabilityBand, CurrentTideState, unlocked, WadingCeilingMeters, RouteKnowledge);
        }

        /// <summary>Points the dashed route line at a marker; empty clears it (§13.4 [Clear route]).</summary>
        public CommandResult SetRouteTarget(string markerId)
        {
            if ((markerId ?? string.Empty) == MapMarkers.RouteTargetId) return CommandResult.Ok();
            var result = MapMarkers.SetRouteTarget(markerId);
            if (result.Success) _autosave.MarkDirty();
            return result;
        }
    }
}

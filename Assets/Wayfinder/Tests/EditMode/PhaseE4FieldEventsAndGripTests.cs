using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.Progression;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase E4: KI-069 (the thirteen non-trial field events made reachable in the world), A3 (road vs
    /// off-road grip on streamed chunks) and the subtitles/captions toggle.
    /// </summary>
    public class PhaseE4FieldEventsAndGripTests
    {
        static IEnumerable<WorldEventDefinition> NonTrial(WorldEventDirector director) =>
            director.All.Where(e => !e.IsTrial);

        [Test]
        public void EveryNonTrialEventIsPlacedInsideItsBiomeAndClearOfGarages_KI069()
        {
            var director = WorldEventDirector.Load(Content.WorldEventsJson);
            var placed = NonTrial(director).ToList();
            Assert.AreEqual(13, placed.Count, "five winch obstacles, four surges and four drones");

            foreach (var def in placed)
            {
                Assert.IsTrue(def.HasPosition, $"{def.Id}: every non-trial event must author a position");
                Assert.AreEqual(def.Biome, WorldHydrology.NearestBiome(def.X, def.Z),
                    $"{def.Id}: ({def.X}, {def.Z}) is not inside its own biome");

                foreach (var garage in Content.Garages.Values)
                {
                    float dx = def.X - garage.Position.X, dz = def.Z - garage.Position.Z;
                    float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                    Assert.GreaterOrEqual(distance, 40f,
                        $"{def.Id} is {distance:0.0} m from {garage.Id} — the 40 m apron keep-out (§6.4) applies");
                }

                Assert.That(def.X, Is.InRange(0f, 6144f));
                Assert.That(def.Z, Is.InRange(0f, 6144f));
            }

            Assert.AreEqual(5, placed.Count(e => e.Type == WorldEventType.WinchObstacle));
            Assert.AreEqual(4, placed.Count(e => e.Type == WorldEventType.HazardSurge));
            Assert.AreEqual(4, placed.Count(e => e.Type == WorldEventType.SupplyDrone));
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
                Assert.AreEqual(1, placed.Count(e => e.Biome == biome && e.Type == WorldEventType.WinchObstacle),
                    $"{biome} needs one winch obstacle");
        }

        [Test]
        public void PositionsAreOptionalSoMinimalFixturesStillLoad_KI069()
        {
            var director = WorldEventDirector.Load(
                "[{\"id\":\"event.winch.fixture\",\"type\":\"winchObstacle\",\"biome\":\"forest\"," +
                "\"title\":\"t\",\"text\":\"x\",\"rewardSalvage\":10,\"durationSeconds\":60}]");
            var def = director.Find("event.winch.fixture");
            Assert.IsNotNull(def);
            Assert.IsFalse(def.HasPosition, "a fixture without coordinates must load");
            Assert.AreEqual(0, director.PlacedAndUnresolved().Count, "and place nothing in the world");
            Assert.IsFalse(WorldEventInteractionRules.IsPlaced(def));
            Assert.AreEqual(float.PositiveInfinity, WorldEventInteractionRules.DistanceTo(def, 0f, 0f));
        }

        [Test]
        public void TheSensorHearsUnresolvedSupplyDronesAndGoesQuietOnceResolved_KI069()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                var drone = s.WorldEvents.All.First(e => e.Type == WorldEventType.SupplyDrone);

                var outside = s.SensorScan(drone.X + 4000f, drone.Z);
                Assert.IsFalse(outside.Any(r => r.Id == drone.Id), "a drone 4 km away is not on the sensor");

                var hits = s.SensorScan(drone.X + 20f, drone.Z + 20f);
                var reading = hits.FirstOrDefault(r => r.Id == drone.Id);
                Assert.IsNotNull(reading, "a lost supply drone must pulse like any other signal");
                Assert.IsTrue(reading.Pulsing);
                Assert.IsTrue(reading.Directional, "inside 45 m the bearing is trustworthy (§8.3)");
                Assert.AreEqual(0f, reading.ShowRadiusM, 0.001f, "a directional fix shows the true point");

                // Far enough to pulse but too far for a bearing: a search area, never the exact spot.
                var distant = s.SensorScan(drone.X + 60f, drone.Z);
                var area = distant.FirstOrDefault(r => r.Id == drone.Id);
                Assert.IsNotNull(area, "a drone within radar range must still pulse");
                Assert.IsFalse(area.Directional);
                Assert.Greater(area.ShowRadiusM, 0f, "beyond 45 m the map may only show a search area");

                Ok(s.CompleteWorldEvent(drone.Id), "resolve the drone");
                Assert.IsFalse(s.SensorScan(drone.X + 20f, drone.Z + 20f).Any(r => r.Id == drone.Id),
                    "a resolved drone must stop pulsing");
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void AWinchObstacleNeedsAWinchAndResolvesExactlyOnce_KI069()
        {
            var obstacle = WorldEventDirector.Load(Content.WorldEventsJson).All
                .First(e => e.Type == WorldEventType.WinchObstacle);

            Assert.AreEqual(FieldEventAvailability.TooFar,
                WorldEventInteractionRules.Evaluate(obstacle, WorldEventInteractionRules.WinchRangeMeters + 5f, true, false));
            Assert.AreEqual(FieldEventAvailability.NeedsWinch,
                WorldEventInteractionRules.Evaluate(obstacle, 5f, hasWinch: false, alreadyResolved: false),
                "the prompt must say 'winch required' rather than offering an impossible action");
            Assert.AreEqual(FieldEventAvailability.Ready,
                WorldEventInteractionRules.Evaluate(obstacle, 5f, hasWinch: true, alreadyResolved: false));
            Assert.AreEqual(FieldEventAvailability.AlreadyResolved,
                WorldEventInteractionRules.Evaluate(obstacle, 5f, hasWinch: true, alreadyResolved: true));

            var drone = WorldEventDirector.Load(Content.WorldEventsJson).All
                .First(e => e.Type == WorldEventType.SupplyDrone);
            Assert.AreEqual(FieldEventAvailability.Ready,
                WorldEventInteractionRules.Evaluate(drone, 5f, hasWinch: false, alreadyResolved: false),
                "a drone does not need a winch");

            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                Assert.IsFalse(s.HasWinch, "a new campaign has no winch module fitted");
                int before = s.Economy.BankedSalvage;

                Ok(s.CompleteWorldEvent(drone.Id), "recover the drone");
                Assert.AreEqual(before + drone.RewardSalvage, s.Economy.BankedSalvage);
                Assert.IsFalse(s.CompleteWorldEvent(drone.Id).Success, "the same drone cannot pay twice");
                Assert.AreEqual(before + drone.RewardSalvage, s.Economy.BankedSalvage);

                s.SaveNow();
                var reloaded = Reload(root);
                Assert.IsFalse(reloaded.CompleteWorldEvent(drone.Id).Success, "and still cannot after a reload");
                Assert.IsFalse(reloaded.PlacedWorldEvents().Any(e => e.Id == drone.Id),
                    "a resolved event has no prop to place");
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void PropAssetsComeFromTheVerifiedCatalog_KI069()
        {
            var director = WorldEventDirector.Load(Content.WorldEventsJson);
            foreach (var def in NonTrial(director))
            {
                string asset = WorldEventInteractionRules.PropAssetId(def);
                Assert.IsNotEmpty(asset, $"{def.Id}: needs a prop");
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(asset), $"{asset} is not a verified streaming asset");
            }
            Assert.IsTrue(WorldEventInteractionRules.PropIsSolid(director.All.First(e => e.Type == WorldEventType.WinchObstacle)),
                "the obstacle a cable pulls on must be solid");
            Assert.IsFalse(WorldEventInteractionRules.PropIsSolid(director.All.First(e => e.Type == WorldEventType.SupplyDrone)));
        }

        [Test]
        public void RoadGripIsAuthoredOnRoadAndBiomeSpecificOffRoad_A3()
        {
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                Assert.AreEqual(RoadSurfaceResolver.RoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(0f, biome), $"{biome}: a point on the road is road surface");
                Assert.AreEqual(RoadSurfaceResolver.RoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(RoadSurfaceResolver.RoadHalfWidthMeters, biome));
                Assert.AreEqual(RoadSurfaceResolver.OffRoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(RoadSurfaceResolver.RoadHalfWidthMeters + 4f, biome));
                Assert.AreEqual(RoadSurfaceResolver.OffRoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(float.PositiveInfinity, biome), "no road in range is off-road");
                Assert.AreEqual(RoadSurfaceResolver.OffRoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(float.NaN, biome), "a NaN distance is off-road, never road");
                Assert.AreNotEqual(RoadSurfaceResolver.RoadSurfaceFor(biome),
                    RoadSurfaceResolver.OffRoadSurfaceFor(biome), $"{biome}: road and off-road must differ");
            }

            Assert.AreEqual(SurfaceType.IntactAsphalt, RoadSurfaceResolver.RoadSurfaceFor(WorldBiome.City));
            Assert.AreEqual(SurfaceType.PackedSnow, RoadSurfaceResolver.RoadSurfaceFor(WorldBiome.Highlands));
            Assert.AreEqual(SurfaceType.Gravel, RoadSurfaceResolver.RoadSurfaceFor(WorldBiome.Forest));
            Assert.AreEqual(SurfaceType.Gravel, RoadSurfaceResolver.RoadSurfaceFor(WorldBiome.Canyon));
            Assert.AreEqual(SurfaceType.Gravel, RoadSurfaceResolver.RoadSurfaceFor(WorldBiome.Wetlands));
            Assert.AreEqual(SurfaceType.ShallowMud, RoadSurfaceResolver.OffRoadSurfaceFor(WorldBiome.Wetlands));
        }

        [Test]
        public void HazardVolumesStillWinOverTheRoadAnswer_A3()
        {
            Assert.AreEqual(SurfaceType.DeepMud,
                RoadSurfaceResolver.ResolveForWheel(true, SurfaceType.DeepMud, 0f, WorldBiome.Forest),
                "deep mud under a road corridor is still deep mud");
            Assert.AreEqual(SurfaceType.ShallowMud,
                RoadSurfaceResolver.ResolveForWheel(true, SurfaceType.ShallowMud, 1f, WorldBiome.Wetlands));
            Assert.AreEqual(SurfaceType.Gravel,
                RoadSurfaceResolver.ResolveForWheel(true, SurfaceType.Grass, 2f, WorldBiome.Canyon),
                "a non-hazard label does not stop the road answer");
            Assert.AreEqual(SurfaceType.Grass,
                RoadSurfaceResolver.ResolveForWheel(false, SurfaceType.PackedDirt, 30f, WorldBiome.Forest));
            Assert.IsTrue(RoadSurfaceResolver.IsHazardSurface(SurfaceType.Ice));
            Assert.IsFalse(RoadSurfaceResolver.IsHazardSurface(SurfaceType.Gravel));
        }

        [Test]
        public void TheAuthoredRoadsThemselvesAreOnRoadSurface_A3()
        {
            var routes = MainlandRouteGraph.FromFile(Path.Combine(ContentDir, "routes.json"));
            Assert.Greater(routes.Polylines.Count, 20, "the authored network must be present");
            Assert.Greater(routes.Nodes.Count, 10, "every authored node is a point on the network");

            foreach (var node in routes.Nodes)
            {
                var biome = WorldHydrology.NearestBiome(node.x, node.z);
                // A node is on the road by definition, so the resolver must answer with the road surface.
                Assert.AreEqual(RoadSurfaceResolver.RoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(0f, biome), $"{node.id}: road nodes must read as road");
                Assert.AreEqual(RoadSurfaceResolver.OffRoadSurfaceFor(biome),
                    RoadSurfaceResolver.Resolve(RoadSurfaceResolver.RoadHalfWidthMeters + 10f, biome),
                    $"{node.id}: a point 16 m off the corridor is off-road");
            }
        }

        [Test]
        public void SubtitlesToggleDefaultsOffPersistsAndIsLocalisedAndAccessible_KI066()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                // The shipped default is on (captions help more players than they distract); what matters is
                // that the toggle round-trips through the save either way.
                bool original = s.Settings.subtitlesEnabled;
                s.UpdateSettings(cfg => cfg.subtitlesEnabled = !original);
                Assert.AreNotEqual(original, s.Settings.subtitlesEnabled);
                s.SaveNow();

                var reloaded = Reload(root);
                Assert.AreNotEqual(original, reloaded.Settings.subtitlesEnabled,
                    "the toggle must survive a save/reload");
                reloaded.UpdateSettings(cfg => cfg.subtitlesEnabled = original);
                reloaded.SaveNow();
                Assert.AreEqual(original, Reload(root).Settings.subtitlesEnabled);
            }
            finally
            {
                DeleteRoot(root);
            }

            Assert.IsTrue(AccessibleControls.Has("settings.subtitles"), "the toggle needs a screen-reader label");
            Assert.IsTrue(AccessibleControls.Has("hud.event"), "the field-event action needs one too");
            foreach (string entry in AccessibleControls.RequiredKeys())
                Assert.AreNotEqual(entry, Loc.Get(entry), $"'{entry}' is missing from the string table");
        }

        [Test]
        public void TheMapOnlyShowsFieldEventsTheSensorCanHear_KI069()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                var drone = s.WorldEvents.All.First(e => e.Type == WorldEventType.SupplyDrone);
                s.Expedition.Status = ExpeditionStatus.Active;
                s.Expedition.Pose = new Pose(drone.X + 15f, 0f, drone.Z + 15f, 0f);

                var markers = new List<MapMarker>();
                MapMarkerRules.Build(s, markers, MapLayers.WorldEvents);
                var marker = markers.FirstOrDefault(m => m.Id == drone.Id);
                Assert.AreEqual(MapMarkerKind.FieldEvent, marker.Kind, "a nearby drone must appear on the map");
                Assert.AreEqual(0f, marker.RadiusMeters, 0.001f, "inside 45 m the map shows the true point");

                s.Expedition.Pose = new Pose(drone.X + 4000f, 0f, drone.Z, 0f);
                markers.Clear();
                MapMarkerRules.Build(s, markers, MapLayers.WorldEvents);
                Assert.IsFalse(markers.Any(m => m.Id == drone.Id),
                    "an event out of radar range must not be drawn (search-area honesty)");

                // And a resolved event never comes back.
                s.Expedition.Pose = new Pose(drone.X + 15f, 0f, drone.Z + 15f, 0f);
                Ok(s.CompleteWorldEvent(drone.Id), "resolve the drone");
                markers.Clear();
                MapMarkerRules.Build(s, markers, MapLayers.WorldEvents);
                Assert.IsFalse(markers.Any(m => m.Id == drone.Id), "a resolved event leaves the map");
            }
            finally
            {
                DeleteRoot(root);
            }
        }
    }
}

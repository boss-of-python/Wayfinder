using System;
using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.Presentation;
using Wayfinder.Progression;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase C engine-free behaviour (§13.4 map pathing, §2.5 central pause):
    /// <see cref="RoutePlanner"/> chooses a real authored route or an honest off-road
    /// estimate (ISS-026), the map model and the session surface it, and
    /// <see cref="ScreenFlowController"/> owns the simulation pause (ISS-027).
    /// </summary>
    public class MapPathingAndPauseTests
    {
        const string SimpleNetwork = @"{
            ""nodes"": [
                { ""id"": ""n.a"", ""position"": { ""x"": 1024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.b"", ""position"": { ""x"": 2024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.c"", ""position"": { ""x"": 3024, ""y"": 0, ""z"": 2400 } }
            ],
            ""edges"": [
                { ""id"": ""e.ab"", ""from"": ""n.a"", ""to"": ""n.b"", ""roadClass"": ""Secondary"",
                  ""capabilityBand"": ""Demanding"", ""rawLengthMeters"": 1000,
                  ""waypoints"": [ { ""x"": 1024, ""y"": 0, ""z"": 2400 }, { ""x"": 2024, ""y"": 0, ""z"": 2400 } ] },
                { ""id"": ""e.bc"", ""from"": ""n.b"", ""to"": ""n.c"", ""roadClass"": ""Track"",
                  ""capabilityBand"": ""Technical"", ""rawLengthMeters"": 1000,
                  ""waypoints"": [ { ""x"": 2024, ""y"": 0, ""z"": 2400 }, { ""x"": 3024, ""y"": 0, ""z"": 2400 } ] }
            ]
        }";

        const string GatedNetwork = @"{
            ""nodes"": [
                { ""id"": ""n.a"", ""position"": { ""x"": 1024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.b"", ""position"": { ""x"": 3024, ""y"": 0, ""z"": 2400 } }
            ],
            ""edges"": [
                { ""id"": ""e.ab"", ""from"": ""n.a"", ""to"": ""n.b"", ""roadClass"": ""Track"",
                  ""capabilityBand"": ""ExpertOptional"", ""rawLengthMeters"": 2000,
                  ""waypoints"": [ { ""x"": 1024, ""y"": 0, ""z"": 2400 }, { ""x"": 3024, ""y"": 0, ""z"": 2400 } ] }
            ]
        }";

        const string DetourNetwork = @"{
            ""nodes"": [
                { ""id"": ""n.a"", ""position"": { ""x"": 1024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.b"", ""position"": { ""x"": 2024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.c"", ""position"": { ""x"": 3024, ""y"": 0, ""z"": 2400 } },
                { ""id"": ""n.d"", ""position"": { ""x"": 1124, ""y"": 0, ""z"": 2400 } }
            ],
            ""edges"": [
                { ""id"": ""e.ab"", ""from"": ""n.a"", ""to"": ""n.b"", ""roadClass"": ""Track"",
                  ""capabilityBand"": ""Demanding"", ""rawLengthMeters"": 1000,
                  ""waypoints"": [ { ""x"": 1024, ""y"": 0, ""z"": 2400 }, { ""x"": 2024, ""y"": 0, ""z"": 2400 } ] },
                { ""id"": ""e.bc"", ""from"": ""n.b"", ""to"": ""n.c"", ""roadClass"": ""Track"",
                  ""capabilityBand"": ""Demanding"", ""rawLengthMeters"": 1000,
                  ""waypoints"": [ { ""x"": 2024, ""y"": 0, ""z"": 2400 }, { ""x"": 3024, ""y"": 0, ""z"": 2400 } ] },
                { ""id"": ""e.ad"", ""from"": ""n.a"", ""to"": ""n.d"", ""roadClass"": ""Track"",
                  ""capabilityBand"": ""Demanding"", ""rawLengthMeters"": 4000,
                  ""waypoints"": [ { ""x"": 1024, ""y"": 0, ""z"": 2400 }, { ""x"": 3024, ""y"": 0, ""z"": 2400 },
                                    { ""x"": 1124, ""y"": 0, ""z"": 2400 } ] }
            ]
        }";

        [Test]
        public void RoutePlanner_UsesTheAuthoredNetworkWhenItIsTheSensibleChoice()
        {
            var graph = MainlandRouteGraph.FromJson(SimpleNetwork);
            var route = RoutePlanner.Plan(graph, 1034f, 2400f, 3014f, 2400f);

            Assert.IsTrue(route.HasRoad, "the network connects both endpoints");
            Assert.AreEqual("n.a", route.FromNodeId);
            Assert.AreEqual("n.c", route.ToNodeId);
            Assert.AreEqual(2020f, route.RoadMeters, 1f, "10 m leg + 1000 + 1000 + 10 m leg");
            Assert.AreEqual(route.RoadMeters, route.Meters, 0.001f, "the fuel estimate uses the driven distance");
            Assert.Greater(route.OffRoadMeters, route.Meters, "the road is shorter than straight-line × detour here");
            Assert.AreEqual(5, route.Points.Count, "start, three nodes, destination");
            Assert.AreEqual(1034f, route.Points[0].X, 0.001f);
            Assert.AreEqual(3014f, route.Points[route.Points.Count - 1].X, 0.001f);
            Assert.AreEqual(string.Empty, route.Note, "no fallback reason when the road is used");

            // The node-order path is the same one the distance came from.
            var nodes = graph.ShortestPathNodes("n.a", "n.c", CapabilityBand.Technical);
            CollectionAssert.AreEqual(new[] { "n.a", "n.b", "n.c" }, nodes);
        }

        [Test]
        public void RoutePlanner_FallsBackToAnHonestOffRoadEstimate()
        {
            var network = MainlandRouteGraph.FromJson(SimpleNetwork);

            // 1. No graph at all: straight line × detour, dashed.
            var none = RoutePlanner.Plan(null, 1024f, 2400f, 2024f, 2400f);
            Assert.IsFalse(none.HasRoad, "case 1: " + none.Note);
            Assert.AreEqual(1300f, none.Meters, 0.5f);
            Assert.AreEqual(2, none.Points.Count);
            StringAssert.Contains("no road network", none.Note);

            // 2. A route the vehicle's band cannot drive is not drawn as a road.
            var gated = MainlandRouteGraph.FromJson(GatedNetwork);
            var tooHard = RoutePlanner.Plan(gated, 1024f, 2400f, 3024f, 2400f, CapabilityBand.Technical);
            Assert.IsFalse(tooHard.HasRoad, "case 2 (expert-only edge): " + tooHard.Note);
            StringAssert.Contains("no legal route", tooHard.Note);
            var allowed = RoutePlanner.Plan(gated, 1024f, 2400f, 3024f, 2400f, CapabilityBand.ExpertOptional);
            Assert.IsTrue(allowed.HasRoad, "the same edge is legal at expert band");

            // 3. Endpoints far from the network: the road would be fiction.
            var far = RoutePlanner.Plan(network, 6000f, 6000f, 8000f, 6000f);
            Assert.IsFalse(far.HasRoad, "case 3 (far endpoints): " + far.Note);
            StringAssert.Contains("beyond the road network", far.Note);

            // 4. A road that detours wildly loses to the straight line (a long trip, so the
            //    short-trip rule below is not what rejects it).
            var detour = MainlandRouteGraph.FromJson(DetourNetwork);
            var silly = RoutePlanner.Plan(detour, 1124f, 2400f, 3024f, 2400f);
            Assert.IsFalse(silly.HasRoad, "case 4 (detour): " + silly.Note);
            StringAssert.Contains("detours too far", silly.Note);

            // 5. A short hop is never pinned to the network: walking distance is not a route.
            var hop = RoutePlanner.Plan(network, 1024f, 2400f, 1124f, 2400f);
            Assert.IsFalse(hop.HasRoad, "case 5 (short trip): " + hop.Note);
            StringAssert.Contains("too short", hop.Note);

            // 6. A genuine river-crossing detour still wins over open ground.
            var crossing = RoutePlanner.Plan(network, 1034f, 2400f, 3014f, 2400f);
            Assert.IsTrue(crossing.HasRoad, "case 6 (long trip on the network): " + crossing.Note);
        }

        [Test]
        public void Session_EstimatesRouteFromThePlayersPoseAndNeverSavesTheGraph()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                Ok(s.Depart(), "depart");
                s.Routes = MainlandRouteGraph.FromJson(SimpleNetwork);
                s.Expedition.Pose = new Pose(1024f, 0f, 2400f, 0f);

                var road = s.EstimateRouteTo(3014f, 2400f);
                Assert.IsTrue(road.HasRoad, "a session with a graph plans a road route");
                float detourOnly = RoutePlanner.Distance(1024f, 2400f, 3014f, 2400f) * RoutePlanner.OffRoadDetourFactor;
                Assert.Less(road.Meters, detourOnly);

                s.Routes = null;
                var offRoad = s.EstimateRouteTo(3014f, 2400f);
                Assert.IsFalse(offRoad.HasRoad, "without a graph the map stays honest and dashed");
                Assert.AreEqual(detourOnly, offRoad.Meters, 0.5f);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void MapModel_DrawsARoadRouteSolidOrAnOffRoadLineDashed()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                Ok(s.Depart(), "depart");
                s.Expedition.Pose = new Pose(1024f, 0f, 2400f, 0f);
                var map = new ExplorationMap(s);
                Ok(s.PlaceMapMarker(3014f, 2400f, "Waypoint", out string id), "place marker");
                Ok(s.SetRouteTarget(id), "set route");

                var withoutGraph = MapScreenModel.Build(map);
                Assert.IsTrue(withoutGraph.HasRoute);
                Assert.IsFalse(withoutGraph.RouteIsRoad, "no graph, no solid road");
                Assert.AreEqual(2, withoutGraph.RoutePoints.Count, "dashed line is just the two endpoints");
                StringAssert.Contains("dashed", withoutGraph.RouteLine);

                s.Routes = MainlandRouteGraph.FromJson(SimpleNetwork);
                var planned = MapScreenModel.Build(map);
                Assert.IsTrue(planned.RouteIsRoad, "a legal authored route follows the road");
                Assert.IsFalse(planned.RouteIsKnown, "but the player has not driven it yet");
                Assert.Greater(planned.RoutePoints.Count, 2, "the polyline follows the road nodes");
                StringAssert.Contains("not yet driven (faint)", planned.RouteLine);
                Assert.Greater(planned.RouteMeters, 0f);

                // Drive the road: standing on it is what makes it a known route (§13.4).
                CampaignTestKit.DriveTo(s, 1034f, 2400f);
                CampaignTestKit.DriveTo(s, 2024f, 2400f);
                var known = MapScreenModel.Build(map);
                Assert.IsTrue(known.RouteIsRoad);
                Assert.IsTrue(known.RouteIsKnown, "the edge under the wheels has been driven");
                StringAssert.Contains("driven before (solid)", known.RouteLine);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void CanonicalContentShipsTheRouteNetwork_AndTheSessionParsesItLazily()
        {
            // KI-030: content, Resources copy and CampaignHost all carry routes.json, so a
            // scene with no streamer still has a network to plan over.
            CollectionAssert.Contains(CampaignContent.OptionalFiles, "routes.json");
            Assert.IsTrue(Content.RoutesJson.Length > 0, "canonical content ships the route network");

            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                Assert.IsNull(s.Routes, "nothing attached yet");
                var graph = s.EnsureRoutes();
                Assert.IsNotNull(graph, "the session parses the content's routes on demand");
                Assert.AreEqual(26, graph.Polylines.Count, "the authored network");
                Assert.AreEqual(22, graph.Nodes.Count);

                // Somewhere on that network a real journey plans as a road route.
                int routable = 0;
                foreach (var a in graph.Nodes)
                    foreach (var b in graph.Nodes)
                    {
                        if (RoutePlanner.Distance(a.x, a.z, b.x, b.z) < 800f) continue;
                        if (RoutePlanner.Plan(graph, a.x, a.z, b.x, b.z).HasRoad) routable++;
                    }
                Assert.Greater(routable, 0, "distant node pairs route over the authored network");
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void RouteKnowledge_IsLearnedByDrivingAndSurvivesSaveAndReload()
        {
            string root = NewTempRoot();
            try
            {
                var saves = new SaveService(root);
                var s = NewGame(saves);
                Ok(s.Depart(), "depart");
                s.Routes = MainlandRouteGraph.FromJson(SimpleNetwork);

                // Not on the road: nothing learned.
                CampaignTestKit.DriveTo(s, 1034f, 3000f);
                Assert.AreEqual(0, s.RouteKnowledge.Count, "standing in the trees teaches no road");

                CampaignTestKit.DriveTo(s, 1034f, 2400f);
                Assert.IsTrue(s.RouteKnowledge.Knows("e.ab"), "the edge under the wheels is learned");
                Assert.IsFalse(s.RouteKnowledge.Knows("e.bc"), "the next edge is still unknown");
                CampaignTestKit.DriveTo(s, 2200f, 2400f);
                Assert.IsTrue(s.RouteKnowledge.Knows("e.bc"));

                // Saved as a stable sorted list and restored on load.
                Assert.AreEqual(SaveResultStatus.Saved, s.SaveNow().Status, "save");
                var reloaded = Reload(root);
                reloaded.Routes = MainlandRouteGraph.FromJson(SimpleNetwork);
                CollectionAssert.AreEqual(new[] { "e.ab", "e.bc" }, reloaded.RouteKnowledge.Sorted());

                // Re-baking the network drops edges that no longer exist instead of corrupting the set.
                reloaded.RouteKnowledge.Restore(new[] { "e.ab", "edge.that.was.deleted" });
                Assert.AreEqual(1, reloaded.RouteKnowledge.PruneTo(reloaded.Routes));
                Assert.AreEqual(1, reloaded.RouteKnowledge.Count);
            }
            finally
            {
                DeleteRoot(root);
            }
        }

        [Test]
        public void ScreenFlow_OwnsTheSimulationPauseAndReportsAppState()
        {
            var tokens = new PauseTokenRegistry();
            var flow = new ScreenFlowController(tokens);
            flow.Replace(ScreenFlowController.Screen.DrivingHud);
            Assert.IsFalse(flow.IsSimulationPaused);
            Assert.AreEqual(AppState.Driving, flow.AppStateForCurrentScreen);

            flow.PushModal(ScreenFlowController.Screen.MapOverlay, pauseSimulation: true);
            Assert.IsTrue(flow.IsSimulationPaused);
            Assert.IsTrue(tokens.IsPaused, "the flow holds a real pause token, not a bool");
            Assert.AreEqual(AppState.MapPaused, flow.AppStateForCurrentScreen);

            // Opening a second pausing modal must not double-free the first one's token.
            flow.PushModal(ScreenFlowController.Screen.PauseMenu, pauseSimulation: true);
            Assert.AreEqual(2, flow.HeldPauseCount);
            Assert.IsTrue(flow.TryCancel());
            Assert.IsTrue(flow.IsSimulationPaused, "still one modal open");
            Assert.IsTrue(flow.TryCancel());
            Assert.IsFalse(flow.IsSimulationPaused, "closing the map releases exactly its own token");
            Assert.IsFalse(tokens.IsPaused);
            Assert.AreEqual(AppState.Driving, flow.AppStateForCurrentScreen);

            // Replace clears every held token (screen transition, not a back press).
            flow.PushModal(ScreenFlowController.Screen.MapOverlay, pauseSimulation: true);
            flow.Replace(ScreenFlowController.Screen.GarageOverview);
            Assert.IsFalse(flow.IsSimulationPaused);
            Assert.IsFalse(tokens.IsPaused);
            Assert.AreEqual(AppState.Garage, flow.AppStateForCurrentScreen);
        }

        [Test]
        public void CampDeposit_RequiresPhysicalProximity_AndExplainsTheRefusal()
        {
            string root = NewTempRoot();
            try
            {
                var s = NewGame(new SaveService(root));
                Ok(s.Depart(), "depart");
                // A camp has to exist before it can hold anything: bring a kit and build one.
                Ok(s.Inventory.Add(CampaignSession.Cargo, new ItemStack(new ContentId("camp_kit"), 1)), "load a camp kit");
                CampaignTestKit.StandAtCamp(s, "camp.forest.b");
                Ok(s.EstablishCamp("camp.forest.b"), "establish camp B");
                Ok(s.DepositAtCamp("camp.forest.b"), "standing at the camp the deposit commits");

                // Drive far away (the real failure this guards: banking from the map).
                s.Expedition.Pose = new Pose(5000f, 0f, 5000f, 0f);
                var refusal = s.DepositAtCamp("camp.forest.b");
                Assert.IsFalse(refusal.Success, "a camp deposit is a physical action");
                Assert.AreEqual(FailureReason.TooFarAway, refusal.Reason);
                StringAssert.Contains("drive within", refusal.Detail);

                // Back at the camp: allowed again.
                CampaignTestKit.StandAtCamp(s, "camp.forest.b");
                Assert.IsTrue(s.IsWithinDepositRange("camp.forest.b", out float distance, out float radius));
                Assert.LessOrEqual(distance, radius);

                // The field prompt's own context is accepted too (it only appears in range).
                s.Expedition.Pose = new Pose(5000f, 0f, 5000f, 0f);
                s.ActiveCampContextId = "camp.forest.b";
                Assert.IsTrue(s.IsWithinDepositRange("camp.forest.b", out _, out _),
                    "the prompt context proves proximity");
                s.ActiveCampContextId = string.Empty;
            }
            finally
            {
                DeleteRoot(root);
            }
        }
    }
}

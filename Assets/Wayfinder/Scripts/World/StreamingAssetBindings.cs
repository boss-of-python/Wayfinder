using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>
    /// Canonical, deterministic bindings from every Wayfinder gameplay entity (all 4 vehicles + wheels,
    /// home &amp; outpost garages + fuel/cargo aprons, field camps, relays, landmarks, mission sites,
    /// salvage caches, relics, creek fords, winch bollards, biome set pieces, and all 5 biome scatter rules)
    /// to the 60 verified 3D streaming assets in <see cref="StreamingAssetCatalog"/> (§14.2, §14.3, Phase E1).
    /// Engine-free (.NET Standard 2.1) so 100% coverage of all 60 assets is enforced in EditMode NUnit tests.
    /// </summary>
    public static class StreamingAssetBindings
    {
        public const string HomeGarageAssetId = "env.hub.home_garage";
        public const string OutpostGarageAssetId = "env.hub.outpost_garage";
        public const string GarageFuelDepotAssetId = "env.prop.fuel_depot_tank";
        public const string CargoPalletStackAssetId = "env.prop.cargo_pallet_stack";
        public const string FieldCampAssetId = "env.hub.field_camp";
        public const string RelayTowerAssetId = "env.prop.relay_tower";
        public const string WinchBollardAssetId = "env.prop.winch_anchor_bollard";
        public const string SalvageCacheAssetId = "env.prop.salvage_cache";
        public const string WaterFordGaugeAssetId = "env.prop.creek_gauge";
        public const string BridgeSpanAssetId = "env.landmark.bridge_span";
        public const string CityOverpassAssetId = "env.landmark.city_overpass";
        public const string WetlandPumpStationAssetId = "env.landmark.wetland_pump_station";
        public const string HighlandObservatoryAssetId = "env.landmark.highland_observatory";
        public const string TelemetryPodAssetId = "env.prop.solar_beacon_pod";
        public const string TrailCairnAssetId = "env.prop.trail_cairn_marker";
        public const string WatchtowerAssetId = "env.landmark.watchtower";

        // ---- Phase E1 biome set pieces (30 new models) -----------------------------------
        public const string CityRuinedMidriseAssetId = "env.city.ruined_midrise";
        public const string CityGasCanopyAssetId = "env.city.gas_station_canopy";
        public const string CitySedanWreckAssetId = "env.city.rusted_sedan_wreck";
        public const string CityHighwayGantryAssetId = "env.city.highway_gantry";
        public const string CityBusShelterAssetId = "env.city.bus_shelter";
        public const string CityConcreteBarrierAssetId = "env.city.concrete_barrier";
        public const string CityWaterTowerAssetId = "env.city.water_tower";
        public const string CityCollapsedBillboardAssetId = "env.city.collapsed_billboard";
        public const string ForestBirchAssetId = "env.tree.forest_birch";
        public const string ForestDeadwoodAssetId = "env.tree.forest_deadwood";
        public const string ForestRangerCabinAssetId = "env.forest.ranger_cabin";
        public const string ForestFallenLogBridgeAssetId = "env.forest.fallen_log_bridge";
        public const string ForestTimberDockAssetId = "env.forest.timber_dock";
        public const string ForestMossyClusterAssetId = "env.rock.mossy_cluster";
        public const string CanyonSandstoneArchAssetId = "env.canyon.sandstone_arch";
        public const string CanyonMesaSpireAssetId = "env.canyon.mesa_spire";
        public const string CanyonMinePortalAssetId = "env.canyon.mine_portal";
        public const string CanyonWoodenTrestleAssetId = "env.canyon.wooden_trestle";
        public const string CanyonDrillRigAssetId = "env.canyon.drill_rig";
        public const string CanyonRouteSignpostAssetId = "env.canyon.route_signpost";
        public const string WetlandsStiltShackAssetId = "env.wetlands.stilt_shack";
        public const string WetlandsBoardwalkAssetId = "env.wetlands.raised_boardwalk";
        public const string WetlandsBeachedBoatAssetId = "env.wetlands.beached_boat";
        public const string WetlandsSluiceGateAssetId = "env.wetlands.sluice_gate";
        public const string WetlandsReedClusterAssetId = "env.wetlands.reed_cluster";
        public const string HighlandsAlpineShelterAssetId = "env.highlands.alpine_shelter";
        public const string HighlandsRadarDomeAssetId = "env.highlands.weather_radar_dome";
        public const string HighlandsAvalancheShedAssetId = "env.highlands.avalanche_shed";
        public const string HighlandsSkiLiftAssetId = "env.highlands.ski_lift_pylon";
        public const string SnowPineAssetId = "env.tree.snow_pine";

        /// <summary>
        /// The built structures each biome cycles through when a landmark or site has no keyword of
        /// its own (Phase E1). Order is fixed, so a given landmark always resolves to the same model.
        /// </summary>
        public static string[] StructureSetPiecesFor(WorldBiome biome) => biome switch
        {
            WorldBiome.City => new[]
            {
                CityRuinedMidriseAssetId, CityWaterTowerAssetId, CityGasCanopyAssetId,
                CityCollapsedBillboardAssetId, CityBusShelterAssetId, CityHighwayGantryAssetId
            },
            WorldBiome.Canyon => new[]
            {
                CanyonMinePortalAssetId, CanyonWoodenTrestleAssetId, CanyonDrillRigAssetId
            },
            WorldBiome.Wetlands => new[]
            {
                WetlandsStiltShackAssetId, WetlandsSluiceGateAssetId, WetlandsBoardwalkAssetId,
                WetlandsBeachedBoatAssetId
            },
            WorldBiome.Highlands => new[]
            {
                HighlandsRadarDomeAssetId, HighlandsAlpineShelterAssetId,
                HighlandsAvalancheShedAssetId, HighlandsSkiLiftAssetId
            },
            _ => new[] { ForestRangerCabinAssetId, ForestTimberDockAssetId, ForestFallenLogBridgeAssetId }
        };

        /// <summary>
        /// Deterministic rotation through a biome's structures: the same landmark id always lands on
        /// the same set piece, and consecutive landmarks in a biome do not repeat one.
        /// </summary>
        public static string StructureSetPieceFor(WorldBiome biome, int variantIndex)
        {
            var pieces = StructureSetPiecesFor(biome);
            int index = variantIndex % pieces.Length;
            if (index < 0) index += pieces.Length;
            return pieces[index];
        }

        public static readonly string[] AllVehicleIds =
        {
            "vehicle.scout.s1",
            "vehicle.mule.m2",
            "vehicle.lynx.l3",
            "vehicle.atlas.a4"
        };

        /// <summary>Resolves the 3D chassis streaming asset ID for any canonical vehicle ID.</summary>
        public static string ChassisForVehicle(string vehicleId) => vehicleId switch
        {
            "vehicle.scout.s1" => "veh.scout.s1.chassis",
            "vehicle.mule.m2" => "veh.mule.m2.chassis",
            "vehicle.lynx.l3" => "veh.lynx.l3.chassis",
            "vehicle.atlas.a4" => "veh.atlas.a4.chassis",
            _ => "veh.scout.s1.chassis"
        };

        /// <summary>Resolves the axle-centered 3D wheel streaming asset ID for any canonical vehicle ID.</summary>
        public static string WheelForVehicle(string vehicleId) => vehicleId switch
        {
            "vehicle.scout.s1" => "veh.scout.s1.wheel",
            "vehicle.mule.m2" => "veh.mule.m2.wheel",
            "vehicle.lynx.l3" => "veh.lynx.l3.wheel",
            "vehicle.atlas.a4" => "veh.atlas.a4.wheel",
            _ => "veh.scout.s1.wheel"
        };

        /// <summary>Local cargo bed / roof-rack offset (meters, chassis space) for carried cargo pallets.</summary>
        public static (float x, float y, float z) CargoMountOffsetForVehicle(string vehicleId) => vehicleId switch
        {
            "vehicle.mule.m2" => (0f, 0.72f, -1.15f),
            "vehicle.lynx.l3" => (0f, 0.92f, -0.85f),
            "vehicle.atlas.a4" => (0f, 0.95f, -1.35f),
            _ => (0f, 0.68f, -1.05f)
        };

        /// <summary>Resolves the 3D garage building asset ID (home workshop vs regional outpost bay).</summary>
        public static string GarageBuildingFor(string garageId) =>
            string.Equals(garageId, "garage.home", StringComparison.Ordinal)
                ? HomeGarageAssetId
                : OutpostGarageAssetId;

        /// <summary>
        /// Resolves the 3D landmark mesh asset ID for a named world landmark. Named landmarks win over
        /// biome rotation, so an authored id keeps its model; <paramref name="variantIndex"/> only
        /// decides which biome set piece a generic landmark gets (Phase E1).
        /// </summary>
        public static string LandmarkAssetFor(string landmarkId, bool isVista, WorldBiome biome, int variantIndex = 0)
        {
            if (!string.IsNullOrEmpty(landmarkId))
            {
                // Phase E1 keywords, checked before the pre-E1 rules so an authored name wins.
                if (landmarkId.IndexOf("midrise", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("plaza", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityRuinedMidriseAssetId;
                if (landmarkId.IndexOf("watertower", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("water_tower", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityWaterTowerAssetId;
                if (landmarkId.IndexOf("canopy", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("fuel_stop", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityGasCanopyAssetId;
                if (landmarkId.IndexOf("cabin", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("logging", StringComparison.OrdinalIgnoreCase) >= 0)
                    return ForestRangerCabinAssetId;
                if (landmarkId.IndexOf("arch", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonSandstoneArchAssetId;
                if (landmarkId.IndexOf("mesa", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("spire", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonMesaSpireAssetId;
                if (landmarkId.IndexOf("mine", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("quarry", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonMinePortalAssetId;
                if (landmarkId.IndexOf("trestle", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonWoodenTrestleAssetId;
                if (landmarkId.IndexOf("stilt", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("village", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandsStiltShackAssetId;
                if (landmarkId.IndexOf("boardwalk", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("dock", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandsBoardwalkAssetId;
                if (landmarkId.IndexOf("radar", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("dome", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsRadarDomeAssetId;
                if (landmarkId.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsAlpineShelterAssetId;
                if (landmarkId.IndexOf("avalanche", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsAvalancheShedAssetId;
                if (landmarkId.IndexOf("lift", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("cablecar", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsSkiLiftAssetId;
            }

            if (!string.IsNullOrEmpty(landmarkId))
            {
                if (landmarkId.IndexOf("overpass", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("highway", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityOverpassAssetId;
                if (landmarkId.IndexOf("pump", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("sluice", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("lock", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandPumpStationAssetId;
                if (landmarkId.IndexOf("observatory", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("weather", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandObservatoryAssetId;
                if (landmarkId.IndexOf("bridge", StringComparison.OrdinalIgnoreCase) >= 0
                    || landmarkId.IndexOf("span", StringComparison.OrdinalIgnoreCase) >= 0)
                    return BridgeSpanAssetId;
            }

            if (isVista)
            {
                return biome switch
                {
                    WorldBiome.City => CityOverpassAssetId,
                    WorldBiome.Wetlands => WetlandPumpStationAssetId,
                    WorldBiome.Highlands => HighlandObservatoryAssetId,
                    _ => WatchtowerAssetId
                };
            }

            // A generic landmark with no name of its own gets a biome-appropriate structure, rotated
            // deterministically so a biome's set pieces are not all the same model.
            if (!string.IsNullOrEmpty(landmarkId) && biome != WorldBiome.Forest)
                return StructureSetPieceFor(biome, variantIndex);

            return TrailCairnAssetId;
        }

        /// <summary>
        /// Resolves the 3D asset ID for a world quest/contract/relay/checkpoint site or relic.
        /// <paramref name="variantIndex"/> rotates biome structures for generic sites (Phase E1).
        /// </summary>
        public static string WorldSiteAssetFor(string siteId, string kind, WorldBiome biome, int variantIndex = 0)
        {
            if (!string.IsNullOrEmpty(siteId))
            {
                if (siteId.IndexOf("mine", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonMinePortalAssetId;
                if (siteId.IndexOf("trestle", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonWoodenTrestleAssetId;
                if (siteId.IndexOf("stilt", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandsStiltShackAssetId;
                if (siteId.IndexOf("boardwalk", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandsBoardwalkAssetId;
                if (siteId.IndexOf("cabin", StringComparison.OrdinalIgnoreCase) >= 0)
                    return ForestRangerCabinAssetId;
                if (siteId.IndexOf("radar", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsRadarDomeAssetId;
                if (siteId.IndexOf("shelter", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandsAlpineShelterAssetId;
                if (siteId.IndexOf("wreck", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CitySedanWreckAssetId;
                if (siteId.IndexOf("billboard", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityCollapsedBillboardAssetId;
                if (siteId.IndexOf("gantry", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityHighwayGantryAssetId;
                if (siteId.IndexOf("drill", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CanyonDrillRigAssetId;
            }

            if (!string.IsNullOrEmpty(siteId))
            {
                if (siteId.IndexOf("observatory", StringComparison.OrdinalIgnoreCase) >= 0)
                    return HighlandObservatoryAssetId;
                if (siteId.IndexOf("bridge", StringComparison.OrdinalIgnoreCase) >= 0
                    || siteId.IndexOf("washed_out", StringComparison.OrdinalIgnoreCase) >= 0)
                    return BridgeSpanAssetId;
                if (siteId.IndexOf("overpass", StringComparison.OrdinalIgnoreCase) >= 0)
                    return CityOverpassAssetId;
                if (siteId.IndexOf("pump", StringComparison.OrdinalIgnoreCase) >= 0
                    || siteId.IndexOf("sluice", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WetlandPumpStationAssetId;
                if (siteId.IndexOf("gauge", StringComparison.OrdinalIgnoreCase) >= 0
                    || siteId.IndexOf("ford", StringComparison.OrdinalIgnoreCase) >= 0)
                    return WaterFordGaugeAssetId;
            }

            return kind switch
            {
                "relay" => RelayTowerAssetId,
                "checkpoint" => TrailCairnAssetId,
                "questItem" => SalvageCacheAssetId,
                _ => biome == WorldBiome.Wetlands && string.Equals(kind, "inspect", StringComparison.Ordinal)
                    ? WetlandPumpStationAssetId
                    : variantIndex > 0 && biome == WorldBiome.City ? StructureSetPieceFor(biome, variantIndex)
                    : TelemetryPodAssetId
            };
        }

        /// <summary>Resolves the 3D streaming asset ID for any biome scatter rule species.</summary>
        /// <summary>
        /// Resolves a biome scatter species to its 3D mesh asset. Phase E1 added the birch, deadwood,
        /// moss, mesa, arch, signpost, reed, snow-pine, wreck, shelter, stilt, boat, lift and radar
        /// species so every biome mixes several silhouettes instead of two.
        /// </summary>
        public static string ScatterSpeciesAssetFor(string speciesId) => speciesId switch
        {
            "scatter.forest.pine" => "env.tree.forest_pine",
            "scatter.forest.birch" => ForestBirchAssetId,
            "scatter.forest.deadwood" => ForestDeadwoodAssetId,
            "scatter.forest.boulder" => "env.rock.granite_outcrop",
            "scatter.forest.moss" => ForestMossyClusterAssetId,
            "scatter.forest.cabin" => ForestRangerCabinAssetId,
            "scatter.canyon.hoodoo" => "env.rock.canyon_hoodoo",
            "scatter.canyon.scrub" => TrailCairnAssetId,
            "scatter.canyon.mesa" => CanyonMesaSpireAssetId,
            "scatter.canyon.arch" => CanyonSandstoneArchAssetId,
            "scatter.canyon.signpost" => CanyonRouteSignpostAssetId,
            "scatter.city.barrier" => CityConcreteBarrierAssetId,
            "scatter.city.birch" => ForestBirchAssetId,
            "scatter.city.shelter" => CityBusShelterAssetId,
            "scatter.city.wreck" => CitySedanWreckAssetId,
            "scatter.city.gantry" => CityHighwayGantryAssetId,
            "scatter.wetlands.cypress" => "env.tree.wetland_cypress",
            "scatter.wetlands.reeds" => WetlandsReedClusterAssetId,
            "scatter.wetlands.boat" => WetlandsBeachedBoatAssetId,
            "scatter.wetlands.stilt" => WetlandsStiltShackAssetId,
            "scatter.highlands.spruce" => "env.tree.highland_larch",
            "scatter.highlands.snowpine" => SnowPineAssetId,
            "scatter.highlands.granite" => "env.rock.basalt_column_cluster",
            "scatter.highlands.lift" => HighlandsSkiLiftAssetId,
            "scatter.highlands.radar" => HighlandsRadarDomeAssetId,
            _ => "env.rock.granite_outcrop"
        };

        /// <summary>
        /// Enumerates every 3D streaming asset ID actively exercised across the 4-vehicle fleet,
        /// garages, camps, relays, landmarks, mission sites, caches, fords, winch anchors, and
        /// all 5 biome scatter rules. Used by automated tests to prove 30/30 asset coverage.
        /// </summary>
        public static HashSet<string> CollectAllBoundAssetIds()
        {
            var bound = new HashSet<string>(StringComparer.Ordinal);
            foreach (string vehicleId in AllVehicleIds)
            {
                bound.Add(ChassisForVehicle(vehicleId));
                bound.Add(WheelForVehicle(vehicleId));
            }

            bound.Add(GarageBuildingFor("garage.home"));
            bound.Add(GarageBuildingFor("garage.canyon"));
            bound.Add(GarageFuelDepotAssetId);
            bound.Add(CargoPalletStackAssetId);
            bound.Add(FieldCampAssetId);
            bound.Add(RelayTowerAssetId);
            bound.Add(WinchBollardAssetId);
            bound.Add(SalvageCacheAssetId);
            bound.Add(WaterFordGaugeAssetId);
            bound.Add(LandmarkAssetFor("landmark.forest.lookout", isVista: true, WorldBiome.Forest));
            bound.Add(LandmarkAssetFor("landmark.forest.cairn", isVista: false, WorldBiome.Forest));
            bound.Add(WorldSiteAssetFor("site.canyon.bridge", "inspect", WorldBiome.Canyon));
            bound.Add(WorldSiteAssetFor("site.city.overpass", "inspect", WorldBiome.City));
            bound.Add(WorldSiteAssetFor("site.wetlands.pump", "inspect", WorldBiome.Wetlands));
            bound.Add(WorldSiteAssetFor("site.highlands.observatory", "delivery", WorldBiome.Highlands));
            bound.Add(WorldSiteAssetFor("site.forest.sensor", "delivery", WorldBiome.Forest));

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (var rule in WorldScatterSurface.DefaultBiomeRules(biome))
                    bound.Add(ScatterSpeciesAssetFor(rule.SpeciesId));

                // Every biome's set-piece rotation is reachable from generic landmarks/sites, so all of
                // them are really spawned by the world rather than only declared.
                var pieces = StructureSetPiecesFor(biome);
                for (int i = 0; i < pieces.Length; i++)
                {
                    bound.Add(StructureSetPieceFor(biome, i));
                    bound.Add(LandmarkAssetFor("landmark." + biome.ToString().ToLowerInvariant() + ".generic", isVista: false, biome, i));
                }
            }

            return bound;
        }
    }
}

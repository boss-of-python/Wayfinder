using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>One prop inside a curated biome micro-place.</summary>
    public readonly struct SetPieceProp
    {
        public readonly string AssetId;
        public readonly float OffsetX;
        public readonly float OffsetZ;
        public readonly float YawDegrees;
        public readonly float Scale;

        public SetPieceProp(string assetId, float offsetX, float offsetZ, float yawDegrees, float scale = 1f)
        {
            AssetId = assetId;
            OffsetX = offsetX;
            OffsetZ = offsetZ;
            YawDegrees = yawDegrees;
            Scale = scale;
        }
    }

    /// <summary>A curated micro-place: a named cluster of set-piece props around an authored anchor.</summary>
    public sealed class BiomeSetPiece
    {
        public string Id = string.Empty;
        public string DisplayNameKey = string.Empty;
        public WorldBiome Biome;
        public float CenterX;
        public float CenterZ;
        public float RadiusMeters;
        public readonly List<SetPieceProp> Props = new List<SetPieceProp>();
    }

    /// <summary>A prop resolved to world space, with the keep-out checks already applied.</summary>
    public readonly struct PlacedSetPieceProp
    {
        public readonly string AssetId;
        public readonly string SetPieceId;
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly float YawDegrees;
        public readonly float Scale;

        public PlacedSetPieceProp(string setPieceId, string assetId, float x, float y, float z, float yaw, float scale)
        {
            SetPieceId = setPieceId;
            AssetId = assetId;
            X = x;
            Y = y;
            Z = z;
            YawDegrees = yaw;
            Scale = scale;
        }
    }

    /// <summary>
    /// Phase E2 curated biome micro-places: nine recognizable places built from the Phase E1 models, so the
    /// five regions stop reading as procedural scatter and start having landmarks you can navigate by.
    /// <para>
    /// Engine-free and deterministic: the plans are static authored data, placement is a pure function of
    /// the plan, the terrain sampler handed in, and the keep-out predicates (road corridors and the 40 m
    /// garage aprons). Nothing here allocates per frame or touches Unity.
    /// </para>
    /// </summary>
    public static class BiomeSetPiecePlan
    {
        /// <summary>Props closer than this to an authored road edge are dropped (metres).</summary>
        public const float RoadClearanceMeters = 3f;

        /// <summary>No set-piece prop may come closer than this to a garage apron (metres, §6.4).</summary>
        public const float GarageApronMeters = 40f;

        /// <summary>Terrain slope above this drops a prop: a bus shelter on a 40° ramp is not a place (degrees).</summary>
        public const float MaxSlopeDegrees = 24f;

        static readonly List<BiomeSetPiece> Plans = BuildPlans();

        public static IReadOnlyList<BiomeSetPiece> All => Plans;

        public static BiomeSetPiece Find(string id)
        {
            for (int i = 0; i < Plans.Count; i++)
                if (string.Equals(Plans[i].Id, id, StringComparison.Ordinal)) return Plans[i];
            return null;
        }

        /// <summary>Every asset id the nine plans reference, for coverage tests.</summary>
        public static IReadOnlyCollection<string> ReferencedAssetIds()
        {
            var ids = new HashSet<string>(StringComparer.Ordinal);
            foreach (var plan in Plans)
            foreach (var prop in plan.Props)
                ids.Add(prop.AssetId);
            return ids;
        }

        /// <summary>
        /// Resolves a plan to world-space props on the given terrain. A prop is dropped when it would sit on
        /// an authored road, inside a garage apron, on ground too steep to build on, or outside the world.
        /// </summary>
        public static List<PlacedSetPieceProp> Place(
            BiomeSetPiece plan,
            Func<float, float, float> heightAt,
            Func<float, float, float> distanceToRoadEdge,
            Func<float, float, float> distanceToNearestGarage,
            Func<float, float, float> slopeDegrees = null)
        {
            if (plan == null) throw new ArgumentNullException(nameof(plan));
            if (heightAt == null) throw new ArgumentNullException(nameof(heightAt));

            var placed = new List<PlacedSetPieceProp>(plan.Props.Count);
            foreach (var prop in plan.Props)
            {
                float x = plan.CenterX + prop.OffsetX;
                float z = plan.CenterZ + prop.OffsetZ;
                if (!WorldConstants.InBounds(x, z)) continue;
                if (distanceToRoadEdge != null && distanceToRoadEdge(x, z) < RoadClearanceMeters) continue;
                if (distanceToNearestGarage != null && distanceToNearestGarage(x, z) < GarageApronMeters) continue;
                if (slopeDegrees != null && slopeDegrees(x, z) > MaxSlopeDegrees) continue;
                placed.Add(new PlacedSetPieceProp(plan.Id, prop.AssetId, x, heightAt(x, z), z,
                    prop.YawDegrees, prop.Scale));
            }
            return placed;
        }

        /// <summary>Plans whose anchor sits inside one 256 m streamer chunk.</summary>
        public static List<BiomeSetPiece> PlansInChunk(int chunkX, int chunkZ)
        {
            var found = new List<BiomeSetPiece>();
            float originX = chunkX * WorldConstants.ChunkSizeMeters;
            float originZ = chunkZ * WorldConstants.ChunkSizeMeters;
            foreach (var plan in Plans)
            {
                // A plan belongs to the chunk that contains its anchor, so it is built exactly once.
                if (plan.CenterX >= originX && plan.CenterX < originX + WorldConstants.ChunkSizeMeters &&
                    plan.CenterZ >= originZ && plan.CenterZ < originZ + WorldConstants.ChunkSizeMeters)
                    found.Add(plan);
            }
            return found;
        }

        static List<BiomeSetPiece> BuildPlans()
        {
            var plans = new List<BiomeSetPiece>();

            void Add(string id, WorldBiome biome, float x, float z, float radius,
                params SetPieceProp[] props)
            {
                var plan = new BiomeSetPiece
                {
                    Id = id,
                    DisplayNameKey = "place." + id,
                    Biome = biome,
                    CenterX = x,
                    CenterZ = z,
                    RadiusMeters = radius
                };
                plan.Props.AddRange(props);
                plans.Add(plan);
            }

            // ---- Meridian Ruins (City) ----
            Add("place.city.downtown_plaza", WorldBiome.City, 4550f, 2280f, 90f,
                new SetPieceProp("env.city.ruined_midrise", -46f, -18f, 8f),
                new SetPieceProp("env.city.ruined_midrise", 38f, 12f, 96f),
                new SetPieceProp("env.city.ruined_midrise", -6f, 54f, 190f),
                new SetPieceProp("env.city.bus_shelter", 18f, -30f, 70f),
                new SetPieceProp("env.city.collapsed_billboard", -52f, 26f, 22f),
                new SetPieceProp("env.city.rusted_sedan_wreck", 4f, -8f, 140f),
                new SetPieceProp("env.city.rusted_sedan_wreck", -28f, 40f, 320f),
                new SetPieceProp("env.city.water_tower", 62f, 44f, 0f));

            Add("place.city.collapsed_interchange", WorldBiome.City, 4860f, 2620f, 120f,
                new SetPieceProp("env.city.highway_gantry", 0f, 0f, 12f),
                new SetPieceProp("env.city.highway_gantry", 0f, 90f, 12f),
                new SetPieceProp("env.city.concrete_barrier", -22f, -14f, 0f),
                new SetPieceProp("env.city.concrete_barrier", -22f, 8f, 0f),
                new SetPieceProp("env.city.concrete_barrier", 24f, 62f, 0f),
                new SetPieceProp("env.city.rusted_sedan_wreck", 16f, 34f, 64f),
                new SetPieceProp("env.city.ruined_midrise", 84f, -40f, 210f));

            // ---- Mosswood Forest ----
            Add("place.forest.logging_camp", WorldBiome.Forest, 1260f, 2520f, 90f,
                new SetPieceProp("env.forest.ranger_cabin", 0f, 0f, 16f),
                new SetPieceProp("env.forest.timber_dock", -40f, 34f, 92f),
                new SetPieceProp("env.forest.fallen_log_bridge", 44f, -28f, 60f),
                new SetPieceProp("env.tree.forest_deadwood", -18f, -34f, 0f),
                new SetPieceProp("env.tree.forest_deadwood", 28f, 48f, 45f),
                new SetPieceProp("env.tree.forest_birch", 10f, 62f, 0f),
                new SetPieceProp("env.rock.mossy_cluster", -52f, 8f, 0f));

            Add("place.forest.fire_lookout_ridge", WorldBiome.Forest, 900f, 2100f, 80f,
                new SetPieceProp("env.landmark.watchtower", 0f, 0f, 30f),
                new SetPieceProp("env.forest.ranger_cabin", -34f, 40f, 120f),
                new SetPieceProp("env.prop.trail_cairn_marker", 14f, 22f, 0f),
                new SetPieceProp("env.tree.forest_pine", 30f, -26f, 0f),
                new SetPieceProp("env.rock.granite_outcrop", -22f, -38f, 0f));

            // ---- Redscar Canyon ----
            Add("place.canyon.sandstone_arch_crossing", WorldBiome.Canyon, 4700f, 4380f, 100f,
                new SetPieceProp("env.canyon.sandstone_arch", 0f, 0f, 74f),
                new SetPieceProp("env.canyon.route_signpost", -26f, -20f, 200f),
                new SetPieceProp("env.rock.canyon_hoodoo", 46f, 30f, 0f),
                new SetPieceProp("env.rock.canyon_hoodoo", -48f, 34f, 210f),
                new SetPieceProp("env.canyon.mesa_spire", 70f, -46f, 0f));

            Add("place.canyon.abandoned_mine_quarry", WorldBiome.Canyon, 5080f, 4760f, 110f,
                new SetPieceProp("env.canyon.mine_portal", 0f, 0f, 180f),
                new SetPieceProp("env.canyon.drill_rig", -46f, 30f, 40f),
                new SetPieceProp("env.canyon.wooden_trestle", 58f, 44f, 96f),
                new SetPieceProp("env.canyon.route_signpost", -18f, -30f, 0f),
                new SetPieceProp("env.rock.canyon_hoodoo", 40f, -34f, 0f));

            // ---- Tideglass Wetlands ----
            Add("place.wetlands.stilt_fishing_village", WorldBiome.Wetlands, 3200f, 700f, 100f,
                new SetPieceProp("env.wetlands.stilt_shack", 0f, 0f, 20f),
                new SetPieceProp("env.wetlands.stilt_shack", 54f, -26f, 140f),
                new SetPieceProp("env.wetlands.stilt_shack", -46f, 30f, 250f),
                new SetPieceProp("env.wetlands.raised_boardwalk", 26f, 18f, 30f),
                new SetPieceProp("env.wetlands.raised_boardwalk", -20f, -12f, 210f),
                new SetPieceProp("env.wetlands.beached_boat", -60f, -36f, 68f),
                new SetPieceProp("env.wetlands.sluice_gate", 74f, 40f, 0f),
                new SetPieceProp("env.wetlands.reed_cluster", 10f, 40f, 0f));

            // ---- Frostline Highlands ----
            Add("place.highlands.cable_car_outpost", WorldBiome.Highlands, 1900f, 5050f, 110f,
                new SetPieceProp("env.highlands.alpine_shelter", 0f, 0f, 12f),
                new SetPieceProp("env.highlands.ski_lift_pylon", -40f, 46f, 0f),
                new SetPieceProp("env.highlands.ski_lift_pylon", -58f, 108f, 0f),
                new SetPieceProp("env.highlands.avalanche_shed", 44f, 26f, 120f),
                new SetPieceProp("env.tree.snow_pine", 30f, -30f, 0f),
                new SetPieceProp("env.tree.snow_pine", -24f, -26f, 0f));

            Add("place.highlands.observatory_summit", WorldBiome.Highlands, 1680f, 5420f, 120f,
                new SetPieceProp("env.highlands.weather_radar_dome", 0f, 0f, 0f),
                new SetPieceProp("env.landmark.highland_observatory", 40f, 26f, 90f),
                new SetPieceProp("env.highlands.alpine_shelter", -46f, 34f, 200f),
                new SetPieceProp("env.highlands.avalanche_shed", 22f, -44f, 20f),
                new SetPieceProp("env.prop.trail_cairn_marker", -20f, -20f, 0f));

            return plans;
        }
    }
}

using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>Building/object part families instanced at LEVEL 1 (prompt 2).
    /// Each (part, LOD) pair is one InstancedMesh in the Unity view.</summary>
    public enum InstancePart
    {
        WallPanel = 0,
        WindowFrame = 1,
        Ledge = 2,
        Balcony = 3,
        Pipe = 4,
        LampPole = 5,
        LampHead = 6,
        SignPanel = 7,
        WireSegment = 8,
        DoorPanel = 9,
        Cornice = 10,
    }

    /// <summary>Three layers of depth (prompt 2): detailed near, simpler behind,
    /// plain silhouettes far away.</summary>
    public enum InstanceLod
    {
        Near = 0,
        Mid = 1,
        Far = 2,
    }

    /// <summary>One placed copy. Local axes: ScaleX runs along the street,
    /// ScaleY is up, ScaleZ is depth (toward/away from the road). No colliders
    /// are ever created for these (the Unity view draws them only) — nothing
    /// may block the path or the camera (prompt 2).</summary>
    public readonly struct InstancePlacement
    {
        public readonly InstancePart Part;
        public readonly InstanceLod Lod;
        public readonly int SequenceIndex;
        public readonly int SlotIndex;
        public readonly int Side; // -1 / +1 side of the road centreline
        public readonly float X;
        public readonly float Y;
        public readonly float Z;
        public readonly float YawDegrees;
        public readonly float ScaleX;
        public readonly float ScaleY;
        public readonly float ScaleZ;
        public readonly float TintR;
        public readonly float TintG;
        public readonly float TintB;
        /// <summary>Only near-camera solid parts get rounded (bevelled) edges (prompt 2).</summary>
        public readonly bool RoundedEdges;
        /// <summary>Windows/lamps/signs that are lit (LEVEL 6 emissives; about half the windows stay dark).</summary>
        public readonly bool EmissiveLit;

        public InstancePlacement(InstancePart part, InstanceLod lod, int sequenceIndex, int slotIndex, int side,
            float x, float y, float z, float yawDegrees, float scaleX, float scaleY, float scaleZ,
            float tintR, float tintG, float tintB, bool roundedEdges, bool emissiveLit)
        {
            Part = part;
            Lod = lod;
            SequenceIndex = sequenceIndex;
            SlotIndex = slotIndex;
            Side = side;
            X = x;
            Y = y;
            Z = z;
            YawDegrees = yawDegrees;
            ScaleX = scaleX;
            ScaleY = scaleY;
            ScaleZ = scaleZ;
            TintR = tintR;
            TintG = tintG;
            TintB = tintB;
            RoundedEdges = roundedEdges;
            EmissiveLit = emissiveLit;
        }

        public float DistanceTo(float ax, float az)
        {
            float dx = X - ax;
            float dz = Z - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }
    }

    /// <summary>Inputs for one avenue. Wayfinder substitution: the sheet's
    /// [a big city avenue] is Meridian Ruins (biome.city) frontage along a road
    /// edge, generated with the same seeded rules wherever the world baker asks
    /// for a built-up street (garages/outposts reuse the same part families).</summary>
    public sealed class AvenuePlanParams
    {
        public ulong Seed { get; }
        /// <summary>Road centreline start (x,z).</summary>
        public float OriginX { get; }
        public float OriginZ { get; }
        /// <summary>Road centreline end (x,z); direction/length are derived.</summary>
        public float EndX { get; }
        public float EndZ { get; }
        public float RoadHalfWidthMeters { get; }
        /// <summary>Building facade distance from the centreline (road half-width + pavement).</summary>
        public float FrontageMeters { get; }
        public float SlotWidthMeters { get; }
        public float LampSpacingMeters { get; }
        /// <summary>Camera/vehicle anchor the LOD rings are measured from.</summary>
        public float AnchorX { get; }
        public float AnchorZ { get; }
        public float NearLodMeters { get; }
        public float MidLodMeters { get; }
        public float GroundYMeters { get; }

        public AvenuePlanParams(ulong seed, float originX, float originZ, float endX, float endZ,
            float roadHalfWidthMeters = 6f, float frontageMeters = 9f, float slotWidthMeters = 13f,
            float lampSpacingMeters = 18f, float anchorX = 0f, float anchorZ = 0f,
            float nearLodMeters = 60f, float midLodMeters = 180f, float groundYMeters = 0f)
        {
            Seed = seed;
            OriginX = originX;
            OriginZ = originZ;
            EndX = endX;
            EndZ = endZ;
            RoadHalfWidthMeters = roadHalfWidthMeters;
            FrontageMeters = frontageMeters;
            SlotWidthMeters = slotWidthMeters;
            LampSpacingMeters = lampSpacingMeters;
            AnchorX = anchorX;
            AnchorZ = anchorZ;
            NearLodMeters = nearLodMeters;
            MidLodMeters = midLodMeters;
            GroundYMeters = groundYMeters;
            Validate();
        }

        public float LengthMeters
        {
            get
            {
                float dx = EndX - OriginX;
                float dz = EndZ - OriginZ;
                return (float)Math.Sqrt(dx * dx + dz * dz);
            }
        }

        public void Validate()
        {
            if (LengthMeters <= 0f || float.IsNaN(LengthMeters)) throw new ArgumentException("avenue needs a non-degenerate centreline");
            if (RoadHalfWidthMeters <= 0f) throw new ArgumentException("road half width must be positive");
            if (FrontageMeters <= RoadHalfWidthMeters + 0.5f) throw new ArgumentException("frontage must clear the road plus pavement");
            if (SlotWidthMeters <= 0f) throw new ArgumentException("slot width must be positive");
            if (LampSpacingMeters <= 0f) throw new ArgumentException("lamp spacing must be positive");
            if (NearLodMeters <= 0f || MidLodMeters <= NearLodMeters) throw new ArgumentException("LOD rings must be positive and ordered");
        }
    }

    /// <summary>The generated plan: every copy, its counts, and its draw-call
    /// estimate (one InstancedMesh per (part, LOD) group).</summary>
    public sealed class ProceduralInstancePlan
    {
        public AvenuePlanParams Params { get; }
        public List<InstancePlacement> Placements { get; }

        public ProceduralInstancePlan(AvenuePlanParams parms, List<InstancePlacement> placements)
        {
            Params = parms;
            Placements = placements;
        }

        public int TotalInstances => Placements.Count;

        public int Count(InstancePart part, InstanceLod lod)
        {
            int n = 0;
            for (int i = 0; i < Placements.Count; i++)
                if (Placements[i].Part == part && Placements[i].Lod == lod) n++;
            return n;
        }

        public int CountPart(InstancePart part)
        {
            int n = 0;
            for (int i = 0; i < Placements.Count; i++)
                if (Placements[i].Part == part) n++;
            return n;
        }

        /// <summary>Distinct (part, LOD) groups — one InstancedMesh each.</summary>
        public int DrawCallGroups
        {
            get
            {
                var groups = new HashSet<int>();
                for (int i = 0; i < Placements.Count; i++)
                    groups.Add((int)Placements[i].Part * 16 + (int)Placements[i].Lod);
                return groups.Count;
            }
        }

        /// <summary>Real draw batches when each InstancedMesh draw is capped at
        /// <paramref name="maxInstancesPerDraw"/> matrices (Unity's practical limit).</summary>
        public int DrawBatches(int maxInstancesPerDraw = 1023)
        {
            if (maxInstancesPerDraw <= 0) throw new ArgumentOutOfRangeException(nameof(maxInstancesPerDraw));
            var counts = new Dictionary<int, int>();
            for (int i = 0; i < Placements.Count; i++)
            {
                int key = (int)Placements[i].Part * 16 + (int)Placements[i].Lod;
                int c;
                counts.TryGetValue(key, out c);
                counts[key] = c + 1;
            }
            int batches = 0;
            foreach (var kv in counts)
                batches += (kv.Value + maxInstancesPerDraw - 1) / maxInstancesPerDraw;
            return batches;
        }

        public List<InstancePlacement> OfPart(InstancePart part)
        {
            var list = new List<InstancePlacement>();
            for (int i = 0; i < Placements.Count; i++)
                if (Placements[i].Part == part) list.Add(Placements[i]);
            return list;
        }
    }

    /// <summary>
    /// Seeded procedural placement (prompt 2). Fixed draw order per building so
    /// inserting one building never renumbers another's copies. Layout follows
    /// how a real street is built: lamps in regular lines along the road edges,
    /// pipes running down walls, signs above doors, ledges under window rows,
    /// wires sagging between lamp heads.
    /// </summary>
    public static class ProceduralInstancePlanner
    {
        public static ProceduralInstancePlan PlanAvenue(AvenuePlanParams p)
        {
            if (p == null) throw new ArgumentNullException(nameof(p));
            p.Validate();

            float dx = p.EndX - p.OriginX;
            float dz = p.EndZ - p.OriginZ;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            float dirX = dx / len, dirZ = dz / len;
            float nX = -dirZ, nZ = dirX; // left normal
            // Local X (scale width) aligns with the street direction:
            float yawDeg = (float)(Math.Atan2(-dirZ, dirX) * 180.0 / Math.PI);

            var placements = new List<InstancePlacement>();
            int sequence = 0;

            // Local helper: point at (along s from origin, lateral offset signed along +n).
            void World(float s, float lateral, out float wx, out float wz)
            {
                wx = p.OriginX + dirX * s + nX * lateral;
                wz = p.OriginZ + dirZ * s + nZ * lateral;
            }

            void Add(InstancePart part, int slot, int side, float s, float lateral,
                float y, float sx, float sy, float sz, float tint, bool emissiveLit, float yawJitterDegrees = 0f)
            {
                World(s, lateral, out float wx, out float wz);
                float dist = Distance(wx, wz, p.AnchorX, p.AnchorZ);
                if (dist < 2.0f) return; // never inside the camera near plane
                float lateralAbs = Math.Abs(lateral);
                if (lateralAbs < p.RoadHalfWidthMeters + 0.4f) return; // never in the road corridor
                InstanceLod lod = dist <= p.NearLodMeters ? InstanceLod.Near
                    : (dist <= p.MidLodMeters ? InstanceLod.Mid : InstanceLod.Far);
                if (lod == InstanceLod.Far && IsDetailPart(part)) return; // silhouettes only
                bool rounded = lod == InstanceLod.Near && IsSolidPart(part);
                float tr, tg, tb;
                BaseTint(part, out tr, out tg, out tb);
                placements.Add(new InstancePlacement(part, lod, sequence++, slot, side,
                    wx, p.GroundYMeters + y, wz, yawDeg + yawJitterDegrees, sx, sy, sz,
                    MathUtil.Clamp01(tr * tint), MathUtil.Clamp01(tg * tint), MathUtil.Clamp01(tb * tint),
                    rounded, emissiveLit));
            }

            // --- Buildings, both sides ---
            int[] sides = { -1, 1 };
            for (int sideIndex = 0; sideIndex < sides.Length; sideIndex++)
            {
                int side = sides[sideIndex];
                float sCursor = 0f;
                int slot = 0;
                while (sCursor < len - 2f)
                {
                    ulong buildingSeed = StableHash.CandidateSeed(p.Seed,
                        slot * 131 + (sideIndex * 1000003) + 17);
                    var rng = new StableRandom(buildingSeed);
                    // Fixed draw order (documented; changing it reshuffles every building):
                    float width = p.SlotWidthMeters * rng.Range(0.8f, 1.25f);
                    int floors = rng.Range(2, 6); // 2..5
                    float floorHeight = rng.Range(3.0f, 3.6f);
                    float tint = rng.Range(0.85f, 1.15f);
                    float yawJitter = rng.Range(-0.4f, 0.4f); // buildings sit square to the street, never perfectly
                    float doorAlong = rng.Range(0.25f, 0.75f); // fraction of width
                    bool hasSign = rng.Chance(0.65);
                    bool signLit = rng.Chance(0.7);
                    bool secondPipe = rng.Chance(0.5);

                    float sCentre = sCursor + width * 0.5f;
                    float totalHeight = floors * floorHeight;
                    float facade = side * p.FrontageMeters;

                    // Facade parts, floor by floor.
                    for (int f = 0; f < floors; f++)
                    {
                        float floorBase = f * floorHeight;
                        Add(InstancePart.WallPanel, slot, side, sCentre, facade,
                            floorBase + floorHeight * 0.5f, width, floorHeight * 0.98f, 0.35f, tint, false, yawJitter);

                        // Ledges under the window row.
                        Add(InstancePart.Ledge, slot, side, sCentre, facade - side * 0.10f,
                            floorBase + 0.95f, width * 0.92f, 0.12f, 0.25f, tint, false, yawJitter);

                        // Window grid.
                        int cols = Math.Max(1, (int)Math.Round(width / 2.8f));
                        for (int c = 0; c < cols; c++)
                        {
                            float windowChance = rng.NextFloat();
                            if (windowChance < 0.15f) continue; // blank bay
                            float frac = cols == 1 ? 0.5f : (float)c / (cols - 1);
                            float ws = sCursor + width * (0.12f + 0.76f * frac);
                            bool lit = rng.Chance(0.5f); // about half the windows stay dark (prompt 7)
                            Add(InstancePart.WindowFrame, slot, side, ws, facade - side * 0.22f,
                                floorBase + 1.7f, 1.4f, 1.6f, 0.08f, tint, lit, yawJitter);
                        }

                        // Balconies occasionally.
                        bool balcony = rng.Chance(0.30f);
                        if (balcony)
                        {
                            float bs = sCursor + width * rng.Range(0.3f, 0.7f);
                            Add(InstancePart.Balcony, slot, side, bs, facade - side * 0.70f,
                                floorBase + 0.9f, 2.2f, 0.15f, 1.1f, tint, false, yawJitter);
                        }
                    }

                    // Cornice crowning the facade.
                    Add(InstancePart.Cornice, slot, side, sCentre, facade - side * 0.15f,
                        totalHeight + 0.15f, width + 0.3f, 0.3f, 0.6f, tint, false, yawJitter);

                    // Pipes run down the walls (vertical, at the building edges).
                    Add(InstancePart.Pipe, slot, side, sCursor + 0.4f, facade - side * 0.12f,
                        totalHeight * 0.5f, 0.14f, totalHeight, 0.14f, tint, false, yawJitter);
                    if (secondPipe)
                        Add(InstancePart.Pipe, slot, side, sCursor + width - 0.4f, facade - side * 0.12f,
                            totalHeight * 0.5f, 0.14f, totalHeight, 0.14f, tint, false, yawJitter);

                    // Door + sign above the door.
                    float doorS = sCursor + width * doorAlong;
                    Add(InstancePart.DoorPanel, slot, side, doorS, facade - side * 0.20f,
                        1.1f, 1.1f, 2.2f, 0.10f, tint, false, yawJitter);
                    if (hasSign)
                        Add(InstancePart.SignPanel, slot, side, doorS, facade - side * 0.28f,
                            2.9f, 2.4f, 0.6f, 0.08f, tint, signLit, yawJitter);

                    sCursor += width;
                    slot++;
                }
            }

            // --- Lamps stand in a line along both road edges ---
            var lampHeadsBySide = new Dictionary<int, List<InstancePlacement>>();
            for (int sideIndex = 0; sideIndex < sides.Length; sideIndex++)
            {
                int side = sides[sideIndex];
                var heads = new List<InstancePlacement>();
                lampHeadsBySide[side] = heads;
                float lateral = side * (p.RoadHalfWidthMeters + 1.0f);
                int lampIndex = 0;
                for (float s = p.LampSpacingMeters * 0.5f; s < len; s += p.LampSpacingMeters, lampIndex++)
                {
                    // Tiny seeded jitter along the line only — the row stays a row.
                    var lampRng = new StableRandom(StableHash.CandidateSeed(p.Seed, 700001 + lampIndex * 31 + sideIndex));
                    float jitter = lampRng.Range(-0.3f, 0.3f);
                    Add(InstancePart.LampPole, 100000 + lampIndex, side, s + jitter, lateral,
                        2.6f, 0.12f, 5.2f, 0.12f, 1.0f, false);
                    int before = placements.Count;
                    Add(InstancePart.LampHead, 100000 + lampIndex, side, s + jitter, lateral - side * 0.3f,
                        5.2f, 0.5f, 0.18f, 0.28f, 1.0f, true);
                    if (placements.Count > before) heads.Add(placements[placements.Count - 1]);
                }
            }

            // --- Wires sag between consecutive lamp heads on each side ---
            for (int sideIndex = 0; sideIndex < sides.Length; sideIndex++)
            {
                int side = sides[sideIndex];
                var heads = lampHeadsBySide[side];
                for (int i = 0; i + 1 < heads.Count; i++)
                {
                    var a = heads[i];
                    var b = heads[i + 1];
                    float span = Distance(a.X, a.Z, b.X, b.Z);
                    if (span <= 0f) continue;
                    for (int seg = 0; seg < 3; seg++)
                    {
                        float t0 = seg / 3f;
                        float t1 = (seg + 1) / 3f;
                        float tm = (t0 + t1) * 0.5f;
                        float sag = 0.6f * 4f * tm * (1f - tm); // parabola, max 0.6 m at mid-span
                        float wx = a.X + (b.X - a.X) * tm;
                        float wy = a.Y + (b.Y - a.Y) * tm - sag;
                        float wz = a.Z + (b.Z - a.Z) * tm;
                        float dist = Distance(wx, wz, p.AnchorX, p.AnchorZ);
                        if (dist < 2.0f) continue;
                        if (dist > p.MidLodMeters) continue; // wires are a near/mid detail
                        // Re-express in (s, lateral) by projecting back onto the centreline frame.
                        float relX = wx - p.OriginX;
                        float relZ = wz - p.OriginZ;
                        float along = relX * dirX + relZ * dirZ;
                        float lat = relX * nX + relZ * nZ;
                        if (Math.Abs(lat) < p.RoadHalfWidthMeters + 0.4f) continue;
                        placements.Add(new InstancePlacement(InstancePart.WireSegment,
                            dist <= p.NearLodMeters ? InstanceLod.Near : InstanceLod.Mid,
                            sequence++, 200000 + i * 3 + seg, side, wx, wy, wz, yawDeg,
                            span / 3f, 0.04f, 0.04f, 0.25f, 0.25f, 0.25f, false, false));
                        _ = along; // along is implicit in wx/wz
                    }
                }
            }

            return new ProceduralInstancePlan(p, placements);
        }

        static float Distance(float ax, float az, float bx, float bz)
        {
            float dx = ax - bx;
            float dz = az - bz;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        static bool IsDetailPart(InstancePart part)
        {
            return part == InstancePart.WindowFrame || part == InstancePart.Ledge ||
                   part == InstancePart.Balcony || part == InstancePart.SignPanel ||
                   part == InstancePart.Pipe || part == InstancePart.WireSegment ||
                   part == InstancePart.DoorPanel || part == InstancePart.LampPole;
        }

        static bool IsSolidPart(InstancePart part)
        {
            return part == InstancePart.WallPanel || part == InstancePart.Cornice ||
                   part == InstancePart.Balcony || part == InstancePart.LampPole ||
                   part == InstancePart.LampHead;
        }

        static void BaseTint(InstancePart part, out float r, out float g, out float b)
        {
            switch (part)
            {
                case InstancePart.WallPanel: r = 0.62f; g = 0.58f; b = 0.52f; break;
                case InstancePart.WindowFrame: r = 0.12f; g = 0.16f; b = 0.20f; break;
                case InstancePart.Ledge: r = 0.55f; g = 0.52f; b = 0.46f; break;
                case InstancePart.Balcony: r = 0.40f; g = 0.38f; b = 0.34f; break;
                case InstancePart.Pipe: r = 0.30f; g = 0.32f; b = 0.33f; break;
                case InstancePart.LampPole: r = 0.18f; g = 0.19f; b = 0.20f; break;
                case InstancePart.LampHead: r = 1.00f; g = 0.85f; b = 0.60f; break;
                case InstancePart.SignPanel: r = 0.70f; g = 0.25f; b = 0.15f; break;
                case InstancePart.DoorPanel: r = 0.25f; g = 0.20f; b = 0.16f; break;
                case InstancePart.Cornice: r = 0.58f; g = 0.54f; b = 0.48f; break;
                default: r = 0.5f; g = 0.5f; b = 0.5f; break;
            }
        }

        /// <summary>Lateral distance of a placement from the road centreline segment
        /// (for clearance assertions in tests/tools).</summary>
        public static float LateralDistanceFromCentreline(AvenuePlanParams p, float x, float z)
        {
            float dx = p.EndX - p.OriginX;
            float dz = p.EndZ - p.OriginZ;
            float len = (float)Math.Sqrt(dx * dx + dz * dz);
            float dirX = dx / len, dirZ = dz / len;
            float nX = -dirZ, nZ = dirX;
            float relX = x - p.OriginX;
            float relZ = z - p.OriginZ;
            float along = relX * dirX + relZ * dirZ;
            float clampedAlong = MathUtil.Clamp(along, 0f, len);
            float closestX = p.OriginX + dirX * clampedAlong;
            float closestZ = p.OriginZ + dirZ * clampedAlong;
            float ddx = x - closestX;
            float ddz = z - closestZ;
            _ = nX; _ = nZ;
            return (float)Math.Sqrt(ddx * ddx + ddz * ddz);
        }
    }
}

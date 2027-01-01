using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>What one wildlife instance is.</summary>
    public enum WildlifeKind
    {
        None = 0,
        /// <summary>A hawk or crow wheeling in a thermal.</summary>
        CirclingBird,
        /// <summary>A bird on a fence post or rock that lifts off when something comes close.</summary>
        PerchedBird,
        /// <summary>A drifting cluster of fireflies after dusk.</summary>
        Firefly
    }

    /// <summary>One instance's state. Position is world-space metres; the orbit fields are the bird's thermal.</summary>
    public struct WildlifeInstance
    {
        public WildlifeKind Kind;
        public float X;
        public float Y;
        public float Z;
        /// <summary>Orbit angle in radians (circling birds) or drift phase (fireflies).</summary>
        public float Angle;
        public float RadiusMeters;
        public float HeightMeters;
        /// <summary>Radians per second around the thermal.</summary>
        public float AngularSpeed;
        public float Phase;
        public float FlapHz;
        /// <summary>0 = perched/resting, 1 = fully startled and climbing.</summary>
        public float Startle;
        public bool Perched;

        public bool Alive => Kind != WildlifeKind.None;

        public override string ToString() =>
            Kind + " (" + X.ToString("0.0") + ", " + Y.ToString("0.0") + ", " + Z.ToString("0.0") + ")" +
            " startle=" + Startle.ToString("0.00") + (Perched ? " perched" : string.Empty);
    }

    /// <summary>
    /// Phase H3, part B: pooled ambient wildlife, engine-free and deterministic.
    ///
    /// Twenty-four instances at most on a phone (up to <see cref="WildlifeFlock.MaxCapacity"/> when the desktop
    /// split is active), no colliders, no physics, no allocation after construction. Three behaviours,
    /// all of them things a player can actually notice:
    /// <list type="bullet">
    /// <item><b>circling birds</b> wheel around thermal centres at a slow, constant angular speed with a gentle
    /// vertical drift — a forest, canyon and highland sky with nothing moving in it reads as a diorama;</item>
    /// <item><b>perched birds</b> sit still until the rig comes within <see cref="StartleProximityMeters"/> — or
    /// until the horn sounds within <see cref="HornStartleMeters"/>, which is deliberately a much larger radius,
    /// so honking at a bird you cannot reach still spooks it — and then lift away in an arc;</item>
    /// <item><b>fireflies</b> replace the birds over the wetlands after dusk, drifting slowly in clusters.</item>
    /// </list>
    ///
    /// Everything is seeded through <see cref="StableRandom"/>, so the same seed lays out the same flock and the
    /// same sequence of steps produces the same positions — the capture contract applies to wildlife too.
    /// </summary>
    public sealed class WildlifeFlock
    {
        /// <summary>Lowest LEVEL that draws any wildlife (Phase H3).</summary>
        public const int MinimumLevel = 5;
        /// <summary>Mobile instance cap for the whole field — the authored ceiling.</summary>
        public const int Capacity = 24;
        /// <summary>
        /// Largest flock any platform may field (Phase H4: 48 on a desktop). Buffers are allocated once at this
        /// size; <see cref="CapacityLimit"/> decides how many are actually alive.
        /// </summary>
        public const int MaxCapacity = 48;
        /// <summary>A rig this close lifts a perched bird.</summary>
        public const float StartleProximityMeters = 22f;
        /// <summary>The horn is heard this far.</summary>
        public const float HornStartleMeters = 45f;
        /// <summary>Seconds for a startled bird to reach full lift.</summary>
        public const float LiftSeconds = 1.6f;
        /// <summary>Upward speed once startled, metres per second.</summary>
        public const float LiftSpeedMetersPerSecond = 4.5f;
        /// <summary>Thermal orbit bounds.</summary>
        public const float RadiusMinMeters = 12f;
        public const float RadiusMaxMeters = 34f;
        public const float HeightMinMeters = 9f;
        public const float HeightMaxMeters = 26f;
        /// <summary>Wingbeat range, Hz.</summary>
        public const float FlapMinHz = 2.6f;
        public const float FlapMaxHz = 4.2f;
        /// <summary>Wetlands firefly cluster size.</summary>
        public const int FireflyCount = 24;

        readonly WildlifeInstance[] _instances = new WildlifeInstance[MaxCapacity];
        int _count;

        /// <summary>
        /// Platform pool set by the view (Phase H4): 24 on a phone, up to <see cref="MaxCapacity"/> on a
        /// desktop. The biome's authored count is scaled by how much bigger the pool is, so a desktop fields
        /// twice the wildlife of a phone in the same biome — never more than the pool, never less than the
        /// authored count on the reference (mobile) pool.
        /// </summary>
        public int CapacityLimit
        {
            get => _capacityLimit;
            set => _capacityLimit = value <= 0 ? 1 : (value > MaxCapacity ? MaxCapacity : value);
        }

        int _capacityLimit = Capacity;
        WorldBiome _biome = WorldBiome.Forest;
        bool _night;
        ulong _seed;

        public int Count => _count;
        public int StartledCount { get; private set; }
        public WorldBiome Biome => _biome;
        public WildlifeKind ActiveKind { get; private set; } = WildlifeKind.None;

        /// <summary>
        /// How many instances a pool of <paramref name="capacity"/> should carry: the authored count scaled by
        /// how much bigger the pool is than the reference <see cref="Capacity"/>, rounded, and never above
        /// either the pool or <see cref="MaxCapacity"/>.
        /// </summary>
        public static int CountForCapacity(WorldBiome biome, bool night, int capacity)
        {
            int pool = capacity <= 0 ? 0 : (capacity > MaxCapacity ? MaxCapacity : capacity);
            int authored = CountFor(biome, night);
            int scaled = (int)Math.Round(authored * ((float)pool / Capacity));
            return Math.Min(pool, scaled);
        }

        /// <summary>How many instances this biome/time combination should carry (never above <see cref="Capacity"/>).</summary>
        public static int CountFor(WorldBiome biome, bool night)
        {
            if (biome == WorldBiome.Wetlands && night) return FireflyCount;
            if (biome == WorldBiome.Wetlands) return 6;    // a few waders by day
            if (biome == WorldBiome.City) return 4;        // pigeons, not a wilderness
            return 12;
        }

        /// <summary>How many of them start perched.</summary>
        public static int PerchedCountFor(WorldBiome biome, bool night)
        {
            if (biome == WorldBiome.Wetlands && night) return 0;
            if (biome == WorldBiome.Wetlands) return 3;
            if (biome == WorldBiome.City) return 2;
            return 4;
        }

        /// <summary>Which kind instance <paramref name="index"/> is for a biome and time of day.</summary>
        public static WildlifeKind KindFor(WorldBiome biome, int index, bool night) =>
            KindFor(biome, index, night, CountFor(biome, night));

        /// <summary>
        /// Kind for one index of a flock actually carrying <paramref name="count"/> instances — the platform pool
        /// can make that count larger than the authored one, and the extra birds have to be real birds rather
        /// than <see cref="WildlifeKind.None"/> holes in the flock.
        /// </summary>
        public static WildlifeKind KindFor(WorldBiome biome, int index, bool night, int count)
        {
            if (biome == WorldBiome.Wetlands && night) return WildlifeKind.Firefly;
            int perched = PerchedCountFor(biome, night);
            if (index < perched) return WildlifeKind.PerchedBird;
            return index < count ? WildlifeKind.CirclingBird : WildlifeKind.None;
        }

        /// <summary>
        /// Lays the flock out around a centre. Deterministic for a seed: the same seed produces the same thermal
        /// radii, phases and perched positions.
        /// </summary>
        public void Reset(ulong seed, WorldBiome biome, bool night, float centreX, float centreZ)
        {
            _seed = seed;
            _biome = biome;
            _night = night;
            StartledCount = 0;
            ActiveKind = biome == WorldBiome.Wetlands && night ? WildlifeKind.Firefly : WildlifeKind.CirclingBird;
            var random = new StableRandom(seed);
            int wanted = CountForCapacity(biome, night, _capacityLimit);
            _count = wanted;
            for (int i = 0; i < MaxCapacity; i++)
            {
                if (i >= wanted)
                {
                    _instances[i] = default;
                    continue;
                }
                var kind = KindFor(biome, i, night, wanted);
                float radius = RadiusMinMeters + (RadiusMaxMeters - RadiusMinMeters) * random.NextFloat();
                float height = HeightMinMeters + (HeightMaxMeters - HeightMinMeters) * random.NextFloat();
                float angle = random.NextFloat() * 6.2831853f;
                float phase = random.NextFloat() * 6.2831853f;
                float flap = FlapMinHz + (FlapMaxHz - FlapMinHz) * random.NextFloat();
                bool perched = kind == WildlifeKind.PerchedBird;
                bool firefly = kind == WildlifeKind.Firefly;
                _instances[i] = new WildlifeInstance
                {
                    Kind = kind,
                    Angle = angle,
                    RadiusMeters = perched ? 8f + 26f * random.NextFloat() : radius,
                    HeightMeters = perched || firefly ? 0f : height,
                    AngularSpeed = kind == WildlifeKind.Firefly ? 0.15f : 0.12f + 0.18f * random.NextFloat(),
                    Phase = phase,
                    FlapHz = flap,
                    Perched = perched,
                    X = centreX + (float)Math.Cos(angle) * (perched ? 8f : radius),
                    Y = perched ? 0.4f : (firefly ? 1.1f : height),
                    Z = centreZ + (float)Math.Sin(angle) * (perched ? 8f : radius)
                };
            }
        }

        /// <summary>
        /// One step. <paramref name="horn"/> is the frame the horn sounds: every perched bird inside
        /// <see cref="HornStartleMeters"/> lifts, and every perched bird inside
        /// <see cref="StartleProximityMeters"/> lifts anyway because the rig is nearly on top of it.
        /// </summary>
        public void Step(float deltaSeconds, float playerX, float playerZ, bool horn)
        {
            float dt = MathUtil.Clamp(deltaSeconds, 0f, 0.25f);
            if (dt <= 0f) return;
            int startled = 0;
            for (int i = 0; i < _count; i++)
            {
                var instance = _instances[i];
                if (!instance.Alive) continue;

                float dx = instance.X - playerX;
                float dz = instance.Z - playerZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);

                if (instance.Perched)
                {
                    bool proximity = distance <= StartleProximityMeters;
                    bool honked = horn && distance <= HornStartleMeters;
                    if (proximity || honked)
                    {
                        instance.Perched = false;
                        instance.Startle = 0.05f;
                        instance.Kind = WildlifeKind.CirclingBird;
                    }
                }

                if (instance.Startle > 0f)
                {
                    // Lift away in an arc: climb, then start circling the thermal it joined.
                    instance.Startle = Math.Min(1f, instance.Startle + dt / LiftSeconds);
                    instance.Y += LiftSpeedMetersPerSecond * dt * (0.4f + 0.6f * instance.Startle);
                    instance.Angle += instance.AngularSpeed * dt;
                    float orbit = instance.RadiusMeters + instance.Startle * 6f;
                    instance.X = playerX + (float)Math.Cos(instance.Angle) * orbit;
                    instance.Z = playerZ + (float)Math.Sin(instance.Angle) * orbit;
                    startled++;
                }
                else if (instance.Kind == WildlifeKind.CirclingBird)
                {
                    instance.Angle += instance.AngularSpeed * dt;
                    instance.X += (float)Math.Cos(instance.Angle) * instance.AngularSpeed * instance.RadiusMeters * dt;
                    instance.Z += (float)Math.Sin(instance.Angle) * instance.AngularSpeed * instance.RadiusMeters * dt;
                    instance.Y = instance.HeightMeters + (float)Math.Sin(instance.Phase + instance.Angle) * 1.2f;
                }
                else if (instance.Kind == WildlifeKind.Firefly)
                {
                    instance.Angle += instance.AngularSpeed * dt;
                    instance.X += (float)Math.Cos(instance.Angle + instance.Phase) * 0.22f * dt;
                    instance.Z += (float)Math.Sin(instance.Angle * 1.3f + instance.Phase) * 0.22f * dt;
                    instance.Y = 1.1f + 0.5f * (float)Math.Sin(instance.Phase + instance.Angle * 2f);
                }

                _instances[i] = instance;
            }
            StartledCount = startled;
        }

        public bool TryGet(int index, out WildlifeInstance instance)
        {
            if (index < 0 || index >= _count)
            {
                instance = default;
                return false;
            }
            instance = _instances[index];
            return true;
        }

        /// <summary>Wingbeat phase for a renderer: derived, never stored, so the view allocates nothing.</summary>
        public static float FlapCycle(in WildlifeInstance instance, float timeSeconds) =>
            (timeSeconds * instance.FlapHz + instance.Phase) % 1f;

        /// <summary>True when a bird is far enough out that it should no longer be drawn.</summary>
        public static bool HasDeparted(in WildlifeInstance instance) =>
            instance.Startle >= 1f && instance.Y > HeightMaxMeters + 24f;

        public override string ToString() =>
            "flock " + _biome + (_night ? " night" : " day") + " x" + _count + " (" + StartledCount + " startled) seed=" +
            _seed;
    }
}

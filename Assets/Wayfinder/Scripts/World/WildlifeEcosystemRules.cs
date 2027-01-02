using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>Which land animal one instance is (Phase I3).</summary>
    public enum LandAnimalKind
    {
        None = 0,
        /// <summary>Antlered stag or doe grazing a forest clearing.</summary>
        Deer,
        /// <summary>Alpine ibex on a high rocky slope.</summary>
        AlpineIbex,
        /// <summary>Red fox along a treeline.</summary>
        RedFox,
        /// <summary>Coyote prowling a canyon wash.</summary>
        Coyote,
        /// <summary>Wading heron standing in shallow water.</summary>
        WadingHeron,
        /// <summary>Stray dog along quiet city outskirts.</summary>
        StrayDog
    }

    /// <summary>The four behaviours an animal can be in. Nothing else — this is not a general AI.</summary>
    public enum LandAnimalBehaviour
    {
        /// <summary>Head down, grazing or resting. The default.</summary>
        Grazing = 0,
        /// <summary>Stopped, looking at the rig. Entered at <see cref="WildlifeEcosystemRules.AwarenessRadiusMeters"/>.</summary>
        Alert = 1,
        /// <summary>Running away radially. Entered at <see cref="WildlifeEcosystemRules.FleeRadiusMeters"/> or by the horn.</summary>
        Fleeing = 2,
        /// <summary>Trotting back toward the clearing it belongs to after a long run.</summary>
        Trotting = 3,
        /// <summary>Lying up in cover: low activity, heavy rain, or a night in the clearing.</summary>
        Resting = 4,
        /// <summary>Walking to the shared water edge and drinking there.</summary>
        Drinking = 5
    }

    /// <summary>One land animal. World-space metres, radians, seconds; all engine-free.</summary>
    public struct LandAnimal
    {
        public LandAnimalKind Kind;
        public LandAnimalBehaviour Behaviour;
        public float X;
        public float Y;
        public float Z;
        /// <summary>Facing, radians, counter-clockwise from +X in the XZ plane.</summary>
        public float HeadingRad;
        /// <summary>Stride/hop phase 0..1, advanced by distance travelled — a running animal bounces.</summary>
        public float StridePhase;
        /// <summary>0 = unaware, 1 = fully alert (head up, watching the rig).</summary>
        public float Alert01;
        /// <summary>0 = calm, 1 = full flight.</summary>
        public float Flee01;
        /// <summary>Current ground speed, m/s.</summary>
        public float SpeedMps;
        /// <summary>Metres from the rig, refreshed every <c>Step</c>.</summary>
        public float DistanceToRigMeters;
        /// <summary>Where it lives; a fleeing animal eventually trots back here.</summary>
        public float HomeX;
        public float HomeZ;
        /// <summary>
        /// Seconds this individual takes to react (0.05..0.45, seeded). A herd is not a chorus line: when you honk
        /// at three deer, the nearest whips its head up first and the ripple runs through the group.
        /// </summary>
        public float ReactionDelay;
        /// <summary>Countdown of the pending reaction; 0 when the animal is settled in its current behaviour.</summary>
        public float ReactionWaitSeconds;
        /// <summary>
        /// Seconds of remembered startle (0.05–0.45 s of reaction delay is useless if the horn is a single frame).
        /// A honk heard once keeps this animal spooked long enough for its own delay to run out.
        /// </summary>
        public float StartleMemorySeconds;
        /// <summary>Idle head-nod phase (radians), so grazing animals are not all chewing in step.</summary>
        public float GrazingPhase;
        /// <summary>0..1 ramp toward lying down; the view lowers the body on it.</summary>
        public float Rest01;
        /// <summary>Thirst, 0 = sated, 1 = needs water. Builds while grazing and empties at the water edge.</summary>
        public float Thirst01;
        /// <summary>Seconds of exertion spent fleeing. At <see cref="WildlifeLifelikeRules.MaxExertionSeconds"/> it is exhausted.</summary>
        public float ExertionSeconds;
        /// <summary>Seconds until an exhausted animal may bolt again. Zero when it is not on cooldown.</summary>
        public float CooldownSeconds;
        /// <summary>Seconds left of a drink at the water edge.</summary>
        public float DrinkSecondsRemaining;

        public bool Alive => Kind != LandAnimalKind.None;

        public override string ToString() =>
            Kind + " " + Behaviour + " (" + X.ToString("0.0") + ", " + Z.ToString("0.0") + ") d=" +
            DistanceToRigMeters.ToString("0.0") + "m";
    }

    /// <summary>Which fish one instance is (Phase I3).</summary>
    public enum FishKind
    {
        None = 0,
        /// <summary>Sleek silver-olive trout in clear creeks and fords.</summary>
        RiverTrout,
        /// <summary>Golden-bronze carp in deeper wetland channels.</summary>
        WetlandCarp
    }

    /// <summary>One fish. <see cref="DepthMeters"/> is measured below the local water surface.</summary>
    public struct Fish
    {
        public FishKind Kind;
        public float X;
        public float Y;
        public float Z;
        public float HeadingRad;
        /// <summary>Tail-beat phase 0..1 — the swim cycle the view sways the body with.</summary>
        public float SwimPhase;
        /// <summary>Metres below the local water surface; larger when darting away.</summary>
        public float DepthMeters;
        /// <summary>0 = cruising, 1 = scattering from a wake.</summary>
        public float Dart01;
        /// <summary>0 = submerged, 1 = at the top of a playful breach.</summary>
        public float Breach01;
        public float SpeedMps;
        /// <summary>Seconds of darting left; 0 means cruising.</summary>
        public float ScatterRemainingSeconds;

        public bool Alive => Kind != FishKind.None;

        public override string ToString() =>
            Kind + " (" + X.ToString("0.0") + ", " + Y.ToString("0.00") + ", " + Z.ToString("0.0") + ") d=" +
            DepthMeters.ToString("0.00") + "m";
    }

    /// <summary>
    /// A one-off ring on the water where a fish spooked or breached. The pool keeps a handful of them (oldest
    /// dropped) and the view draws each as an expanding, fading ring.
    /// </summary>
    public struct SplashRipple
    {
        public float X;
        public float Z;
        public float AgeSeconds;
        /// <summary>0..1, how hard the water was disturbed (a dart is stronger than a lazy breach).</summary>
        public float Strength;
    }

    /// <summary>Species-distinct bird presentation metadata (Phase I3), keyed off the existing flock.</summary>
    public enum BirdSpecies
    {
        None = 0,
        /// <summary>Canyon and Highlands. Soars on a thermal and barely flaps.</summary>
        Hawk,
        /// <summary>Forest. Heavy, deliberate wingbeats.</summary>
        Crow,
        /// <summary>Forest. Small, fast, constant flapping.</summary>
        Songbird,
        /// <summary>Wetlands. Big, slow, low over the water.</summary>
        Waterfowl,
        /// <summary>City. Short bursts of flapping between glides.</summary>
        Pigeon
    }

    /// <summary>
    /// Phase I3: the constants and pure functions behind the living ecosystem — no Unity type appears in this file,
    /// so the whole thing runs in the headless EditMode suite.
    ///
    /// The ecosystem is deliberately *not* an AI: land animals walk a four-state machine, fish wander inside a water
    /// body, and birds differ only in how they beat their wings. What makes it read as alive is that all three
    /// react to the same two things the player does — driving near them, and honking.
    ///
    /// Everything here is level-gated at <see cref="MinimumLevel"/> (LEVEL 5, shared with
    /// <see cref="WildlifeFlock"/>) so LEVEL 0 and LEVEL 1 field nothing at all and the parity contract holds.
    /// </summary>
    public static class WildlifeEcosystemRules
    {
        /// <summary>Lowest LEVEL that fields land animals, fish or species-distinct birds.</summary>
        public const int MinimumLevel = WildlifeFlock.MinimumLevel;

        /// <summary>Pool caps: 8 land animals and 14 fish on a phone, doubled on a desktop (Phase H4 split).</summary>
        public const int LandAnimalsMobile = 8;
        public const int LandAnimalsDesktop = 16;
        public const int MaxLandAnimals = 16;
        public const int FishMobile = 14;
        public const int FishDesktop = 28;
        public const int MaxFish = 28;

        /// <summary>A rig this close makes an animal stop and look at it.</summary>
        public const float AwarenessRadiusMeters = 36f;
        /// <summary>A rig this close makes it run.</summary>
        public const float FleeRadiusMeters = 22f;
        /// <summary>The horn is heard this far — deliberately further than the rig can be seen.</summary>
        public const float HornStartleMeters = 48f;
        /// <summary>Once this far away, a fleeing animal settles back to grazing.</summary>
        public const float CalmRadiusMeters = 55f;
        /// <summary>Nothing spawns closer than this to a road centreline (§6.1 keep-out).</summary>
        public const float RoadClearanceMeters = 10f;

        // ---------------------------------------------------------------- BUG 1: the opening herd
        //
        // The mobile report was "the forest start is empty — no deer, no birds". The herd was placed on a random
        // 15–65 m ring around the rig, so on the forest road it could be entirely behind the camera, behind a
        // treeline, or (with the old analytic planting) a few metres underground. These constants define the
        // deliberate opening shot instead: three to four deer grazing 18–42 m **ahead** of the rig, one either side
        // of the lane, well clear of the road, so the first thing the player sees is a living forest.

        /// <summary>Deer placed deliberately ahead of the rig at the start of an expedition.</summary>
        public const int ForegroundHerdSize = 4;
        /// <summary>Nearest a foreground deer stands: close enough to read, far enough not to flee on frame one.</summary>
        public const float ForegroundMinMeters = 18f;
        /// <summary>Furthest a foreground deer stands.</summary>
        public const float ForegroundMaxMeters = 42f;
        /// <summary>Smallest lateral bearing from the rig's heading (0° would put the deer under the tyres).</summary>
        public const float ForegroundMinBearingDegrees = 28f;
        /// <summary>Largest lateral bearing: past 60° the deer is beside the rig and off-screen at spawn.</summary>
        public const float ForegroundMaxBearingDegrees = 62f;
        /// <summary>The documented road keep-out for the opening herd: 8 m, wider than the 5 m lane half-width.</summary>
        public const float ForegroundRoadClearanceMeters = 8f;
        /// <summary>How many bearings the placement tries before it gives up on a foreground slot.</summary>
        public const int ForegroundAttempts = 12;

        /// <summary>
        /// Deterministic placement of foreground herd slot <paramref name="index"/> relative to a rig heading.
        /// Slot 0 and 2 go left, 1 and 3 go right, and the radius/bearing walk outward and forward with the slot,
        /// so a herd of four reads as a group spread across the road ahead rather than a queue.
        /// <paramref name="headingRad"/> uses the same polar convention as the rest of the wildlife code
        /// (<c>x = cos, z = sin</c>): 0 is +X, π/2 is +Z — which is what <c>ChaseCameraBehaviour</c>'s yaw maps to.
        /// </summary>
        public static void ForegroundSlot(int index, float headingRad, out float x, out float z,
            float centreX = 0f, float centreZ = 0f)
        {
            int slot = index < 0 ? 0 : index;
            bool left = (slot & 1) == 0;
            int step = slot / 2;                         // 0 for the near pair, 1 for the far pair
            float t = ForegroundHerdSize <= 1 ? 0f : (float)step / (ForegroundHerdSize / 2f - 1f);
            t = t < 0f ? 0f : (t > 1f ? 1f : t);
            float radius = ForegroundMinMeters + (ForegroundMaxMeters - ForegroundMinMeters) * t;
            // The near pair stands a little wider than the far pair, so the two animals never occlude each other.
            float bearing = ForegroundMaxBearingDegrees -
                            (ForegroundMaxBearingDegrees - ForegroundMinBearingDegrees) * t;
            float signed = left ? -bearing : bearing;
            float angle = headingRad + signed * (float)System.Math.PI / 180f;
            x = centreX + (float)System.Math.Cos(angle) * radius;
            z = centreZ + (float)System.Math.Sin(angle) * radius;
        }

        /// <summary>True when a foreground slot is inside the world and clear of the road.</summary>
        public static bool ForegroundSlotIsUsable(float x, float z, System.Func<float, float, float> roadDistance)
        {
            if (x < 0f || z < 0f || x >= WorldConstants.WorldSizeMeters || z >= WorldConstants.WorldSizeMeters)
                return false;
            if (roadDistance == null) return true;
            return roadDistance(x, z) >= ForegroundRoadClearanceMeters;
        }

        /// <summary>The species of a foreground slot: deer, every time. A boar at 20 m reads as a rock.</summary>
        public static LandAnimalKind ForegroundKind(int index) => LandAnimalKind.Deer;
        /// <summary>Dry ground: deeper than this and a land animal will not stand there.</summary>
        public const float DryGroundMaxDepthMeters = 0.08f;
        /// <summary>A heron stands in water, but only this deep.</summary>
        public const float HeronMinDepthMeters = 0.05f;
        public const float HeronMaxDepthMeters = 0.35f;
        /// <summary>Fish live where a car could ford: at least this deep.</summary>
        public const float FishMinDepthMeters = 0.22f;
        /// <summary>Fish swim between these depths below the surface.</summary>
        public const float FishSwimDepthMinMeters = 0.10f;
        public const float FishSwimDepthMaxMeters = 0.28f;
        /// <summary>A shoal scatters when the rig is this close and the water is moving.</summary>
        public const float FishWakeRadiusMeters = 12f;
        /// <summary>Wake strength (0..1, from the hydrology/water view) that counts as "the water is disturbed".</summary>
        public const float FishWakeThreshold = 0.05f;
        /// <summary>How long a scattered shoal takes to regroup.</summary>
        public const float FishScatterSeconds = 4.5f;

        /// <summary>Spawn search: animals are placed within this ring of the rig, and go home beyond it.</summary>
        // Close enough to be seen from the driver's seat, far enough that nothing pops in on the bonnet. The phone
        // build looked empty because the herd seeded 26-110 m out: at 100 m a deer is nine pixels tall.
        public const float SpawnMinRadiusMeters = 15f;
        public const float SpawnMaxRadiusMeters = 65f;
        /// <summary>Attempts per animal before it simply is not spawned (deterministic, no retry storm).</summary>
        public const int SpawnAttempts = 24;
        /// <summary>Beyond this from home, a fleeing animal turns into a trotting one.</summary>
        public const float TrotHomeRadiusMeters = 140f;

        /// <summary>Stride length: how far one full hop cycle carries an animal.</summary>
        public const float DeerStrideMeters = 2.2f;
        public const float FoxStrideMeters = 1.1f;
        public const float HeronStrideMeters = 0.9f;

        /// <summary>Flee speeds, m/s. A deer outruns the rig; a heron does not.</summary>
        public const float DeerFleeSpeedMps = 8.4f;
        public const float IbexFleeSpeedMps = 7.1f;
        public const float FoxFleeSpeedMps = 6.2f;
        public const float CoyoteFleeSpeedMps = 6.8f;
        public const float HeronFleeSpeedMps = 3.4f;
        public const float DogFleeSpeedMps = 5.6f;
        /// <summary>Trot-home speed, m/s — a canter, not a sprint.</summary>
        public const float TrotSpeedMps = 2.6f;

        /// <summary>The slowest a running animal may be pushed and still count as fleeing.</summary>
        public const float FleeExitSpeedMps = 0.15f;
        /// <summary>Reaction stagger: the quickest and slowest animal in a herd, in seconds.</summary>
        public const float ReactionDelayMinSeconds = 0.05f;
        public const float ReactionDelayMaxSeconds = 0.45f;
        /// <summary>
        /// Phase I4: how much slower land animals move in heavy weather (1 = fair, ~0.55 = a downpour).
        /// A wet animal is a cautious animal; it also keeps the herd visible instead of a blur in the rain.
        /// </summary>
        public const float MinimumWeatherPaceScale = 0.55f;

        /// <summary>
        /// How long one honk is remembered, seconds. It only has to outlast the slowest reaction (0.45 s) so the
        /// whole herd gets its turn; a real deer stays wary for far longer than this, but this is a game.
        /// </summary>
        public const float StartleMemorySeconds = 1.2f;
        /// <summary>How long a splash ring lives, seconds.</summary>
        public const float RippleLifetimeSeconds = 1.6f;
        /// <summary>How many splash rings are kept at once (a ring buffer: the oldest is dropped).</summary>
        public const int MaxRipples = 8;

        static readonly LandAnimalKind[] ForestKinds = { LandAnimalKind.Deer, LandAnimalKind.RedFox, LandAnimalKind.Deer };
        static readonly LandAnimalKind[] HighlandsKinds = { LandAnimalKind.AlpineIbex, LandAnimalKind.AlpineIbex, LandAnimalKind.RedFox };
        static readonly LandAnimalKind[] CanyonKinds = { LandAnimalKind.Coyote, LandAnimalKind.Coyote, LandAnimalKind.RedFox };
        static readonly LandAnimalKind[] WetlandsKinds = { LandAnimalKind.WadingHeron, LandAnimalKind.WadingHeron, LandAnimalKind.Deer };
        static readonly LandAnimalKind[] CityKinds = { LandAnimalKind.StrayDog, LandAnimalKind.StrayDog };

        /// <summary>The authored species rotation for a biome. Returned by reference: no allocation per call.</summary>
        public static LandAnimalKind[] KindsFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Highlands: return HighlandsKinds;
                case WorldBiome.Canyon: return CanyonKinds;
                case WorldBiome.Wetlands: return WetlandsKinds;
                case WorldBiome.City: return CityKinds;
                default: return ForestKinds;
            }
        }

        /// <summary>The species instance <paramref name="index"/> is.</summary>
        public static LandAnimalKind KindFor(WorldBiome biome, int index)
        {
            var kinds = KindsFor(biome);
            if (kinds.Length == 0 || index < 0) return LandAnimalKind.None;
            return kinds[index % kinds.Length];
        }

        /// <summary>How many land animals a pool of <paramref name="capacity"/> carries in this biome.</summary>
        public static int LandAnimalCountFor(WorldBiome biome, int capacity)
        {
            int pool = capacity <= 0 ? 0 : (capacity > MaxLandAnimals ? MaxLandAnimals : capacity);
            // A city outskirts is not a forest: fewer animals, and never more than the pool.
            int authored = biome == WorldBiome.City ? 4 : (biome == WorldBiome.Wetlands ? 6 : 8);
            int scaled = (int)Math.Round(authored * ((float)pool / LandAnimalsMobile));
            return Math.Min(pool, Math.Max(0, scaled));
        }

        /// <summary>Land-animal cap at a LEVEL: 0 below LEVEL 5, then the platform pool.</summary>
        public static int LandAnimalCap(int level, bool desktop) =>
            level < MinimumLevel ? 0 : (desktop ? LandAnimalsDesktop : LandAnimalsMobile);

        /// <summary>Fish cap at a LEVEL: 0 below LEVEL 5, then the platform pool.</summary>
        public static int FishCap(int level, bool desktop) =>
            level < MinimumLevel ? 0 : (desktop ? FishDesktop : FishMobile);

        /// <summary>Trout in cool running water, carp in the warm channels.</summary>
        public static FishKind FishKindFor(WorldBiome biome) =>
            biome == WorldBiome.Forest || biome == WorldBiome.Highlands ? FishKind.RiverTrout : FishKind.WetlandCarp;

        /// <summary>How many fish a pool of <paramref name="capacity"/> carries (a shoal, not the whole river).</summary>
        public static int FishCountFor(int capacity)
        {
            int pool = capacity <= 0 ? 0 : (capacity > MaxFish ? MaxFish : capacity);
            return (int)Math.Round(FishMobile * ((float)pool / FishMobile));
        }

        /// <summary>Can this animal stand here? Herons yes (in the shallows), everything else on dry ground.</summary>
        public static bool IsStandableGround(LandAnimalKind kind, float waterDepthMeters)
        {
            if (kind == LandAnimalKind.WadingHeron)
                return waterDepthMeters >= HeronMinDepthMeters && waterDepthMeters <= HeronMaxDepthMeters;
            return waterDepthMeters < DryGroundMaxDepthMeters;
        }

        /// <summary>Flee speed for a species.</summary>
        public static float FleeSpeedFor(LandAnimalKind kind)
        {
            switch (kind)
            {
                case LandAnimalKind.Deer: return DeerFleeSpeedMps;
                case LandAnimalKind.AlpineIbex: return IbexFleeSpeedMps;
                case LandAnimalKind.RedFox: return FoxFleeSpeedMps;
                case LandAnimalKind.Coyote: return CoyoteFleeSpeedMps;
                case LandAnimalKind.WadingHeron: return HeronFleeSpeedMps;
                case LandAnimalKind.StrayDog: return DogFleeSpeedMps;
                default: return 0f;
            }
        }

        /// <summary>Stride length for a species — the hop phase advances by distance, not by time.</summary>
        public static float StrideFor(LandAnimalKind kind)
        {
            switch (kind)
            {
                case LandAnimalKind.WadingHeron: return HeronStrideMeters;
                case LandAnimalKind.RedFox:
                case LandAnimalKind.Coyote:
                case LandAnimalKind.StrayDog: return FoxStrideMeters;
                default: return DeerStrideMeters;
            }
        }

        /// <summary>Which bird species the biome's flock is made of (Phase I3 presentation metadata).</summary>
        public static BirdSpecies BirdSpeciesFor(WorldBiome biome, int index)
        {
            switch (biome)
            {
                case WorldBiome.Canyon:
                case WorldBiome.Highlands:
                    return BirdSpecies.Hawk;
                case WorldBiome.Wetlands:
                    return BirdSpecies.Waterfowl;
                case WorldBiome.City:
                    return BirdSpecies.Pigeon;
                default:
                    // A forest has crows in it, but it is mostly small birds.
                    return index % 3 == 0 ? BirdSpecies.Crow : BirdSpecies.Songbird;
            }
        }

        /// <summary>
        /// How much of the time a species glides rather than flaps: a hawk soars and only occasionally beats its
        /// wings, a songbird almost never stops. Used to damp the wing-roll animation, so the sky is not one bird
        /// repeated.
        /// </summary>
        public static float GlideBiasFor(BirdSpecies species)
        {
            switch (species)
            {
                case BirdSpecies.Hawk: return 0.85f;
                case BirdSpecies.Crow: return 0.35f;
                case BirdSpecies.Waterfowl: return 0.25f;
                case BirdSpecies.Pigeon: return 0.2f;
                case BirdSpecies.Songbird: return 0.08f;
                default: return 0f;
            }
        }

        /// <summary>Silhouette scale per species — a hawk is half again a crow, a songbird two-thirds of one.</summary>
        public static float ScaleFor(BirdSpecies species)
        {
            switch (species)
            {
                case BirdSpecies.Hawk: return 1.55f;
                case BirdSpecies.Waterfowl: return 1.35f;
                case BirdSpecies.Crow: return 1f;
                case BirdSpecies.Pigeon: return 0.82f;
                case BirdSpecies.Songbird: return 0.62f;
                default: return 1f;
            }
        }

        /// <summary>Bird silhouette colour per species, as linear RGB. Presentation only; no gameplay reads it.</summary>
        public static void TintFor(BirdSpecies species, out float r, out float g, out float b)
        {
            switch (species)
            {
                case BirdSpecies.Hawk: r = 0.34f; g = 0.26f; b = 0.17f; return;
                case BirdSpecies.Crow: r = 0.10f; g = 0.10f; b = 0.12f; return;
                case BirdSpecies.Waterfowl: r = 0.26f; g = 0.29f; b = 0.30f; return;
                case BirdSpecies.Pigeon: r = 0.38f; g = 0.38f; b = 0.42f; return;
                default: r = 0.30f; g = 0.24f; b = 0.15f; return;
            }
        }

        /// <summary>True when the depth is one a fish can live in (§6.1 water bodies).</summary>
        public static bool IsFishableWater(float waterDepthMeters) => waterDepthMeters >= FishMinDepthMeters;

        /// <summary>Clamps a spawned animal's swim depth into the authored band.</summary>
        public static float ClampSwimDepth(float depthMeters) =>
            MathUtil.Clamp(depthMeters, FishSwimDepthMinMeters, FishSwimDepthMaxMeters);
    }

    /// <summary>
    /// The pooled land-animal field. Deterministic, allocation-free after construction, and level-gated by the caller
    /// (<see cref="WildlifeEcosystemRules.LandAnimalCap"/>).
    /// </summary>
    public sealed class LandAnimalPool
    {
        readonly LandAnimal[] _animals = new LandAnimal[WildlifeEcosystemRules.MaxLandAnimals];
        int _count;
        int _capacityLimit = WildlifeEcosystemRules.LandAnimalsMobile;
        WorldBiome _biome = WorldBiome.Forest;
        WetlandWaterState _waterState = WetlandWaterState.LowWater;
        ulong _seed;

        /// <summary>
        /// Road-distance query, in metres from the road centreline. Supplied by the view (the world streamer owns
        /// the route graph). Null means "no road data": spawning then simply skips the clearance test, and the
        /// caller is expected to say so in its note rather than pretend the keep-out was honoured.
        /// </summary>
        public Func<float, float, float> RoadDistanceMeters { get; set; }

        /// <summary>Water-depth query; defaults to the deterministic hydrology the rest of the world uses.</summary>
        public Func<float, float, WetlandWaterState, float> WaterDepthMeters { get; set; }

        /// <summary>Time-of-day activity, 0..1 (see <see cref="WildlifeLifelikeRules.ActivityFor"/>). Low activity makes the herd rest.</summary>
        public float Activity01 { get; set; } = 1f;

        /// <summary>Shelter demand, 0..1 (see <see cref="WildlifeLifelikeRules.ShelterFor"/>). Heavy rain sends the herd into cover.</summary>
        public float Shelter01 { get; set; }

        /// <summary>Set by the view from the vehicle's headlight state. A lit, moving truck startles animals within reach.</summary>
        public bool HeadlightsOn { get; set; }

        /// <summary>The shared drinking spot, found once per reseed. <see cref="HasWaterEdge"/> is false on dry ground.</summary>
        public bool HasWaterEdge { get; private set; }
        public float WaterEdgeX { get; private set; }
        public float WaterEdgeZ { get; private set; }

        /// <summary>Animals resting or drinking this frame, for the view and the tests.</summary>
        public int RestingCount { get; private set; }
        public int DrinkingCount { get; private set; }

        float _elapsed;
        float _herdX, _herdZ;

        public int CapacityLimit
        {
            get => _capacityLimit;
            set => _capacityLimit = value <= 0 ? 0 : (value > WildlifeEcosystemRules.MaxLandAnimals
                ? WildlifeEcosystemRules.MaxLandAnimals : value);
        }

        public int Count => _count;

        /// <summary>
        /// Phase I4: the weather's speed multiplier (1 = fair weather). Set from the climate snapshot each
        /// frame; clamped to the authored floor so a storm can slow the herd but never freeze it.
        /// </summary>
        public float WeatherPaceScale
        {
            get => _weatherPaceScale;
            set => _weatherPaceScale = value < WildlifeEcosystemRules.MinimumWeatherPaceScale
                ? WildlifeEcosystemRules.MinimumWeatherPaceScale
                : (value > 1f ? 1f : value);
        }

        public int FleeingCount { get; private set; }
        float _weatherPaceScale = 1f;
        public int AlertCount { get; private set; }
        public WorldBiome Biome => _biome;
        public LandAnimalKind DominantKind { get; private set; } = LandAnimalKind.None;
        public bool RoadClearanceHonoured => RoadDistanceMeters != null;

        float DepthAt(float x, float z)
        {
            var query = WaterDepthMeters;
            return query != null ? query(x, z, _waterState) : WorldHydrology.WaterDepthAt(x, z, _waterState);
        }

        /// <summary>
        /// Lays out the animals around the rig. Same seed, same centre, same biome and same water state produce
        /// exactly the same animals in exactly the same places.
        /// </summary>
        public void Reset(ulong seed, WorldBiome biome, WetlandWaterState waterState, float centreX, float centreZ)
            => Reset(seed, biome, waterState, centreX, centreZ, float.NaN);

        /// <summary>
        /// Heading-aware reseed. <paramref name="headingRad"/> is the rig's heading (NaN when there is no rig):
        /// when it is known, the first <see cref="WildlifeEcosystemRules.ForegroundHerdSize"/> slots are the
        /// deliberate opening herd, placed ahead-left and ahead-right of the lane (BUG 1), and the rest of the herd
        /// is drawn from the usual ring. Same seed and same inputs still produce the same animals.
        /// </summary>
        public void Reset(ulong seed, WorldBiome biome, WetlandWaterState waterState, float centreX, float centreZ,
            float headingRad)
        {
            _seed = seed;
            _biome = biome;
            _waterState = waterState;
            FleeingCount = 0;
            AlertCount = 0;
            DominantKind = LandAnimalKind.None;
            var random = new StableRandom(seed);
            int wanted = WildlifeEcosystemRules.LandAnimalCountFor(biome, _capacityLimit);
            _count = 0;
            FindWaterEdge(centreX, centreZ);
            int foreground = TryPlaceForeground(ref random, centreX, centreZ, headingRad, wanted);
            for (int i = 0; i < WildlifeEcosystemRules.MaxLandAnimals; i++)
            {
                if (i >= wanted)
                {
                    _animals[i] = default;
                    continue;
                }
                if (i < foreground) continue;              // already placed, ahead of the rig
                var kind = WildlifeEcosystemRules.KindFor(biome, i);
                if (kind == LandAnimalKind.None) continue;
                if (!TryPlace(kind, ref random, centreX, centreZ, out var animal)) continue;
                animal.Kind = kind;
                animal.Behaviour = LandAnimalBehaviour.Grazing;
                animal.StridePhase = (float)random.NextDouble();
                animal.ReactionDelay = WildlifeEcosystemRules.ReactionDelayMinSeconds +
                                       (WildlifeEcosystemRules.ReactionDelayMaxSeconds -
                                        WildlifeEcosystemRules.ReactionDelayMinSeconds) * (float)random.NextDouble();
                animal.ReactionWaitSeconds = 0f;
                animal.StartleMemorySeconds = 0f;
                animal.GrazingPhase = (float)(random.NextDouble() * Math.PI * 2.0);
                animal.HeadingRad = (float)(random.NextDouble() * Math.PI * 2.0);
                animal.Alert01 = 0f;
                animal.Flee01 = 0f;
                animal.SpeedMps = 0f;
                animal.HomeX = animal.X;
                animal.HomeZ = animal.Z;
                _animals[_count++] = animal;
                if (DominantKind == LandAnimalKind.None) DominantKind = kind;
            }
            for (int i = _count; i < _animals.Length; i++) _animals[i] = default;
        }

        /// <summary>
        /// BUG 1: the opening herd. Places up to <see cref="WildlifeEcosystemRules.ForegroundHerdSize"/> deer in
        /// front of the rig, one either side of the lane, and takes the first <paramref name="wanted"/> slots. A
        /// slot that fails the world bounds, the road keep-out or the water test is skipped, and the animal count
        /// is filled by the ordinary ring placement instead — the opening shot degrades, it never breaks.
        /// </summary>
        int TryPlaceForeground(ref StableRandom random, float centreX, float centreZ, float headingRad, int wanted)
        {
            if (float.IsNaN(headingRad) || wanted <= 0) return 0;
            if (_biome != WorldBiome.Forest && _biome != WorldBiome.Highlands && _biome != WorldBiome.Wetlands)
                return 0;
            int limit = Math.Min(wanted, WildlifeEcosystemRules.ForegroundHerdSize);
            int placed = 0;
            for (int slot = 0; slot < limit; slot++)
            {
                var kind = WildlifeEcosystemRules.ForegroundKind(slot);
                bool placedThis = false;
                for (int attempt = 0; attempt < WildlifeEcosystemRules.ForegroundAttempts && !placedThis; attempt++)
                {
                    WildlifeEcosystemRules.ForegroundSlot(slot, headingRad, out float px, out float pz, centreX, centreZ);
                    if (attempt > 0)
                    {
                        // Push the slot *outward along its own bearing* until it clears the road keep-out. The
                        // bearing is preserved (so the deer stays ahead-left or ahead-right), and the herd spreads
                        // instead of piling up on the lane.
                        float dx = px - centreX;
                        float dz = pz - centreZ;
                        float length = (float)Math.Sqrt(dx * dx + dz * dz);
                        if (length < 0.01f) break;
                        px += dx / length * 2f * attempt;
                        pz += dz / length * 2f * attempt;
                    }
                    if (!WildlifeEcosystemRules.ForegroundSlotIsUsable(px, pz, RoadDistanceMeters)) continue;
                    if (!WildlifeEcosystemRules.IsStandableGround(kind, DepthAt(px, pz))) continue;
                    var animal = new LandAnimal
                    {
                        X = px,
                        Y = 0f,
                        Z = pz,
                        Kind = kind,
                        Behaviour = LandAnimalBehaviour.Grazing,
                        StridePhase = (float)random.NextDouble(),
                        ReactionDelay = WildlifeEcosystemRules.ReactionDelayMinSeconds +
                                        (WildlifeEcosystemRules.ReactionDelayMaxSeconds -
                                         WildlifeEcosystemRules.ReactionDelayMinSeconds) * (float)random.NextDouble(),
                        GrazingPhase = (float)(random.NextDouble() * Math.PI * 2.0),
                        HeadingRad = headingRad + (float)(random.NextDouble() - 0.5) * 1.4f,
                        HomeX = px,
                        HomeZ = pz,
                    };
                    _animals[_count++] = animal;
                    if (DominantKind == LandAnimalKind.None) DominantKind = kind;
                    placed++;
                    placedThis = true;
                }
            }
            return placed;
        }

        bool TryPlace(LandAnimalKind kind, ref StableRandom random, float centreX, float centreZ, out LandAnimal animal)
        {
            animal = default;
            var road = RoadDistanceMeters;
            for (int attempt = 0; attempt < WildlifeEcosystemRules.SpawnAttempts; attempt++)
            {
                double angle = random.NextDouble() * Math.PI * 2.0;
                double radius = WildlifeEcosystemRules.SpawnMinRadiusMeters +
                                (WildlifeEcosystemRules.SpawnMaxRadiusMeters - WildlifeEcosystemRules.SpawnMinRadiusMeters) *
                                random.NextDouble();
                float x = centreX + (float)Math.Cos(angle) * (float)radius;
                float z = centreZ + (float)Math.Sin(angle) * (float)radius;
                if (x < 0f || z < 0f || x >= WorldConstants.WorldSizeMeters || z >= WorldConstants.WorldSizeMeters)
                    continue;
                if (road != null && road(x, z) < WildlifeEcosystemRules.RoadClearanceMeters) continue;
                float depth = DepthAt(x, z);
                if (!WildlifeEcosystemRules.IsStandableGround(kind, depth)) continue;
                animal = new LandAnimal { X = x, Y = 0f, Z = z };
                return true;
            }
            return false;
        }

        /// <summary>
        /// One simulation step. <paramref name="horn"/> is the frame the horn sounds: every animal inside
        /// <see cref="WildlifeEcosystemRules.HornStartleMeters"/> runs, whether or not it can see the rig.
        /// </summary>
        public void Step(float deltaSeconds, float rigX, float rigZ, float rigSpeedKph, bool horn)
        {
            float dt = MathUtil.Clamp(deltaSeconds, 0f, 0.25f);
            if (dt <= 0f) return;
            _elapsed += dt;
            int fleeing = 0, alert = 0, resting = 0, drinking = 0;
            bool wantsRest = Activity01 < WildlifeLifelikeRules.RestActivityThreshold ||
                             Shelter01 > WildlifeLifelikeRules.ShelterRestThreshold;
            bool moving = rigSpeedKph > 2f;
            HerdCentre(out _herdX, out _herdZ);
            for (int i = 0; i < _count; i++)
            {
                var animal = _animals[i];
                if (!animal.Alive) continue;

                float dx = animal.X - rigX;
                float dz = animal.Z - rigZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                animal.DistanceToRigMeters = distance;

                // The horn is a single frame of input, but a startle is a memory: latch it for long enough that the
                // slowest animal in the group can still act on it, otherwise the stagger would swallow the honk.
                if (horn && distance <= WildlifeEcosystemRules.HornStartleMeters)
                    animal.StartleMemorySeconds = WildlifeEcosystemRules.StartleMemorySeconds;
                // Headlights are a second startle source: a lit, moving vehicle spooks what is inside its reach.
                if (HeadlightsOn && moving && distance <= WildlifeLifelikeRules.HeadlightStartleMeters)
                    animal.StartleMemorySeconds = WildlifeEcosystemRules.StartleMemorySeconds;
                bool startled = animal.StartleMemorySeconds > 0f && distance <= WildlifeEcosystemRules.HornStartleMeters;
                bool tooClose = distance <= WildlifeEcosystemRules.FleeRadiusMeters;
                bool watched = distance <= WildlifeEcosystemRules.AwarenessRadiusMeters;
                // Stamina and cooldown: an exhausted animal cannot bolt, it freezes and recovers instead.
                bool canFlee = animal.CooldownSeconds <= 0f &&
                               animal.ExertionSeconds < WildlifeLifelikeRules.MaxExertionSeconds;
                bool threat = (startled || tooClose) && canFlee;

                // What this animal *wants* to be doing right now, before its own reaction delay is applied.
                var desired = animal.Behaviour;
                switch (animal.Behaviour)
                {
                    case LandAnimalBehaviour.Grazing:
                        if (threat) desired = LandAnimalBehaviour.Fleeing;
                        else if (watched) desired = LandAnimalBehaviour.Alert;
                        else if (wantsRest) desired = LandAnimalBehaviour.Resting;
                        else if (HasWaterEdge && animal.Thirst01 >= WildlifeLifelikeRules.ThirstDrinkAt01)
                            desired = LandAnimalBehaviour.Drinking;
                        break;
                    case LandAnimalBehaviour.Trotting:
                        if (threat) desired = LandAnimalBehaviour.Fleeing;
                        else if (watched) desired = LandAnimalBehaviour.Alert;
                        break;
                    case LandAnimalBehaviour.Alert:
                        if (threat) desired = LandAnimalBehaviour.Fleeing;
                        else if (!watched && animal.CooldownSeconds <= 0f) desired = LandAnimalBehaviour.Grazing;
                        break;
                    case LandAnimalBehaviour.Fleeing:
                        // Flight ends when the animal is spent, or once it is far enough off.
                        if (animal.ExertionSeconds >= WildlifeLifelikeRules.MaxExertionSeconds ||
                            distance > WildlifeEcosystemRules.CalmRadiusMeters)
                            desired = LandAnimalBehaviour.Trotting;
                        break;
                    case LandAnimalBehaviour.Resting:
                        if (threat) desired = LandAnimalBehaviour.Fleeing;
                        else if (watched) desired = LandAnimalBehaviour.Alert;
                        else if (!wantsRest) desired = LandAnimalBehaviour.Grazing;
                        break;
                    case LandAnimalBehaviour.Drinking:
                        if (threat) desired = LandAnimalBehaviour.Fleeing;
                        else if (watched) desired = LandAnimalBehaviour.Alert;
                        else if (animal.DrinkSecondsRemaining <= 0f) desired = LandAnimalBehaviour.Grazing;
                        break;
                }

                // Phase I3: the stagger. Each animal carries its own 0.05–0.45 s reaction delay, so a honk at a
                // group makes the nearest one move first and the ripple run through the herd instead of all of
                // them snapping to flight on the same frame. A honk that lands while an animal is already fleeing
                // only re-aims it (it is already running, there is nothing to react to).
                if (desired != animal.Behaviour)
                {
                    if (animal.ReactionWaitSeconds <= 0f) animal.ReactionWaitSeconds = animal.ReactionDelay;
                    animal.ReactionWaitSeconds -= dt;
                    if (animal.ReactionWaitSeconds <= 0f)
                    {
                        animal.ReactionWaitSeconds = 0f;
                        if (desired == LandAnimalBehaviour.Fleeing) EnterFlight(ref animal, rigX, rigZ);
                        else
                        {
                            animal.Behaviour = desired;
                            if (desired == LandAnimalBehaviour.Drinking)
                                animal.DrinkSecondsRemaining = WildlifeLifelikeRules.DrinkSeconds;
                            animal.Flee01 = Math.Min(animal.Flee01, 0.5f);
                        }
                    }
                }
                else
                {
                    animal.ReactionWaitSeconds = 0f;
                }

                // Fear ramps up and down instead of snapping: the view arcs the hop off this value.
                float fearTarget = animal.Behaviour == LandAnimalBehaviour.Fleeing ? 1f : 0f;
                animal.Flee01 = MathUtil.Clamp(
                    animal.Flee01 + (fearTarget - animal.Flee01) * Math.Min(1f, dt * 3.2f), 0f, 1f);
                float alertTarget = animal.Behaviour == LandAnimalBehaviour.Alert ? 1f : 0f;
                animal.Alert01 = MathUtil.Clamp(
                    animal.Alert01 + (alertTarget - animal.Alert01) * Math.Min(1f, dt * 2.4f), 0f, 1f);
                float restTarget = animal.Behaviour == LandAnimalBehaviour.Resting ? 1f : 0f;
                animal.Rest01 = MathUtil.Clamp(
                    animal.Rest01 + (restTarget - animal.Rest01) * Math.Min(1f, dt * 0.9f), 0f, 1f);

                if (animal.Behaviour == LandAnimalBehaviour.Alert)
                {
                    // Head/body toward the rig, no ground speed.
                    animal.HeadingRad = (float)Math.Atan2(dz, dx);
                    animal.SpeedMps = 0f;
                }
                else if (animal.Behaviour == LandAnimalBehaviour.Fleeing)
                {
                    animal.ExertionSeconds += dt;
                    if (animal.ExertionSeconds >= WildlifeLifelikeRules.MaxExertionSeconds)
                        animal.CooldownSeconds = WildlifeLifelikeRules.ExhaustionCooldownSeconds;
                    RunAway(ref animal, dt, rigX, rigZ);
                }
                else if (animal.Behaviour == LandAnimalBehaviour.Trotting)
                {
                    TrotHome(ref animal, dt);
                }
                else if (animal.Behaviour == LandAnimalBehaviour.Resting)
                {
                    animal.SpeedMps = 0f;
                }
                else if (animal.Behaviour == LandAnimalBehaviour.Drinking)
                {
                    DriftToWater(ref animal, dt);
                }
                else
                {
                    Forage(ref animal, dt, i);
                }

                // Bookkeeping: exertion recovers while not fleeing, cooldowns and thirst tick on their own.
                if (animal.Behaviour != LandAnimalBehaviour.Fleeing)
                    animal.ExertionSeconds = Math.Max(0f, animal.ExertionSeconds - dt * WildlifeLifelikeRules.ExertionRecoveryPerSecond);
                animal.CooldownSeconds = Math.Max(0f, animal.CooldownSeconds - dt);
                if (animal.Behaviour == LandAnimalBehaviour.Drinking)
                    animal.Thirst01 = MathUtil.Clamp01(animal.Thirst01 - dt * 0.2f);
                else if (animal.Behaviour != LandAnimalBehaviour.Resting)
                    animal.Thirst01 = MathUtil.Clamp01(animal.Thirst01 + dt * WildlifeLifelikeRules.ThirstPerSecond);

                // The remembered startle fades on its own; nothing else has to remember the horn.
                animal.StartleMemorySeconds = Math.Max(0f, animal.StartleMemorySeconds - dt);
                animal.Y = 0f;
                _animals[i] = animal;

                if (animal.Behaviour == LandAnimalBehaviour.Fleeing) fleeing++;
                else if (animal.Behaviour == LandAnimalBehaviour.Alert) alert++;
                else if (animal.Behaviour == LandAnimalBehaviour.Resting) resting++;
                else if (animal.Behaviour == LandAnimalBehaviour.Drinking) drinking++;
            }
            FleeingCount = fleeing;
            AlertCount = alert;
            RestingCount = resting;
            DrinkingCount = drinking;
        }

        /// <summary>The herd's centre: the mean of the live animals. Zero-allocation; called once per step.</summary>
        void HerdCentre(out float x, out float z)
        {
            float sx = 0f, sz = 0f;
            int n = 0;
            for (int i = 0; i < _count; i++)
            {
                if (!_animals[i].Alive) continue;
                sx += _animals[i].X;
                sz += _animals[i].Z;
                n++;
            }
            x = n > 0 ? sx / n : 0f;
            z = n > 0 ? sz / n : 0f;
        }

        /// <summary>
        /// Herd grazing: a slow wander on the animal's own phase, a pull back toward the herd when it drifts too far,
        /// and a push out of anything that crowds it. The result is a foraging walk, not a stand-still.
        /// </summary>
        void Forage(ref LandAnimal animal, float dt, int index)
        {
            float wanderAngle = animal.GrazingPhase + _elapsed * 0.35f;
            float wx = (float)Math.Cos(wanderAngle) * 0.6f;
            float wz = (float)Math.Sin(wanderAngle) * 0.6f;

            float cx = _herdX - animal.X, cz = _herdZ - animal.Z;
            float cd = (float)Math.Sqrt(cx * cx + cz * cz);
            float pull = cd > 0.01f ? MathUtil.Clamp01(cd / 10f) / cd : 0f;
            float pullX = cx * pull, pullZ = cz * pull;

            float sepX = 0f, sepZ = 0f;
            for (int j = 0; j < _count; j++)
            {
                if (j == index || !_animals[j].Alive) continue;
                float ox = animal.X - _animals[j].X, oz = animal.Z - _animals[j].Z;
                float d = (float)Math.Sqrt(ox * ox + oz * oz);
                if (d > 0.01f && d < WildlifeLifelikeRules.BoidSeparationMeters)
                {
                    float push = (WildlifeLifelikeRules.BoidSeparationMeters - d) / d;
                    sepX += ox * push;
                    sepZ += oz * push;
                }
            }

            float desiredX = wx + pullX * 0.8f + sepX * 1.2f;
            float desiredZ = wz + pullZ * 0.8f + sepZ * 1.2f;
            animal.HeadingRad = TurnToward(animal.HeadingRad, (float)Math.Atan2(desiredZ, desiredX), dt, 0.8f);
            animal.SpeedMps = ForagePaceMps;
            Advance(ref animal, dt);
        }

        /// <summary>Foraging walk pace, m/s: a walk, well below the trot.</summary>
        const float ForagePaceMps = 0.35f;

        /// <summary>Walks to the shared water edge; once there, stands and drinks for <see cref="WildlifeLifelikeRules.DrinkSeconds"/>.</summary>
        void DriftToWater(ref LandAnimal animal, float dt)
        {
            if (!HasWaterEdge)
            {
                animal.Behaviour = LandAnimalBehaviour.Grazing;
                animal.SpeedMps = 0f;
                return;
            }
            float dx = WaterEdgeX - animal.X, dz = WaterEdgeZ - animal.Z;
            float distance = (float)Math.Sqrt(dx * dx + dz * dz);
            if (distance <= WildlifeLifelikeRules.DrinkReachMeters)
            {
                animal.SpeedMps = 0f;
                animal.HeadingRad = TurnToward(animal.HeadingRad, (float)Math.Atan2(dz, dx), dt, 2f);
                animal.DrinkSecondsRemaining = Math.Max(0f, animal.DrinkSecondsRemaining - dt);
                if (animal.DrinkSecondsRemaining <= 0f)
                {
                    animal.Thirst01 = 0f;
                    animal.Behaviour = LandAnimalBehaviour.Grazing;
                }
                return;
            }
            animal.HeadingRad = TurnToward(animal.HeadingRad, (float)Math.Atan2(dz, dx), dt, 3f);
            animal.SpeedMps = WildlifeEcosystemRules.TrotSpeedMps * 0.5f * WeatherPaceScale;
            Advance(ref animal, dt);
        }

        /// <summary>
        /// Finds the shared drinking spot: the nearest ground cell that borders water, searched outward along 24 rays
        /// from the herd centre. Done once per reseed, not per frame. Leaves <see cref="HasWaterEdge"/> false on dry land.
        /// </summary>
        void FindWaterEdge(float centreX, float centreZ)
        {
            HasWaterEdge = false;
            float best = float.MaxValue;
            const int rays = 24;
            for (int r = 0; r < rays; r++)
            {
                double angle = r * Math.PI * 2.0 / rays;
                float cos = (float)Math.Cos(angle), sin = (float)Math.Sin(angle);
                for (float radius = 3f; radius <= 60f; radius += 1.5f)
                {
                    float x = centreX + cos * radius, z = centreZ + sin * radius;
                    if (x < 1f || z < 1f || x > WorldConstants.WorldSizeMeters - 1f || z > WorldConstants.WorldSizeMeters - 1f)
                        break;
                    if (DepthAt(x, z) < WildlifeEcosystemRules.DryGroundMaxDepthMeters) continue;
                    // The first wet cell on this ray; the shore is the dry cell just before it.
                    float shoreX = x - cos * 1.5f, shoreZ = z - sin * 1.5f;
                    if (DepthAt(shoreX, shoreZ) >= WildlifeEcosystemRules.DryGroundMaxDepthMeters) break;
                    if (radius < best)
                    {
                        best = radius;
                        WaterEdgeX = shoreX;
                        WaterEdgeZ = shoreZ;
                        HasWaterEdge = true;
                    }
                    break;
                }
            }
        }

        void EnterFlight(ref LandAnimal animal, float rigX, float rigZ, bool restart = false)
        {
            animal.Behaviour = LandAnimalBehaviour.Fleeing;
            if (restart || animal.Flee01 <= 0.01f)
            {
                // Run directly away from the rig, with the species' top speed.
                animal.HeadingRad = (float)Math.Atan2(animal.Z - rigZ, animal.X - rigX);
            }
        }

        void RunAway(ref LandAnimal animal, float dt, float rigX, float rigZ)
        {
            float away = (float)Math.Atan2(animal.Z - rigZ, animal.X - rigX);
            animal.HeadingRad = TurnToward(animal.HeadingRad, away, dt, 5.5f);
            float speed = WildlifeEcosystemRules.FleeSpeedFor(animal.Kind) * (0.55f + 0.45f * animal.Flee01) *
                          WeatherPaceScale;
            animal.SpeedMps = speed;
            Advance(ref animal, dt);
        }

        void TrotHome(ref LandAnimal animal, float dt)
        {
            float homeDx = animal.HomeX - animal.X;
            float homeDz = animal.HomeZ - animal.Z;
            float homeDistance = (float)Math.Sqrt(homeDx * homeDx + homeDz * homeDz);
            if (homeDistance <= 4f || homeDistance > WildlifeEcosystemRules.TrotHomeRadiusMeters * 3f)
            {
                // Home again (or hopelessly lost — reset rather than run forever).
                // Home, but an exhausted animal stands and recovers until its cooldown has run out.
                if (homeDistance <= 4f && animal.CooldownSeconds <= 0f) animal.Behaviour = LandAnimalBehaviour.Grazing;
                animal.SpeedMps = 0f;
                return;
            }
            animal.HeadingRad = TurnToward(animal.HeadingRad, (float)Math.Atan2(homeDz, homeDx), dt, 3.2f);
            animal.SpeedMps = WildlifeEcosystemRules.TrotSpeedMps * WeatherPaceScale;
            Advance(ref animal, dt);
        }

        void Advance(ref LandAnimal animal, float dt)
        {
            float speed = animal.SpeedMps;
            if (speed <= WildlifeEcosystemRules.FleeExitSpeedMps) return;
            float stepX = (float)Math.Cos(animal.HeadingRad) * speed * dt;
            float stepZ = (float)Math.Sin(animal.HeadingRad) * speed * dt;
            float nextX = animal.X + stepX;
            float nextZ = animal.Z + stepZ;

            // Water is a wall for everything but the heron: turn back rather than swim.
            if (!WildlifeEcosystemRules.IsStandableGround(animal.Kind, DepthAt(nextX, nextZ)))
            {
                animal.HeadingRad += (float)Math.PI * 0.65f;
                animal.SpeedMps = speed * 0.6f;
                return;
            }
            // Stay on the mainland.
            if (nextX < 1f || nextZ < 1f || nextX > WorldConstants.WorldSizeMeters - 1f ||
                nextZ > WorldConstants.WorldSizeMeters - 1f)
            {
                animal.HeadingRad += (float)Math.PI * 0.65f;
                return;
            }

            animal.X = nextX;
            animal.Z = nextZ;
            float stride = WildlifeEcosystemRules.StrideFor(animal.Kind);
            animal.StridePhase = (animal.StridePhase + speed * dt / Math.Max(0.2f, stride)) % 1f;
        }

        static float TurnToward(float heading, float target, float dt, float radiansPerSecond)
        {
            float delta = target - heading;
            while (delta > Math.PI) delta -= (float)(Math.PI * 2.0);
            while (delta < -Math.PI) delta += (float)(Math.PI * 2.0);
            float maxTurn = radiansPerSecond * dt;
            return heading + MathUtil.Clamp(delta, -maxTurn, maxTurn);
        }

        public bool TryGet(int index, out LandAnimal animal)
        {
            if (index < 0 || index >= _count)
            {
                animal = default;
                return false;
            }
            animal = _animals[index];
            return true;
        }

        public override string ToString() =>
            "land " + _biome + " x" + _count + " (fleeing " + FleeingCount + ", alert " + AlertCount + ") seed=" + _seed;
    }

    /// <summary>
    /// The pooled fish shoal. Fish only exist where the hydrology says there is water at least
    /// <see cref="WildlifeEcosystemRules.FishMinDepthMeters"/> deep, so a shoal is a property of a water body rather
    /// than of the camera.
    /// </summary>
    public sealed class FishSchoolPool
    {
        readonly Fish[] _fish = new Fish[WildlifeEcosystemRules.MaxFish];
        // Phase J boids: pre-allocated scratch, so schooling never allocates per frame.
        readonly float[] _boidX = new float[WildlifeEcosystemRules.MaxFish];
        readonly float[] _boidZ = new float[WildlifeEcosystemRules.MaxFish];
        readonly float[] _boidHx = new float[WildlifeEcosystemRules.MaxFish];
        readonly float[] _boidHz = new float[WildlifeEcosystemRules.MaxFish];
        int _count;
        int _capacityLimit = WildlifeEcosystemRules.FishMobile;
        WorldBiome _biome = WorldBiome.Forest;
        WetlandWaterState _waterState = WetlandWaterState.LowWater;
        ulong _seed;

        /// <summary>Water-depth query; defaults to the deterministic hydrology.</summary>
        public Func<float, float, WetlandWaterState, float> WaterDepthMeters { get; set; }

        public int CapacityLimit
        {
            get => _capacityLimit;
            set => _capacityLimit = value <= 0 ? 0 : (value > WildlifeEcosystemRules.MaxFish
                ? WildlifeEcosystemRules.MaxFish : value);
        }

        public int Count => _count;


        public int DartedCount { get; private set; }
        public WorldBiome Biome => _biome;
        public FishKind Kind { get; private set; } = FishKind.None;

        readonly SplashRipple[] _ripples = new SplashRipple[WildlifeEcosystemRules.MaxRipples];
        int _rippleCount;

        /// <summary>How many splash rings are alive right now.</summary>
        public int RippleCount => _rippleCount;

        /// <summary>One live splash ring, oldest first. Returns false past <see cref="RippleCount"/>.</summary>
        public bool TryGetRipple(int index, out SplashRipple ripple)
        {
            if (index < 0 || index >= _rippleCount)
            {
                ripple = default;
                return false;
            }
            ripple = _ripples[index];
            return true;
        }

        void AddRipple(float x, float z, float strength)
        {
            // A full buffer drops its oldest ring: a spooked shoal never leaves more than a handful of rings.
            if (_rippleCount == _ripples.Length)
            {
                for (int i = 1; i < _rippleCount; i++) _ripples[i - 1] = _ripples[i];
                _rippleCount--;
            }
            _ripples[_rippleCount++] = new SplashRipple
            {
                X = x, Z = z, AgeSeconds = 0f, Strength = MathUtil.Clamp01(strength)
            };
        }

        void AgeRipples(float dt)
        {
            for (int i = _rippleCount - 1; i >= 0; i--)
            {
                _ripples[i].AgeSeconds += dt;
                if (_ripples[i].AgeSeconds < WildlifeEcosystemRules.RippleLifetimeSeconds) continue;
                for (int j = i + 1; j < _rippleCount; j++) _ripples[j - 1] = _ripples[j];
                _rippleCount--;
            }
        }

        float DepthAt(float x, float z)
        {
            var query = WaterDepthMeters;
            return query != null ? query(x, z, _waterState) : WorldHydrology.WaterDepthAt(x, z, _waterState);
        }

        /// <summary>
        /// Lays the shoal out inside the water nearest the rig. A centre with no deep water in range fields no fish —
        /// which is the honest answer, and why a shoal appears when you reach the ford and not before.
        /// </summary>
        public void Reset(ulong seed, WorldBiome biome, WetlandWaterState waterState, float centreX, float centreZ)
        {
            _seed = seed;
            _biome = biome;
            _waterState = waterState;
            DartedCount = 0;
            _rippleCount = 0;
            Kind = WildlifeEcosystemRules.FishKindFor(biome);
            var random = new StableRandom(seed ^ 0x5EEDF15BUL);
            int wanted = Math.Min(_capacityLimit, WildlifeEcosystemRules.FishCountFor(_capacityLimit));
            _count = 0;
            for (int i = 0; i < _fish.Length; i++)
            {
                if (i >= wanted || !TryPlace(ref random, centreX, centreZ, out var fish))
                {
                    _fish[i] = default;
                    continue;
                }
                fish.Kind = Kind;
                fish.HeadingRad = (float)(random.NextDouble() * Math.PI * 2.0);
                fish.SwimPhase = (float)random.NextDouble();
                fish.DepthMeters = WildlifeEcosystemRules.ClampSwimDepth(
                    WildlifeEcosystemRules.FishSwimDepthMinMeters +
                    (float)random.NextDouble() * (WildlifeEcosystemRules.FishSwimDepthMaxMeters -
                                                  WildlifeEcosystemRules.FishSwimDepthMinMeters));
                fish.SpeedMps = 0.25f + 0.2f * (float)random.NextDouble();
                fish.ScatterRemainingSeconds = 0f;
                _fish[_count++] = fish;
            }
        }

        bool TryPlace(ref StableRandom random, float centreX, float centreZ, out Fish fish)
        {
            fish = default;
            for (int attempt = 0; attempt < WildlifeEcosystemRules.SpawnAttempts; attempt++)
            {
                double angle = random.NextDouble() * Math.PI * 2.0;
                double radius = WildlifeEcosystemRules.SpawnMinRadiusMeters * 0.35 +
                                (WildlifeEcosystemRules.SpawnMaxRadiusMeters * 0.6) * random.NextDouble();
                float x = centreX + (float)Math.Cos(angle) * (float)radius;
                float z = centreZ + (float)Math.Sin(angle) * (float)radius;
                if (x < 0f || z < 0f || x >= WorldConstants.WorldSizeMeters || z >= WorldConstants.WorldSizeMeters)
                    continue;
                float depth = DepthAt(x, z);
                if (!WildlifeEcosystemRules.IsFishableWater(depth)) continue;
                fish = new Fish { X = x, Z = z, DepthMeters = WildlifeEcosystemRules.FishSwimDepthMinMeters };
                return true;
            }
            return false;
        }

        /// <summary>
        /// One step. <paramref name="wakeStrength"/> is the water view's own wake number (0..1): above
        /// <see cref="WildlifeEcosystemRules.FishWakeThreshold"/> and within
        /// <see cref="WildlifeEcosystemRules.FishWakeRadiusMeters"/> the shoal darts away and dives, then regroups.
        /// </summary>
        public void Step(float deltaSeconds, float rigX, float rigZ, float wakeStrength, float timeSeconds)
        {
            float dt = MathUtil.Clamp(deltaSeconds, 0f, 0.25f);
            if (dt <= 0f) return;
            int darted = 0;
            // Boids: the calm schools steer by their neighbours. Snapshot positions and headings first, so every
            // fish steers from the same frame rather than from a half-updated shoal.
            for (int i = 0; i < _count; i++)
            {
                if (!_fish[i].Alive) continue;
                _boidX[i] = _fish[i].X;
                _boidZ[i] = _fish[i].Z;
                _boidHx[i] = (float)Math.Cos(_fish[i].HeadingRad);
                _boidHz[i] = (float)Math.Sin(_fish[i].HeadingRad);
            }
            for (int i = 0; i < _count; i++)
            {
                var fish = _fish[i];
                if (!fish.Alive) continue;

                float dx = fish.X - rigX;
                float dz = fish.Z - rigZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                bool wake = wakeStrength > WildlifeEcosystemRules.FishWakeThreshold &&
                            distance <= WildlifeEcosystemRules.FishWakeRadiusMeters;

                if (wake && fish.ScatterRemainingSeconds <= 0f)
                {
                    fish.ScatterRemainingSeconds = WildlifeEcosystemRules.FishScatterSeconds;
                    fish.HeadingRad = (float)Math.Atan2(dz, dx);
                    // A fish that bolts leaves a ring on the surface: the diegetic hint that something is down there.
                    AddRipple(fish.X, fish.Z, 0.55f + 0.45f * MathUtil.Clamp01(wakeStrength));
                }

                if (fish.ScatterRemainingSeconds > 0f)
                {
                    fish.ScatterRemainingSeconds = Math.Max(0f, fish.ScatterRemainingSeconds - dt);
                    darted++;
                    // Dart away fast and deeper, then ease back up as the timer runs out.
                    float urgency = fish.ScatterRemainingSeconds / WildlifeEcosystemRules.FishScatterSeconds;
                    fish.SpeedMps = 1.2f + 1.1f * urgency;
                    fish.DepthMeters = WildlifeEcosystemRules.ClampSwimDepth(
                        WildlifeEcosystemRules.FishSwimDepthMaxMeters + 0.12f * urgency);
                    fish.Dart01 = MathUtil.Clamp(fish.Dart01 + dt * 4f, 0f, 1f);
                }
                else
                {
                    fish.SpeedMps = 0.22f + 0.18f * (float)Math.Sin(timeSeconds * 0.7f + fish.SwimPhase);
                    fish.DepthMeters = WildlifeEcosystemRules.ClampSwimDepth(
                        fish.DepthMeters + (WildlifeEcosystemRules.FishSwimDepthMinMeters - fish.DepthMeters) * dt * 0.6f);
                    fish.Dart01 = MathUtil.Clamp(fish.Dart01 - dt * 1.5f, 0f, 1f);
                    // Calm water: a gentle wander, and the odd surface breach.
                    fish.HeadingRad += (float)Math.Sin(timeSeconds * 0.9f + fish.SwimPhase * 6.28f) * dt * 0.6f;
                    // Schooling: blend the wander with the boids steer (separation, alignment, cohesion).
                    WildlifeLifelikeRules.BoidSteer(_boidX, _boidZ, _boidHx, _boidHz, _count, i,
                        out float steerX, out float steerZ);
                    if (steerX * steerX + steerZ * steerZ > 1e-6f)
                        fish.HeadingRad = WildlifeLifelikeRules.TurnToward(fish.HeadingRad,
                            (float)Math.Atan2(steerZ, steerX), dt, 1.4f);
                    float previousBreach = fish.Breach01;
                    fish.Breach01 = MathUtil.Clamp01(
                        (float)Math.Sin(timeSeconds * 0.55f + fish.SwimPhase * 6.28f) * 1.6f - 1.25f);
                    // The frame a breach peaks, the water remembers it.
                    if (previousBreach < 0.6f && fish.Breach01 >= 0.6f) AddRipple(fish.X, fish.Z, 0.35f);
                }

                float stepX = (float)Math.Cos(fish.HeadingRad) * fish.SpeedMps * dt;
                float stepZ = (float)Math.Sin(fish.HeadingRad) * fish.SpeedMps * dt;
                float nextX = fish.X + stepX;
                float nextZ = fish.Z + stepZ;
                if (WildlifeEcosystemRules.IsFishableWater(DepthAt(nextX, nextZ)))
                {
                    fish.X = nextX;
                    fish.Z = nextZ;
                }
                else
                {
                    // The bank: turn along it rather than beaching.
                    fish.HeadingRad += (float)Math.PI * (0.5f + 0.25f * (fish.SwimPhase - 0.5f));
                }

                fish.SwimPhase = (fish.SwimPhase + fish.SpeedMps * dt * 1.6f) % 1f;
                float surface = SurfaceY(fish.X, fish.Z);
                fish.Y = surface - fish.DepthMeters + fish.Breach01 * 0.18f;
                _fish[i] = fish;
            }
            DartedCount = darted;
            AgeRipples(dt);
        }

        float SurfaceY(float x, float z)
        {
            var noise = DefaultNoise;
            return noise.BaseHeight(x, z) + DepthAt(x, z);
        }

        static readonly NoiseField DefaultNoise = new NoiseField();

        public bool TryGet(int index, out Fish fish)
        {
            if (index < 0 || index >= _count)
            {
                fish = default;
                return false;
            }
            fish = _fish[index];
            return true;
        }

        public override string ToString() =>
            "fish " + _biome + " " + Kind + " x" + _count + " (darted " + DartedCount + ") seed=" + _seed;
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.Platform;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase I3 (and its I3.1 realism pass): the renderer for <see cref="LandAnimalPool"/> and
    /// <see cref="FishSchoolPool"/> at LEVEL 5+.
    ///
    /// Every body is sculpted **once** in <see cref="Awake"/> as a lofted low-poly mesh — a tapered torso with a
    /// deeper ribcage and a tucked waist, an arched neck, a wedge head, legs with a knee bend, antlers with brow
    /// tines; fish get a five-ring fusiform body, swept fins and a forked tail. Coat colours are baked into the
    /// mesh as **per-vertex colours** (`Wayfinder/InstancedLit` multiplies them by the base colour), so a chestnut
    /// back fading into a cream belly costs exactly the same as a flat grey box: one instanced draw call per
    /// species.
    ///
    /// The animals are planted on the ground the player can actually see: a downward <c>Physics.Raycast</c> from
    /// <see cref="GroundSnapRules.ProbeHeightMeters"/> cached per animal (BOG 1 on the Moto G45 was every deer and
    /// boar drawn inside the streamed terrain because the feet were put on <c>NoiseField.BaseHeight</c> while the
    /// visible ground came from the chunk meshes). A soft contact disc sits under each body, the hop arc and stride
    /// pitch are driven by stride phase, and the head nods while grazing. Fish spawn splash rings when they spook
    /// or breach, so still water tells you something is down there.
    ///
    /// The simulation itself is engine-free (<see cref="WildlifeEcosystemRules"/>); this class only turns state into
    /// matrices. No colliders, no NavMesh, no skinned meshes, no per-frame allocation, everything destroyed in
    /// <see cref="OnDestroy"/>.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(226)]
    public sealed class WildlifeEcosystemView : MonoBehaviour
    {
        /// <summary>Lowest LEVEL that draws the ecosystem.</summary>
        public static int MinimumLevel => WildlifeEcosystemRules.MinimumLevel;
        /// <summary>Seconds between biome / water-state / centre re-checks.</summary>
        public const float ReseedIntervalSeconds = 1f;
        /// <summary>How far the rig may travel before the herd and the shoal are re-laid out (metres).</summary>
        public const float ReseedDistanceMeters = 120f;
        /// <summary>Height of the contact shadow above the ground, so it never z-fights the terrain.</summary>
        public const float ContactShadowLiftMeters = 0.02f;
        /// <summary>Radius scale of the contact disc under each animal (× the species' body width).</summary>
        public const float ContactShadowScale = 1.1f;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public VehicleController controller;
        public Camera cameraOverride;
        public WorldStreamer worldStreamer;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public int levelOverride;
        public bool freezeForCapture;
        public float frozenTimeSeconds = 12.5f;

        public bool Active { get; private set; }
        public int LiveCount { get; private set; }
        public int LandAnimalCount => _land.Count;
        public int FishCount => _fish.Count;
        public int FleeingCount => _land.FleeingCount;
        public int DartedFishCount => _fish.DartedCount;
        public int RippleCount => _fish.RippleCount;

        /// <summary>
        /// Phase I4: the climate's speed multiplier for land animals (1 = fair weather, 0.55 in a downpour).
        /// Forwarded to the pool, which clamps it, so a storm slows the herd without freezing it.
        /// </summary>
        public float weatherPaceScale
        {
            get => _land.WeatherPaceScale;
            set => _land.WeatherPaceScale = value;
        }
        public string LastNote { get; private set; } = "ecosystem idle";
        public LandAnimalPool Land => _land;
        public FishSchoolPool FishShoal => _fish;

        readonly LandAnimalPool _land = new LandAnimalPool();
        VehicleLightRig _lightRig;
        float _lightSearchIn;
        readonly FishSchoolPool _fish = new FishSchoolPool();
        readonly NoiseField _noise = new NoiseField();
        readonly Matrix4x4[] _chunk = new Matrix4x4[WildlifeEcosystemRules.MaxFish];
        readonly SplashRipple[] _ripples = new SplashRipple[WildlifeEcosystemRules.MaxRipples];
        float _time;
        float _reseedIn = ReseedIntervalSeconds;
        bool _hornRequested;
        WorldBiome _seededBiome = (WorldBiome)(-1);
        WetlandWaterState _seededWater;
        Vector3 _seedCentre;

        // BUG 1: the camera snap of each animal's ground, probed from the physics scene rather than assumed from
        // the analytic height field. One entry per land-animal slot; re-probed only when the animal has moved a
        // metre, so a herd of 16 costs a handful of raycasts per second and none per frame.
        // Slots 0..15 are the land animals; the splash rings use the next MaxRipples slots, so a ring is planted on
        // the same probed surface as the animal that made it instead of on the analytic height field.
        const int GroundSlots = WildlifeEcosystemRules.MaxLandAnimals + WildlifeEcosystemRules.MaxRipples;
        readonly float[] _groundY = new float[GroundSlots];
        readonly Vector2[] _groundProbe = new Vector2[GroundSlots];
        readonly bool[] _groundProbed = new bool[GroundSlots];
        bool _groundDivergenceLogged;

        // Allocated in Awake, never in a field initializer: a MonoBehaviour field initializer runs inside the
        // constructor, where Unity refuses to create native objects (KI-056).
        Mesh[] _landMeshes;
        Mesh[] _fishMeshes;
        Material[] _landMaterials;
        Material[] _fishMaterials;
        Mesh _contactShadowMesh;
        Material _contactShadowMaterial;
        Mesh _rippleRingMesh;
        Material _rippleMaterial;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = FindFirstObjectByType<VehicleController>();
            if (cameraOverride == null && driver != null) cameraOverride = driver.Camera;
            if (worldStreamer == null) worldStreamer = FindFirstObjectByType<WorldStreamer>();
            if (worldStreamer != null)
            {
                // One delegate, created once: the pool asks the streamer's route graph for road distance.
                _land.RoadDistanceMeters = worldStreamer.DistanceToRoadEdgeMeters;
            }

            _landMeshes = new Mesh[7];
            _fishMeshes = new Mesh[3];
            _landMaterials = new Material[7];
            _fishMaterials = new Material[3];
            BuildLandMeshes();
            BuildFishMeshes();
            BuildOverlays();
        }

        // ------------------------------------------------------------------------------------------------ meshes

        /// <summary>
        /// Vertex/index/colour accumulator with two primitives that matter: a lofted tube (rings along a path) and a
        /// flat fan. Everything an animal is made of is one of those — body, neck, head, legs, horns, tail, fins.
        /// </summary>
        sealed class MeshBuilder
        {
            readonly List<Vector3> _vertices = new List<Vector3>(256);
            readonly List<int> _triangles = new List<int>(512);
            readonly List<Color> _colors = new List<Color>(256);

            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c, Color colour)
            {
                int first = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                _vertices.Add(c);
                for (int i = 0; i < 3; i++) _colors.Add(colour);
                _triangles.Add(first);
                _triangles.Add(first + 1);
                _triangles.Add(first + 2);
            }

            /// <summary>A quad wound counter-clockwise when seen from its front face.</summary>
            public void AddQuad(Vector3 a, Vector3 b, Vector3 c, Vector3 d, Color colour)
            {
                AddTriangle(a, b, c, colour);
                AddTriangle(a, c, d, colour);
            }

            static Quaternion BasisFor(Vector3 axis)
            {
                var direction = axis.sqrMagnitude > 1e-8f ? axis.normalized : Vector3.forward;
                // LookRotation is degenerate when the axis is (anti)parallel to its up vector — true for legs.
                var up = Mathf.Abs(Vector3.Dot(direction, Vector3.up)) > 0.95f ? Vector3.forward : Vector3.up;
                return Quaternion.LookRotation(direction, up);
            }

            static Vector3 TangentAt(Vector3[] path, int index)
            {
                if (path.Length < 2) return Vector3.forward;
                if (index == 0) return path[1] - path[0];
                if (index == path.Length - 1) return path[index] - path[index - 1];
                return path[index + 1] - path[index - 1];
            }

            /// <summary>
            /// A lofted body part: <paramref name="path"/> centres, one elliptical radius per ring, with a smooth
            /// back→belly gradient across each ring and an optional darker tip (a hoof, a muzzle, a fin edge).
            /// This is what turns boxes into animals.
            /// </summary>
            public void AddLoft(Vector3[] path, Vector2[] radii, Color back, Color belly, Color tip, int sides = 8,
                bool capStart = true, bool capEnd = true, float tipRingFraction = 0.34f)
            {
                int rings = path.Length;
                int firstRing = _vertices.Count;
                for (int ring = 0; ring < rings; ring++)
                {
                    var basis = BasisFor(TangentAt(path, ring));
                    bool tipped = rings > 1 && ring == rings - 1;
                    var top = tipped ? Color.Lerp(back, tip, tipRingFraction) : back;
                    for (int side = 0; side < sides; side++)
                    {
                        float angle = (float)(side / (double)sides * System.Math.PI * 2.0);
                        float sin = Mathf.Sin(angle);
                        var offset = basis * new Vector3(Mathf.Cos(angle) * radii[ring].x, sin * radii[ring].y, 0f);
                        _vertices.Add(path[ring] + offset);
                        // Belly weight peaks at the bottom of the ring, so a deer reads as dark on the back and
                        // pale underneath without a per-species material.
                        float bellyWeight = Mathf.Clamp01(0.5f - 0.5f * sin);
                        _colors.Add(Color.Lerp(top, belly, bellyWeight * 0.85f));
                    }
                }

                for (int ring = 0; ring < rings - 1; ring++)
                {
                    for (int side = 0; side < sides; side++)
                    {
                        int nextSide = (side + 1) % sides;
                        int a = firstRing + ring * sides + side;
                        int b = firstRing + ring * sides + nextSide;
                        int c = firstRing + (ring + 1) * sides + nextSide;
                        int d = firstRing + (ring + 1) * sides + side;
                        _triangles.Add(a);
                        _triangles.Add(b);
                        _triangles.Add(c);
                        _triangles.Add(a);
                        _triangles.Add(c);
                        _triangles.Add(d);
                    }
                }

                if (capStart) AddCap(path[0], firstRing, sides, _colors[firstRing], reverse: true);
                if (capEnd)
                {
                    int lastRing = firstRing + (rings - 1) * sides;
                    AddCap(path[rings - 1], lastRing, sides, _colors[lastRing], reverse: false);
                }
            }

            void AddCap(Vector3 centre, int firstRingVertex, int sides, Color colour, bool reverse)
            {
                int centreIndex = _vertices.Count;
                _vertices.Add(centre);
                _colors.Add(colour);
                for (int side = 0; side < sides; side++)
                {
                    int nextSide = (side + 1) % sides;
                    _triangles.Add(centreIndex);
                    _triangles.Add(reverse ? firstRingVertex + nextSide : firstRingVertex + side);
                    _triangles.Add(reverse ? firstRingVertex + side : firstRingVertex + nextSide);
                }
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.vertices = _vertices.ToArray();
                mesh.triangles = _triangles.ToArray();
                mesh.colors = _colors.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>The coat palette of one species: back, belly and the accent used on hooves, muzzles and tips.</summary>
        readonly struct Coat
        {
            public readonly Color Back;
            public readonly Color Belly;
            public readonly Color Tip;
            public readonly Color Accent;

            public Coat(Color back, Color belly, Color tip, Color accent)
            {
                Back = back;
                Belly = belly;
                Tip = tip;
                Accent = accent;
            }
        }

        static Color Hex(int rgb) => new Color(
            ((rgb >> 16) & 0xFF) / 255f, ((rgb >> 8) & 0xFF) / 255f, (rgb & 0xFF) / 255f);

        // Authored palettes (I3.1): warm chestnut stag, slate ibex, burnt-sienna fox, dusty coyote, slate-blue
        // heron, brass-eyed trout, bronze carp.
        static readonly Coat DeerCoat = new Coat(Hex(0x6B4B2E), Hex(0xE3DAC9), Hex(0x261E18), Hex(0xCFC4AE));
        static readonly Coat IbexCoat = new Coat(Hex(0x6E655B), Hex(0xB9B1A5), Hex(0x2B2724), Hex(0x3A342E));
        static readonly Coat FoxCoat = new Coat(Hex(0xB5491F), Hex(0xF0E4CE), Hex(0x2A2422), Hex(0xF7F2E7));
        static readonly Coat CoyoteCoat = new Coat(Hex(0x9A8261), Hex(0xE4D8BF), Hex(0x30291F), Hex(0x7E766B));
        static readonly Coat HeronCoat = new Coat(Hex(0x7D8B99), Hex(0xE6EAEC), Hex(0xC9A227), Hex(0x44505C));
        static readonly Coat DogCoat = new Coat(Hex(0x6E5B4A), Hex(0xCDBEAB), Hex(0x2A231D), Hex(0x8C7A66));
        static readonly Coat TroutCoat = new Coat(Hex(0x4B6155), Hex(0xB8C4BF), Hex(0x8E7A63), Hex(0x2E3A33));
        static readonly Coat CarpCoat = new Coat(Hex(0x8F6A2E), Hex(0xD9BF86), Hex(0x5A411C), Hex(0x6B4E22));

        /// <summary>A four-ring torso: deep ribcage, tucked waist, rounded haunch.</summary>
        static void AddTorso(MeshBuilder builder, float length, float chestDepth, float waistDepth, float width,
            float height, Coat coat, int sides = 8)
        {
            var path = new[]
            {
                new Vector3(0f, height - chestDepth * 0.10f, -length * 0.50f), // haunch
                new Vector3(0f, height - waistDepth * 0.05f, -length * 0.18f), // tuck
                new Vector3(0f, height, length * 0.22f),                        // ribcage
                new Vector3(0f, height - 0.02f, length * 0.50f)                 // chest/shoulder
            };
            var radii = new[]
            {
                new Vector2(width * 0.46f, chestDepth * 0.52f),
                new Vector2(width * 0.40f, waistDepth * 0.52f),
                new Vector2(width * 0.50f, chestDepth * 0.56f),
                new Vector2(width * 0.38f, chestDepth * 0.44f)
            };
            builder.AddLoft(path, radii, coat.Back, coat.Belly, coat.Back, sides);
        }

        /// <summary>A leg with a knee/hock bend, darkening to a hoof at the bottom.</summary>
        static void AddLeg(MeshBuilder builder, float x, float z, float top, float knee, float foot, Coat coat,
            float thickness = 0.055f, float bend = 0.05f)
        {
            var path = new[]
            {
                new Vector3(x, top, z),
                new Vector3(x + bend * 0.35f, top * 0.55f, z + bend),
                new Vector3(x + bend * 0.6f, knee * 0.5f, z + bend * 1.4f),
                new Vector3(x + bend, foot, z + bend * 1.6f)
            };
            var radii = new[]
            {
                new Vector2(thickness * 1.25f, thickness * 1.25f),
                new Vector2(thickness, thickness),
                new Vector2(thickness * 0.72f, thickness * 0.72f),
                new Vector2(thickness * 0.6f, thickness * 0.6f)
            };
            builder.AddLoft(path, radii, coat.Back, coat.Belly, coat.Tip, sides: 6, tipRingFraction: 0.9f);
        }

        /// <summary>Neck → head → muzzle as one loft, arched by the caller's path.</summary>
        static void AddNeckAndHead(MeshBuilder builder, Vector3 shoulder, Vector3 head, Vector3 muzzle, Coat coat,
            float neckThickness, float headSize)
        {
            var neck = new[]
            {
                shoulder,
                Vector3.Lerp(shoulder, head, 0.55f) + new Vector3(0f, 0.03f, 0f),
                head
            };
            var neckRadii = new[]
            {
                new Vector2(neckThickness * 1.25f, neckThickness * 1.35f),
                new Vector2(neckThickness, neckThickness * 1.1f),
                new Vector2(neckThickness * 0.78f, neckThickness * 0.85f)
            };
            builder.AddLoft(neck, neckRadii, coat.Back, coat.Belly, coat.Back, sides: 7);

            var headPath = new[] { head, Vector3.Lerp(head, muzzle, 0.55f), muzzle };
            var headRadii = new[]
            {
                new Vector2(headSize, headSize * 0.95f),
                new Vector2(headSize * 0.72f, headSize * 0.7f),
                new Vector2(headSize * 0.4f, headSize * 0.4f)
            };
            builder.AddLoft(headPath, headRadii, coat.Back, coat.Belly, coat.Tip, sides: 6, tipRingFraction: 0.95f);
        }

        static void AddEars(MeshBuilder builder, Vector3 head, float span, float height, Coat coat)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var root = head + new Vector3(side * span * 0.5f, height * 0.25f, -0.01f);
                var tip = root + new Vector3(side * span * 0.42f, height, -0.04f);
                var back = root + new Vector3(side * span * 0.1f, 0f, -0.09f);
                var front = root + new Vector3(0f, 0f, 0.07f);
                builder.AddTriangle(root, tip, back, coat.Back);
                builder.AddTriangle(root, front, tip, coat.Belly);
            }
        }

        /// <summary>Deer/ibex antlers or horns: a main beam plus tines, lofted as thin tapered tubes.</summary>
        static void AddAntlers(MeshBuilder builder, Vector3 head, float scale, Coat coat, bool curved)
        {
            for (int side = -1; side <= 1; side += 2)
            {
                var root = head + new Vector3(side * 0.05f * scale, 0.05f * scale, -0.02f);
                Vector3 mid, tip;
                if (curved)
                {
                    // Ibex: swept back over the shoulders in a segmented arc.
                    mid = root + new Vector3(side * 0.05f * scale, 0.13f * scale, -0.22f * scale);
                    tip = root + new Vector3(side * 0.07f * scale, 0.16f * scale, -0.46f * scale);
                }
                else
                {
                    mid = root + new Vector3(side * 0.09f * scale, 0.26f * scale, -0.06f * scale);
                    tip = root + new Vector3(side * 0.17f * scale, 0.42f * scale, 0.04f * scale);
                }
                var beam = new[] { root, mid, tip };
                var radii = new[]
                {
                    new Vector2(0.028f * scale, 0.028f * scale),
                    new Vector2(0.02f * scale, 0.02f * scale),
                    new Vector2(0.009f * scale, 0.009f * scale)
                };
                builder.AddLoft(beam, radii, coat.Accent, coat.Accent, coat.Accent, sides: 5, tipRingFraction: 0.4f);

                if (curved) continue;
                // Brow tine forward, then an upper tine — what makes it read as an antler and not a spike.
                var browRoot = Vector3.Lerp(root, mid, 0.35f);
                builder.AddLoft(
                    new[] { browRoot, browRoot + new Vector3(side * 0.03f * scale, 0.05f * scale, 0.16f * scale) },
                    new[] { new Vector2(0.016f * scale, 0.016f * scale), new Vector2(0.006f * scale, 0.006f * scale) },
                    coat.Accent, coat.Accent, coat.Accent, sides: 4);
                var upperRoot = Vector3.Lerp(mid, tip, 0.45f);
                builder.AddLoft(
                    new[] { upperRoot, upperRoot + new Vector3(side * 0.12f * scale, 0.1f * scale, -0.03f * scale) },
                    new[] { new Vector2(0.014f * scale, 0.014f * scale), new Vector2(0.005f * scale, 0.005f * scale) },
                    coat.Accent, coat.Accent, coat.Accent, sides: 4);
            }
        }

        static void AddTail(MeshBuilder builder, Vector3 root, Vector3 tip, float thickness, Coat coat, bool brush)
        {
            var mid = Vector3.Lerp(root, tip, 0.55f);
            if (brush)
            {
                // A fox's brush: three tapering segments, cream at the tip.
                var path = new[] { root, mid, Vector3.Lerp(root, tip, 0.82f), tip };
                var radii = new[]
                {
                    new Vector2(thickness * 0.8f, thickness * 0.8f),
                    new Vector2(thickness * 1.5f, thickness * 1.5f),
                    new Vector2(thickness * 1.2f, thickness * 1.2f),
                    new Vector2(thickness * 0.4f, thickness * 0.4f)
                };
                builder.AddLoft(path, radii, coat.Back, coat.Belly, coat.Accent, sides: 6, tipRingFraction: 0.85f);
                return;
            }
            builder.AddLoft(new[] { root, mid, tip },
                new[]
                {
                    new Vector2(thickness, thickness), new Vector2(thickness * 0.7f, thickness * 0.7f),
                    new Vector2(thickness * 0.35f, thickness * 0.35f)
                },
                coat.Back, coat.Belly, coat.Accent, sides: 5, tipRingFraction: 0.9f);
        }

        // --------------------------------------------------------------------------------------- species meshes

        static Mesh BuildDeerMesh(string name, Coat coat, float scale, bool antlers)
        {
            var b = new MeshBuilder();
            AddTorso(b, 1.30f * scale, 0.30f * scale, 0.24f * scale, 0.30f * scale, 0.98f * scale, coat);
            AddNeckAndHead(b,
                new Vector3(0f, 0.98f * scale, 0.56f * scale),
                new Vector3(0f, 1.28f * scale, 0.70f * scale),
                new Vector3(0f, 1.26f * scale, 0.92f * scale),
                coat, 0.075f * scale, 0.075f * scale);
            AddEars(b, new Vector3(0f, 1.30f * scale, 0.70f * scale), 0.16f * scale, 0.13f * scale, coat);
            if (antlers) AddAntlers(b, new Vector3(0f, 1.33f * scale, 0.70f * scale), scale, coat, curved: false);
            else AddAntlers(b, new Vector3(0f, 1.32f * scale, 0.70f * scale), 0.55f * scale, coat, curved: true);
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0 ? -1f : 1f) * 0.13f * scale;
                float z = ((i & 2) == 0 ? 0.40f : -0.42f) * scale;
                AddLeg(b, x, z, 0.92f * scale, 0.55f * scale, 0f, coat, 0.048f * scale,
                    bend: ((i & 2) == 0 ? 0.03f : -0.04f) * scale);
            }
            // White rump patch and a lifted tail.
            AddTail(b, new Vector3(0f, 0.94f * scale, -0.62f * scale),
                new Vector3(0f, 1.02f * scale, -0.78f * scale), 0.035f * scale, coat, brush: false);
            return b.Build(name);
        }

        static Mesh BuildFoxMesh(string name, Coat coat, float scale)
        {
            var b = new MeshBuilder();
            AddTorso(b, 0.92f * scale, 0.22f * scale, 0.17f * scale, 0.22f * scale, 0.46f * scale, coat);
            AddNeckAndHead(b,
                new Vector3(0f, 0.46f * scale, 0.40f * scale),
                new Vector3(0f, 0.52f * scale, 0.50f * scale),
                new Vector3(0f, 0.50f * scale, 0.70f * scale),
                coat, 0.055f * scale, 0.055f * scale);
            AddEars(b, new Vector3(0f, 0.55f * scale, 0.50f * scale), 0.12f * scale, 0.16f * scale, coat);
            for (int i = 0; i < 4; i++)
            {
                float x = ((i & 1) == 0 ? -1f : 1f) * 0.09f * scale;
                float z = ((i & 2) == 0 ? 0.28f : -0.30f) * scale;
                AddLeg(b, x, z, 0.40f * scale, 0.22f * scale, 0f, coat, 0.032f * scale,
                    bend: ((i & 2) == 0 ? 0.02f : -0.03f) * scale);
            }
            AddTail(b, new Vector3(0f, 0.44f * scale, -0.46f * scale),
                new Vector3(0f, 0.52f * scale, -0.86f * scale), 0.05f * scale, coat, brush: true);
            return b.Build(name);
        }

        static Mesh BuildHeronMesh(string name, Coat coat, float scale)
        {
            var b = new MeshBuilder();
            // Teardrop body, tilted slightly nose-down the way a standing heron holds it.
            var body = new[]
            {
                new Vector3(0f, 0.60f * scale, -0.20f * scale),
                new Vector3(0f, 0.62f * scale, 0.02f * scale),
                new Vector3(0f, 0.58f * scale, 0.20f * scale)
            };
            var radii = new[]
            {
                new Vector2(0.10f * scale, 0.09f * scale),
                new Vector2(0.13f * scale, 0.12f * scale),
                new Vector2(0.09f * scale, 0.08f * scale)
            };
            b.AddLoft(body, radii, coat.Back, coat.Belly, coat.Back, sides: 7);

            // S-bend neck: back, up, forward, then the head.
            var neck = new[]
            {
                new Vector3(0f, 0.62f * scale, 0.18f * scale),
                new Vector3(0f, 0.80f * scale, 0.10f * scale),
                new Vector3(0f, 0.96f * scale, 0.16f * scale),
                new Vector3(0f, 1.04f * scale, 0.26f * scale)
            };
            var neckRadii = new[]
            {
                new Vector2(0.045f * scale, 0.05f * scale),
                new Vector2(0.032f * scale, 0.036f * scale),
                new Vector2(0.03f * scale, 0.033f * scale),
                new Vector2(0.036f * scale, 0.04f * scale)
            };
            b.AddLoft(neck, neckRadii, coat.Belly, coat.Belly, coat.Belly, sides: 6);

            // Dagger beak.
            b.AddLoft(
                new[] { new Vector3(0f, 1.04f * scale, 0.28f * scale), new Vector3(0f, 1.02f * scale, 0.52f * scale) },
                new[]
                {
                    new Vector2(0.026f * scale, 0.026f * scale), new Vector2(0.005f * scale, 0.005f * scale)
                },
                coat.Tip, coat.Tip, coat.Tip, sides: 4);

            // Dark slate wingtips: two thin wedges over the back.
            for (int side = -1; side <= 1; side += 2)
            {
                b.AddTriangle(
                    new Vector3(side * 0.03f * scale, 0.64f * scale, 0.05f * scale),
                    new Vector3(side * 0.11f * scale, 0.60f * scale, -0.06f * scale),
                    new Vector3(side * 0.04f * scale, 0.60f * scale, -0.20f * scale), coat.Accent);
                // Stilt leg with an ankle bend.
                var leg = new[]
                {
                    new Vector3(side * 0.05f * scale, 0.56f * scale, 0f),
                    new Vector3(side * 0.05f * scale, 0.34f * scale, 0.02f * scale),
                    new Vector3(side * 0.05f * scale, 0.16f * scale, -0.03f * scale),
                    new Vector3(side * 0.05f * scale, 0f, 0.02f * scale)
                };
                var legRadii = new[]
                {
                    new Vector2(0.022f * scale, 0.022f * scale), new Vector2(0.014f * scale, 0.014f * scale),
                    new Vector2(0.012f * scale, 0.012f * scale), new Vector2(0.016f * scale, 0.016f * scale)
                };
                b.AddLoft(leg, legRadii, coat.Accent, coat.Accent, coat.Tip, sides: 5);
            }
            return b.Build(name);
        }

        static Mesh BuildFishMesh(string name, Coat coat, float scale)
        {
            var b = new MeshBuilder();
            // Five rings: tapered snout, full gill, mid-body, narrowing peduncle, tail root.
            var body = new[]
            {
                new Vector3(0f, 0f, 0.30f * scale),
                new Vector3(0f, 0f, 0.16f * scale),
                new Vector3(0f, 0f, 0f),
                new Vector3(0f, 0f, -0.16f * scale),
                new Vector3(0f, 0f, -0.28f * scale)
            };
            var radii = new[]
            {
                new Vector2(0.018f * scale, 0.016f * scale),
                new Vector2(0.055f * scale, 0.048f * scale),
                new Vector2(0.065f * scale, 0.058f * scale),
                new Vector2(0.036f * scale, 0.034f * scale),
                new Vector2(0.018f * scale, 0.02f * scale)
            };
            b.AddLoft(body, radii, coat.Back, coat.Belly, coat.Back, sides: 8);

            // Swept dorsal fin.
            b.AddTriangle(
                new Vector3(0f, 0.05f * scale, 0.06f * scale),
                new Vector3(0f, 0.13f * scale, -0.06f * scale),
                new Vector3(0f, 0.045f * scale, -0.14f * scale), coat.Accent);
            // Angled pectoral fins.
            for (int side = -1; side <= 1; side += 2)
                b.AddTriangle(
                    new Vector3(side * 0.04f * scale, -0.01f * scale, 0.10f * scale),
                    new Vector3(side * 0.12f * scale, -0.04f * scale, 0.02f * scale),
                    new Vector3(side * 0.04f * scale, -0.02f * scale, 0.02f * scale), coat.Accent);
            // Forked caudal fin: two lobes with a notch between them.
            b.AddTriangle(
                new Vector3(0f, 0.015f * scale, -0.28f * scale),
                new Vector3(0f, 0.12f * scale, -0.44f * scale),
                new Vector3(0f, 0f, -0.38f * scale), coat.Accent);
            b.AddTriangle(
                new Vector3(0f, -0.015f * scale, -0.28f * scale),
                new Vector3(0f, 0f, -0.38f * scale),
                new Vector3(0f, -0.12f * scale, -0.44f * scale), coat.Accent);
            return b.Build(name);
        }

        void BuildLandMeshes()
        {
            _landMeshes[(int)LandAnimalKind.Deer] = BuildDeerMesh("WayfinderDeer", DeerCoat, 1f, antlers: true);
            _landMeshes[(int)LandAnimalKind.AlpineIbex] = BuildDeerMesh("WayfinderIbex", IbexCoat, 0.82f, antlers: false);
            _landMeshes[(int)LandAnimalKind.RedFox] = BuildFoxMesh("WayfinderFox", FoxCoat, 1f);
            _landMeshes[(int)LandAnimalKind.Coyote] = BuildFoxMesh("WayfinderCoyote", CoyoteCoat, 1.18f);
            _landMeshes[(int)LandAnimalKind.WadingHeron] = BuildHeronMesh("WayfinderHeron", HeronCoat, 1f);
            _landMeshes[(int)LandAnimalKind.StrayDog] = BuildFoxMesh("WayfinderStrayDog", DogCoat, 1.05f);

            // The material colour is white: every coat is in the mesh's vertex colours, which the pinned
            // Wayfinder/InstancedLit multiplies in, so one material serves all six species with no extra cost.
            var white = new Color(1f, 1f, 1f);
            for (int i = 1; i <= (int)LandAnimalKind.StrayDog; i++)
                _landMaterials[i] = BuildMaterial("WayfinderLandAnimal" + i, white, smoothness: 0.12f);
        }

        void BuildFishMeshes()
        {
            _fishMeshes[(int)FishKind.RiverTrout] = BuildFishMesh("WayfinderTrout", TroutCoat, 1f);
            _fishMeshes[(int)FishKind.WetlandCarp] = BuildFishMesh("WayfinderCarp", CarpCoat, 1.25f);
            var white = new Color(1f, 1f, 1f);
            _fishMaterials[(int)FishKind.RiverTrout] = BuildMaterial("WayfinderTroutMat", white, smoothness: 0.6f);
            _fishMaterials[(int)FishKind.WetlandCarp] = BuildMaterial("WayfinderCarpMat", white, smoothness: 0.5f);
        }

        /// <summary>Contact discs and splash rings: two cheap overlay meshes, allocated once.</summary>
        void BuildOverlays()
        {
            var shadow = new MeshBuilder();
            const int arms = 12;
            for (int i = 0; i < arms; i++)
            {
                float a0 = (float)(i / (double)arms * System.Math.PI * 2.0);
                float a1 = (float)((i + 1) / (double)arms * System.Math.PI * 2.0);
                shadow.AddTriangle(Vector3.zero,
                    new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0)),
                    new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1)), new Color(1f, 1f, 1f, 1f));
            }
            _contactShadowMesh = shadow.Build("WayfinderEcosystemContactShadow");
            _contactShadowMaterial = BuildTransparentMaterial("WayfinderEcosystemShadow", new Color(0.04f, 0.04f, 0.03f, 0.34f));

            var ring = new MeshBuilder();
            const int segments = 20;
            for (int i = 0; i < segments; i++)
            {
                float a0 = (float)(i / (double)segments * System.Math.PI * 2.0);
                float a1 = (float)((i + 1) / (double)segments * System.Math.PI * 2.0);
                var inner0 = new Vector3(Mathf.Cos(a0) * 0.78f, 0f, Mathf.Sin(a0) * 0.78f);
                var inner1 = new Vector3(Mathf.Cos(a1) * 0.78f, 0f, Mathf.Sin(a1) * 0.78f);
                var outer0 = new Vector3(Mathf.Cos(a0), 0f, Mathf.Sin(a0));
                var outer1 = new Vector3(Mathf.Cos(a1), 0f, Mathf.Sin(a1));
                ring.AddQuad(inner0, outer0, outer1, inner1, new Color(1f, 1f, 1f, 1f));
            }
            _rippleRingMesh = ring.Build("WayfinderEcosystemRippleRing");
            _rippleMaterial = BuildTransparentMaterial("WayfinderEcosystemRipple",
                new Color(0.78f, 0.86f, 0.9f, 0.3f));
        }

        static Material BuildMaterial(string name, Color colour, float smoothness) =>
            // ShaderGuard refuses a shader the device cannot run (a stripped or failing Wayfinder shader is
            // magenta on a phone) and hands back URP Lit with instancing on. DrawMeshInstanced silently draws
            // nothing on a material without instancing, so that flag is never left to the caller.
            ShaderGuard.CreateInstanced(name, colour, smoothness);

        /// <summary>Transparent instanced material for the contact discs and the splash rings.</summary>
        static Material BuildTransparentMaterial(string name, Color colour)
        {
            // Stock URP Unlit first; URP Lit if the unlit variant is not in this build. Never an unsupported
            // shader: on Android that is the magenta screen, and on a transparent overlay it is unmistakable.
            var shader = ShaderGuard.Resolve(RuntimeShaderCatalog.UrpUnlit, RuntimeShaderCatalog.UrpLit);
            if (shader == null) return null;
            var material = new Material(shader) { name = name };
            material.enableInstancing = true;
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Cull", 0f);
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)RenderQueue.Transparent;
            return material;
        }

        /// <summary>
        /// The visible ground height under an animal, in metres. Cached per slot and re-probed when the animal has
        /// moved <see cref="GroundSnapRules.ReprobeDistanceMeters"/>, so the herd is planted on the terrain the
        /// player sees (chunk meshes, graded relief, roads) instead of on the analytic noise field that produced
        /// BUG 1: animals a few metres inside the hill, invisible on the phone.
        /// </summary>
        float GroundYAt(int slot, float x, float z)
        {
            float analytic = _noise.BaseHeight(x, z);
            if (slot < 0 || slot >= _groundY.Length) return analytic;
            if (!GroundSnapRules.NeedsReprobe(_groundProbed[slot], _groundProbe[slot].x, _groundProbe[slot].y, x, z))
                return _groundY[slot];

            var origin = new Vector3(x, GroundSnapRules.ProbeHeightMeters, z);
            bool hit = Physics.Raycast(origin, Vector3.down, out var hitInfo,
                GroundSnapRules.ProbeLengthMeters, ~0, QueryTriggerInteraction.Ignore);
            float ground = GroundSnapRules.Resolve(hit, hit ? hitInfo.point.y : 0f, analytic);
            _groundY[slot] = ground;
            _groundProbe[slot] = new Vector2(x, z);
            _groundProbed[slot] = true;

            // A large divergence means the two height sources have drifted apart; say so once, because a device log
            // is the only place this failure is ever visible (the animals still draw, they are just misplaced).
            if (!_groundDivergenceLogged && hit && !GroundSnapRules.IsPlausible(hitInfo.point.y, analytic))
            {
                _groundDivergenceLogged = true;
                LastNote = "ground probe " + hitInfo.point.y.ToString("0.00") + " m vs analytic " +
                           analytic.ToString("0.00") + " m at " + x.ToString("0") + "," + z.ToString("0");
            }
            return ground;
        }

        /// <summary>Forgets every cached probe (a reseed moves the whole herd).</summary>
        void ClearGroundCache()
        {
            for (int i = 0; i < _groundProbed.Length; i++)
            {
                _groundProbed[i] = false;
                _groundY[i] = 0f;
                _groundProbe[i] = Vector2.zero;
            }
        }

        // --------------------------------------------------------------------------------------------- lifecycle

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            int level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            bool wanted = level >= WildlifeEcosystemRules.MinimumLevel && activeTier != VisualFidelityTier.BatteryLow;
            if (!wanted)
            {
                Active = false;
                LiveCount = 0;
                _land.CapacityLimit = 0;
                _fish.CapacityLimit = 0;
                _land.Reset(0UL, WorldBiome.Forest, WetlandWaterState.LowWater, 0f, 0f);
                _fish.Reset(0UL, WorldBiome.Forest, WetlandWaterState.LowWater, 0f, 0f);
                _seededBiome = (WorldBiome)(-1);
                LastNote = "ecosystem off @ LEVEL " + level;
                return;
            }
            Active = true;
            _land.CapacityLimit = PlatformRealismProfile.LandAnimalCap(level);
            _fish.CapacityLimit = PlatformRealismProfile.FishSchoolCap(level);
            _reseedIn = 0f;
            LastNote = "ecosystem LEVEL " + level + " (" + activeTier + ", land " + _land.CapacityLimit +
                       ", fish " + _fish.CapacityLimit + ")";
        }

        /// <summary>The horn startles the herd as well as the birds.</summary>
        public void StartleByHorn() => _hornRequested = true;

        Vector3 Centre()
        {
            if (controller != null) return controller.transform.position;
            var camera = cameraOverride != null ? cameraOverride : Camera.main;
            return camera != null ? camera.transform.position : transform.position;
        }

        float RigSpeedKph() => controller != null ? Mathf.Abs(controller.SpeedKph) : 0f;

        /// <summary>
        /// Phase J: whether the vehicle's headlights are on. The rig is found once and then read each frame; the
        /// search is retried on a slow timer so a missing rig never costs a scene search per frame.
        /// </summary>
        bool HeadlightsLit()
        {
            if (_lightRig == null)
            {
                _lightSearchIn -= Time.deltaTime;
                if (_lightSearchIn > 0f) return false;
                _lightSearchIn = 1f;
                _lightRig = FindFirstObjectByType<VehicleLightRig>();
                if (_lightRig == null) return false;
            }
            return _lightRig.lightsActive;
        }

        /// <summary>
        /// The rig's heading in radians (0 = +Z), or 0 when there is no rig. The opening herd is placed relative to
        /// this: three to four deer 18–42 m ahead-left and ahead-right of the lane (BUG 1's "the forest is empty").
        /// </summary>
        float HeadingRad()
        {
            if (controller == null) return 0f;
            float yaw = controller.transform.eulerAngles.y;
            return (90f - yaw) * Mathf.Deg2Rad;
        }

        void Update()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!freezeForCapture) _time += dt;
            var centre = Centre();

            _reseedIn -= dt;
            if (_reseedIn <= 0f)
            {
                _reseedIn = ReseedIntervalSeconds;
                var biome = WorldHydrology.NearestBiome(centre.x, centre.z);
                var waterState = WorldHydrology.StateAtTime(_time);
                if (biome != _seededBiome || waterState != _seededWater ||
                    Vector3.Distance(centre, _seedCentre) > ReseedDistanceMeters)
                {
                    _seededBiome = biome;
                    _seededWater = waterState;
                    _seedCentre = centre;
                    ulong seed = (ulong)VisualFidelity.CanonicalVisualSeed ^ (ulong)(biome + 1) * 104729UL;
                    ClearGroundCache();
                    // The rig's heading, so the opening herd is placed ahead of the truck rather than around it.
                    float heading = HeadingRad();
                    _land.Reset(seed, biome, waterState, centre.x, centre.z, heading);
                    _fish.Reset(seed, biome, waterState, centre.x, centre.z);
                    LastNote = _land + " | " + _fish +
                               (_land.RoadClearanceHonoured ? string.Empty : " | no road query");
                }
            }

            if (freezeForCapture) return;
            // The herd's own climate response is Phase I4's (it slows and keeps to cover in a storm); the sky is
            // WildlifeView's to empty, because that is where the birds and fireflies live.
            float wake = driver != null && driver.Water != null ? driver.Water.Wake.Strength : 0f;
            // Phase J: time of day, weather and the headlights steer the herd before it steps.
            if (driver != null)
            {
                _land.Activity01 = WildlifeLifelikeRules.ActivityFor(driver.SkyTimeOfDay01);
                var climate = driver.ClimateNow;
                _land.Shelter01 = climate.HasValue
                    ? WildlifeLifelikeRules.ShelterFor(climate.Value.PrecipitationIntensity01, climate.Value.WindSpeedMps)
                    : 0f;
            }
            _land.HeadlightsOn = HeadlightsLit();
            _land.Step(dt, centre.x, centre.z, RigSpeedKph(), _hornRequested);
            _fish.Step(dt, centre.x, centre.z, wake, _time);
            _hornRequested = false;
        }

        // ------------------------------------------------------------------------------------------------ drawing

        static float YawFor(float headingRad) => 90f - headingRad * Mathf.Rad2Deg;

        /// <summary>Draws the herd, the shoal, their contact shadows and the splash rings. One call per species.</summary>
        public void Draw(Camera camera)
        {
            if (!Active) return;
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            int drawn = 0;
            int shadows = 0;

            for (int k = 1; k <= (int)LandAnimalKind.StrayDog; k++)
            {
                var mesh = _landMeshes[k];
                var material = _landMaterials[k];
                if (mesh == null || material == null || !material.enableInstancing) continue;
                int count = 0;
                for (int i = 0; i < WildlifeEcosystemRules.MaxLandAnimals; i++)
                {
                    if (!_land.TryGet(i, out var animal) || (int)animal.Kind != k) continue;
                    if (count >= _chunk.Length) break;
                    float groundY = GroundYAt(i, animal.X, animal.Z);
                    // Phase J: the body moves on the gait, not on hops. The bob and the nose-dip follow the stride
                    // phase, the head's nibble and look-around lean the body, and resting lowers it into the grass.
                    var posture = WildlifeLifelikeRules.PostureFor(animal, _time, _land.Activity01);
                    float rest = Mathf.Clamp01(animal.Rest01);
                    float hop = posture.BodyBobMeters - 0.07f * rest;
                    float pitch = posture.BodyPitchDeg + posture.HeadPitchDeg * 0.25f;
                    float yaw = YawFor(animal.HeadingRad) + posture.HeadYawDeg * 0.3f;
                    var position = new Vector3(animal.X, groundY + hop, animal.Z);
                    var rotation = Quaternion.Euler(pitch, yaw, 0f);
                    // The chest rises and falls with the breath; on the gait batch it is a scale on the body.
                    _chunk[count++] = Matrix4x4.TRS(position, rotation, new Vector3(1f, posture.BreathScale, 1f));
                    if (shadows < _shadowChunk.Length)
                        _shadowChunk[shadows++] = Matrix4x4.TRS(
                            new Vector3(animal.X, groundY + ContactShadowLiftMeters, animal.Z),
                            Quaternion.identity, Vector3.one * ContactShadowScale);
                }
                if (count <= 0) continue;
                Graphics.DrawMeshInstanced(mesh, 0, material, _chunk, count, null, ShadowCastingMode.Off, false,
                    gameObject.layer, cam);
                drawn += count;
            }

            for (int k = 1; k <= (int)FishKind.WetlandCarp; k++)
            {
                var mesh = _fishMeshes[k];
                var material = _fishMaterials[k];
                if (mesh == null || material == null || !material.enableInstancing) continue;
                int count = 0;
                for (int i = 0; i < WildlifeEcosystemRules.MaxFish; i++)
                {
                    if (!_fish.TryGet(i, out var fish) || (int)fish.Kind != k) continue;
                    if (count >= _chunk.Length) break;
                    float roll = Mathf.Sin(fish.SwimPhase * Mathf.PI * 2f) * (6f + 10f * fish.Dart01);
                    var position = new Vector3(fish.X, fish.Y, fish.Z);
                    var rotation = Quaternion.Euler(0f, YawFor(fish.HeadingRad), roll);
                    float stretch = 1f + fish.Dart01 * 0.12f;
                    _chunk[count++] = Matrix4x4.TRS(position, rotation, new Vector3(1f, 1f, stretch));
                }
                if (count <= 0) continue;
                Graphics.DrawMeshInstanced(mesh, 0, material, _chunk, count, null, ShadowCastingMode.Off, false,
                    gameObject.layer, cam);
                drawn += count;
            }

            DrawContactShadows(cam, shadows);
            drawn += DrawRipples(cam);
            LiveCount = drawn;
        }

        readonly Matrix4x4[] _shadowChunk = new Matrix4x4[WildlifeEcosystemRules.MaxLandAnimals];

        void DrawContactShadows(Camera cam, int count)
        {
            if (count <= 0 || _contactShadowMesh == null || _contactShadowMaterial == null ||
                !_contactShadowMaterial.enableInstancing) return;
            Graphics.DrawMeshInstanced(_contactShadowMesh, 0, _contactShadowMaterial, _shadowChunk, count, null,
                ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        /// <summary>An expanding, fading ring where a fish spooked or breached: the quiet hint in calm water.</summary>
        int DrawRipples(Camera cam)
        {
            if (_rippleRingMesh == null || _rippleMaterial == null || !_rippleMaterial.enableInstancing) return 0;
            int live = _fish.RippleCount;
            int count = 0;
            for (int i = 0; i < live; i++)
            {
                if (!_fish.TryGetRipple(i, out var ripple)) continue;
                if (count >= _ripples.Length) break;
                float t = Mathf.Clamp01(ripple.AgeSeconds / WildlifeEcosystemRules.RippleLifetimeSeconds);
                float radius = Mathf.Lerp(0.25f, 1.5f, t) * (0.6f + 0.4f * ripple.Strength);
                float surface = GroundSnapRules.SurfaceY(
                    GroundYAt(WildlifeEcosystemRules.MaxLandAnimals + i, ripple.X, ripple.Z),
                    WorldHydrology.WaterDepthAt(ripple.X, ripple.Z, _seededWater));
                _ripples[count] = ripple;
                _chunk[count] = Matrix4x4.TRS(new Vector3(ripple.X, surface, ripple.Z), Quaternion.identity,
                    new Vector3(radius, 1f, radius));
                count++;
            }
            if (count <= 0) return 0;
            Graphics.DrawMeshInstanced(_rippleRingMesh, 0, _rippleMaterial, _chunk, count, null,
                ShadowCastingMode.Off, false, gameObject.layer, cam);
            return count;
        }

        void OnDestroy()
        {
            DestroyAll(_landMaterials);
            DestroyAll(_fishMaterials);
            DestroyAll(_landMeshes);
            DestroyAll(_fishMeshes);
            if (_contactShadowMaterial != null) Destroy(_contactShadowMaterial);
            if (_rippleMaterial != null) Destroy(_rippleMaterial);
            if (_contactShadowMesh != null) Destroy(_contactShadowMesh);
            if (_rippleRingMesh != null) Destroy(_rippleRingMesh);
            _landMaterials = null;
            _fishMaterials = null;
            _landMeshes = null;
            _fishMeshes = null;
            _contactShadowMaterial = null;
            _rippleMaterial = null;
            _contactShadowMesh = null;
            _rippleRingMesh = null;
        }

        static void DestroyAll(Material[] materials)
        {
            if (materials == null) return;
            for (int i = 0; i < materials.Length; i++)
            {
                if (materials[i] != null) Destroy(materials[i]);
                materials[i] = null;
            }
        }

        static void DestroyAll(Mesh[] meshes)
        {
            if (meshes == null) return;
            for (int i = 0; i < meshes.Length; i++)
            {
                if (meshes[i] != null) Destroy(meshes[i]);
                meshes[i] = null;
            }
        }
    }
}

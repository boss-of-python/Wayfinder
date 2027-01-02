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
    /// Phase I3: the renderer for <see cref="LandAnimalPool"/> and <see cref="FishSchoolPool"/> (LEVEL 5+).
    ///
    /// Every body is a hand-sculpted low-poly mesh built once in <see cref="Awake"/> — a torso with four legs, a
    /// neck and a head, antlers or ears or a brush tail depending on the species, and for fish a fusiform body with a
    /// forked tail and a dorsal fin. They are drawn with one <c>Graphics.DrawMeshInstanced</c> call per species, so
    /// eight deer cost eight matrices, not eight GameObjects: no colliders, no NavMesh, no skinned meshes, no
    /// per-frame allocation.
    ///
    /// The simulation itself lives in <see cref="WildlifeEcosystemRules"/> and knows nothing about Unity, which is
    /// what lets the headless suite test the animals' behaviour without an engine. This class only turns their state
    /// into matrices: terrain height for the feet, the heading for the yaw, the hop arc for a running animal, and the
    /// swim phase for the tail sway.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(226)]
    public sealed class WildlifeEcosystemView : MonoBehaviour
    {
        /// <summary>Lowest LEVEL that draws the ecosystem.</summary>
        public static int MinimumLevel => WildlifeEcosystemRules.MinimumLevel;
        /// <summary>Seconds between biome / water-state / centre re-checks.</summary>
        public const float ReseedIntervalSeconds = 1f;
        /// <summary>How far the rig may travel before the shoal and the herd are re-laid out (metres).</summary>
        public const float ReseedDistanceMeters = 120f;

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
        public string LastNote { get; private set; } = "ecosystem idle";
        public LandAnimalPool Land => _land;
        public FishSchoolPool FishShoal => _fish;

        readonly LandAnimalPool _land = new LandAnimalPool();
        readonly FishSchoolPool _fish = new FishSchoolPool();
        readonly NoiseField _noise = new NoiseField();
        readonly Matrix4x4[] _chunk = new Matrix4x4[WildlifeEcosystemRules.MaxFish];
        // Allocated in Awake, not here: a MonoBehaviour field initializer runs in the constructor, where Unity
        // refuses to create native objects (KI-056). The gate that caught that bug reads these lines literally.
        Mesh[] _landMeshes;
        Mesh[] _fishMeshes;
        Material[] _landMaterials;
        Material[] _fishMaterials;
        float _time;
        float _reseedIn = ReseedIntervalSeconds;
        bool _hornRequested;
        WorldBiome _seededBiome = (WorldBiome)(-1);
        WetlandWaterState _seededWater;
        Vector3 _seedCentre;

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
        }

        // ------------------------------------------------------------------------------------------------ meshes

        /// <summary>A tiny vertex/index accumulator. Allocated in <see cref="Awake"/> only.</summary>
        sealed class MeshBuilder
        {
            readonly List<Vector3> _vertices = new List<Vector3>(64);
            readonly List<int> _triangles = new List<int>(96);

            public void AddBox(Vector3 centre, Vector3 size, Quaternion rotation)
            {
                int first = _vertices.Count;
                var half = size * 0.5f;
                for (int corner = 0; corner < 8; corner++)
                {
                    var offset = new Vector3(
                        ((corner & 1) == 0 ? -half.x : half.x),
                        ((corner & 2) == 0 ? -half.y : half.y),
                        ((corner & 4) == 0 ? -half.z : half.z));
                    _vertices.Add(centre + rotation * offset);
                }
                // Six faces, two triangles each, wound outward.
                int[] faces =
                {
                    0, 2, 1, 1, 2, 3, // -Z
                    4, 5, 6, 5, 7, 6, // +Z
                    0, 1, 4, 1, 5, 4, // -Y
                    2, 6, 3, 3, 6, 7, // +Y
                    0, 4, 2, 2, 4, 6, // -X
                    1, 3, 5, 3, 7, 5  // +X
                };
                for (int i = 0; i < faces.Length; i++) _triangles.Add(first + faces[i]);
            }

            /// <summary>Six-vertex octahedron: a fusiform body once scaled, two triangles for a fin.</summary>
            public void AddOctahedron(Vector3 centre, Vector3 size)
            {
                int first = _vertices.Count;
                _vertices.Add(centre + new Vector3(0f, 0f, size.z * 0.5f));    // nose (+Z)
                _vertices.Add(centre + new Vector3(0f, 0f, -size.z * 0.5f));   // tail (-Z)
                _vertices.Add(centre + new Vector3(size.x * 0.5f, 0f, 0f));    // +X
                _vertices.Add(centre + new Vector3(-size.x * 0.5f, 0f, 0f));   // -X
                _vertices.Add(centre + new Vector3(0f, size.y * 0.5f, 0f));    // top
                _vertices.Add(centre + new Vector3(0f, -size.y * 0.5f, 0f));   // bottom
                int[] faces =
                {
                    0, 4, 2, 0, 2, 5, 0, 5, 3, 0, 3, 4,
                    1, 2, 4, 1, 5, 2, 1, 3, 5, 1, 4, 3
                };
                for (int i = 0; i < faces.Length; i++) _triangles.Add(first + faces[i]);
            }

            public void AddTriangle(Vector3 a, Vector3 b, Vector3 c)
            {
                int first = _vertices.Count;
                _vertices.Add(a);
                _vertices.Add(b);
                _vertices.Add(c);
                _triangles.Add(first);
                _triangles.Add(first + 1);
                _triangles.Add(first + 2);
            }

            public Mesh Build(string name)
            {
                var mesh = new Mesh { name = name };
                mesh.vertices = _vertices.ToArray();
                mesh.triangles = _triangles.ToArray();
                mesh.RecalculateNormals();
                mesh.RecalculateBounds();
                return mesh;
            }
        }

        /// <summary>
        /// A quadruped (or a heron) in one mesh: torso, neck, head, four legs, plus the species' own furniture —
        /// antlers for a stag, pointed ears for a fox or coyote, a brush tail, or a long neck and still legs.
        /// </summary>
        static Mesh BuildQuadruped(string name, float bodyLength, float bodyHeight, float bodyWidth, float legLength,
            bool antlers, bool ears, bool brushTail, bool longNeck)
        {
            var builder = new MeshBuilder();
            var bodyCentre = new Vector3(0f, legLength + bodyHeight * 0.5f, 0f);
            builder.AddBox(bodyCentre, new Vector3(bodyWidth, bodyHeight, bodyLength), Quaternion.identity);

            // Legs: four thin posts, slightly splayed so the silhouette is not a table.
            float legTop = legLength * 0.5f;
            for (int i = 0; i < 4; i++)
            {
                float sx = (i & 1) == 0 ? -bodyWidth * 0.38f : bodyWidth * 0.38f;
                float sz = (i & 2) == 0 ? bodyLength * 0.32f : -bodyLength * 0.32f;
                builder.AddBox(new Vector3(sx, legTop, sz), new Vector3(bodyWidth * 0.16f, legLength, bodyWidth * 0.16f),
                    Quaternion.identity);
            }

            float shoulder = legLength + bodyHeight * 0.85f;
            float headZ = bodyLength * 0.52f;
            if (longNeck)
            {
                // Heron: an S-bend neck and a long dagger bill.
                builder.AddBox(new Vector3(0f, shoulder + 0.22f, headZ * 0.5f), new Vector3(0.09f, 0.5f, 0.09f),
                    Quaternion.Euler(-16f, 0f, 0f));
                builder.AddBox(new Vector3(0f, shoulder + 0.5f, headZ * 0.85f), new Vector3(0.16f, 0.14f, 0.24f),
                    Quaternion.identity);
                builder.AddBox(new Vector3(0f, shoulder + 0.48f, headZ * 1.15f), new Vector3(0.05f, 0.05f, 0.32f),
                    Quaternion.identity);
            }
            else
            {
                builder.AddBox(new Vector3(0f, shoulder, headZ * 0.72f), new Vector3(bodyWidth * 0.62f, bodyHeight * 0.5f, 0.3f),
                    Quaternion.Euler(-10f, 0f, 0f));
                builder.AddBox(new Vector3(0f, shoulder + 0.06f, headZ), new Vector3(bodyWidth * 0.5f, bodyHeight * 0.45f, 0.34f),
                    Quaternion.identity);
                builder.AddBox(new Vector3(0f, shoulder, headZ * 1.16f), new Vector3(bodyWidth * 0.28f, 0.12f, 0.16f),
                    Quaternion.identity);
            }

            if (ears)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    builder.AddTriangle(
                        new Vector3(side * bodyWidth * 0.2f, shoulder + 0.22f, headZ - 0.02f),
                        new Vector3(side * bodyWidth * 0.04f, shoulder + 0.22f, headZ - 0.02f),
                        new Vector3(side * bodyWidth * 0.16f, shoulder + 0.42f, headZ - 0.08f));
                }
            }

            if (antlers)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    var root = new Vector3(side * bodyWidth * 0.18f, shoulder + 0.24f, headZ);
                    builder.AddBox(root + new Vector3(side * 0.04f, 0.16f, 0f), new Vector3(0.035f, 0.34f, 0.035f),
                        Quaternion.Euler(0f, 0f, side * 12f));
                    builder.AddBox(root + new Vector3(side * 0.13f, 0.3f, 0.05f), new Vector3(0.03f, 0.26f, 0.03f),
                        Quaternion.Euler(18f, 0f, side * 42f));
                    builder.AddBox(root + new Vector3(side * 0.09f, 0.34f, -0.09f), new Vector3(0.03f, 0.2f, 0.03f),
                        Quaternion.Euler(-26f, 0f, side * 26f));
                }
            }

            if (brushTail)
            {
                builder.AddBox(new Vector3(0f, legLength + bodyHeight * 0.55f, -bodyLength * 0.62f),
                    new Vector3(bodyWidth * 0.22f, bodyWidth * 0.22f, bodyLength * 0.55f),
                    Quaternion.Euler(-22f, 0f, 0f));
            }
            else
            {
                builder.AddBox(new Vector3(0f, legLength + bodyHeight * 0.7f, -bodyLength * 0.55f),
                    new Vector3(bodyWidth * 0.14f, bodyWidth * 0.14f, bodyLength * 0.2f),
                    Quaternion.Euler(-30f, 0f, 0f));
            }

            return builder.Build(name);
        }

        /// <summary>A fusiform fish: octahedron body, dorsal fin, forked tail.</summary>
        static Mesh BuildFish(string name)
        {
            var builder = new MeshBuilder();
            builder.AddOctahedron(Vector3.zero, new Vector3(0.16f, 0.14f, 0.46f));
            // Tail fin: two triangles making a fork behind the body.
            builder.AddTriangle(new Vector3(0f, 0f, -0.22f), new Vector3(0f, 0.11f, -0.42f), new Vector3(0f, 0f, -0.34f));
            builder.AddTriangle(new Vector3(0f, 0f, -0.22f), new Vector3(0f, 0f, -0.34f), new Vector3(0f, -0.11f, -0.42f));
            // Dorsal fin.
            builder.AddTriangle(new Vector3(0f, 0.07f, 0.06f), new Vector3(0f, 0.16f, -0.06f), new Vector3(0f, 0.07f, -0.12f));
            return builder.Build(name);
        }

        static Material BuildMaterial(string name, Color colour)
        {
            var shader = Shader.Find(RuntimeShaderCatalog.InstancedLit);
            if (shader == null) shader = Shader.Find(RuntimeShaderCatalog.UrpLit);
            if (shader == null) return null;
            var material = new Material(shader) { name = name };
            // DrawMeshInstanced silently draws nothing (and logs) on a material without instancing.
            material.enableInstancing = true;
            material.SetColor("_BaseColor", colour);
            material.SetFloat("_Smoothness", 0.18f);
            material.SetFloat("_Metallic", 0f);
            return material;
        }

        void BuildLandMeshes()
        {
            _landMeshes[(int)LandAnimalKind.Deer] = BuildQuadruped("WayfinderDeer",
                1.35f, 0.5f, 0.42f, 0.78f, antlers: true, ears: true, brushTail: false, longNeck: false);
            _landMeshes[(int)LandAnimalKind.AlpineIbex] = BuildQuadruped("WayfinderIbex",
                1.12f, 0.46f, 0.4f, 0.62f, antlers: true, ears: true, brushTail: false, longNeck: false);
            _landMeshes[(int)LandAnimalKind.RedFox] = BuildQuadruped("WayfinderFox",
                0.86f, 0.3f, 0.26f, 0.36f, antlers: false, ears: true, brushTail: true, longNeck: false);
            _landMeshes[(int)LandAnimalKind.Coyote] = BuildQuadruped("WayfinderCoyote",
                0.96f, 0.32f, 0.28f, 0.42f, antlers: false, ears: true, brushTail: true, longNeck: false);
            _landMeshes[(int)LandAnimalKind.WadingHeron] = BuildQuadruped("WayfinderHeron",
                0.42f, 0.3f, 0.24f, 0.58f, antlers: false, ears: false, brushTail: false, longNeck: true);
            _landMeshes[(int)LandAnimalKind.StrayDog] = BuildQuadruped("WayfinderStrayDog",
                0.8f, 0.34f, 0.3f, 0.4f, antlers: false, ears: true, brushTail: false, longNeck: false);

            _landMaterials[(int)LandAnimalKind.Deer] = BuildMaterial("WayfinderDeerMat", new Color(0.42f, 0.31f, 0.19f));
            _landMaterials[(int)LandAnimalKind.AlpineIbex] = BuildMaterial("WayfinderIbexMat", new Color(0.36f, 0.33f, 0.28f));
            _landMaterials[(int)LandAnimalKind.RedFox] = BuildMaterial("WayfinderFoxMat", new Color(0.55f, 0.24f, 0.09f));
            _landMaterials[(int)LandAnimalKind.Coyote] = BuildMaterial("WayfinderCoyoteMat", new Color(0.48f, 0.39f, 0.26f));
            _landMaterials[(int)LandAnimalKind.WadingHeron] = BuildMaterial("WayfinderHeronMat", new Color(0.62f, 0.64f, 0.66f));
            _landMaterials[(int)LandAnimalKind.StrayDog] = BuildMaterial("WayfinderDogMat", new Color(0.3f, 0.25f, 0.2f));
        }

        void BuildFishMeshes()
        {
            _fishMeshes[(int)FishKind.RiverTrout] = BuildFish("WayfinderTrout");
            _fishMeshes[(int)FishKind.WetlandCarp] = BuildFish("WayfinderCarp");
            _fishMaterials[(int)FishKind.RiverTrout] = BuildMaterial("WayfinderTroutMat", new Color(0.34f, 0.4f, 0.36f));
            _fishMaterials[(int)FishKind.WetlandCarp] = BuildMaterial("WayfinderCarpMat", new Color(0.53f, 0.4f, 0.16f));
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
                    _land.Reset(seed, biome, waterState, centre.x, centre.z);
                    _fish.Reset(seed, biome, waterState, centre.x, centre.z);
                    LastNote = _land + " | " + _fish +
                               (_land.RoadClearanceHonoured ? string.Empty : " | no road query");
                }
            }

            if (freezeForCapture) return;
            float wake = driver != null && driver.Water != null ? driver.Water.Wake.Strength : 0f;
            _land.Step(dt, centre.x, centre.z, RigSpeedKph(), _hornRequested);
            _fish.Step(dt, centre.x, centre.z, wake, _time);
            _hornRequested = false;
        }

        // ------------------------------------------------------------------------------------------------ drawing

        static float YawFor(float headingRad) => 90f - headingRad * Mathf.Rad2Deg;

        /// <summary>Draws the herd and the shoal (called by the driver next to the birds).</summary>
        public void Draw(Camera camera)
        {
            if (!Active) return;
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            int drawn = 0;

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
                    float groundY = _noise.BaseHeight(animal.X, animal.Z);
                    // A running animal leaves the ground: the hop arc peaks mid-stride.
                    float hop = animal.Behaviour == LandAnimalBehaviour.Fleeing
                        ? Mathf.Abs(Mathf.Sin(animal.StridePhase * Mathf.PI)) * 0.34f * animal.Flee01
                        : 0f;
                    float pitch = Mathf.Sin(animal.StridePhase * Mathf.PI * 2f) * 4.5f * animal.Flee01;
                    var position = new Vector3(animal.X, groundY + hop, animal.Z);
                    var rotation = Quaternion.Euler(pitch, YawFor(animal.HeadingRad), 0f);
                    _chunk[count++] = Matrix4x4.TRS(position, rotation, Vector3.one);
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

            LiveCount = drawn;
        }

        void OnDestroy()
        {
            if (_landMaterials == null) return;
            for (int i = 0; i < _landMaterials.Length; i++)
            {
                if (_landMaterials[i] != null) Destroy(_landMaterials[i]);
                _landMaterials[i] = null;
            }
            for (int i = 0; i < _fishMaterials.Length; i++)
            {
                if (_fishMaterials[i] != null) Destroy(_fishMaterials[i]);
                _fishMaterials[i] = null;
            }
            for (int i = 0; i < _landMeshes.Length; i++)
            {
                if (_landMeshes[i] != null) Destroy(_landMeshes[i]);
                _landMeshes[i] = null;
            }
            for (int i = 0; i < _fishMeshes.Length; i++)
            {
                if (_fishMeshes[i] != null) Destroy(_fishMeshes[i]);
                _fishMeshes[i] = null;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Platform;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Draws seeded forest dressing in a few instanced batches, without colliders.
    /// Prompt 2 layers: near ground detail (fallen logs/stumps/small rocks),
    /// mid pines and granite outcrops, and far treeline silhouettes. Every
    /// instance asks the scene for its ground height first, so nothing floats
    /// above or sinks into the terrain on a slope (ISS-014).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ForestSceneryView : MonoBehaviour
    {
        public VisualFidelityDriver driver;
        public Material pineMaterial;
        public Material boulderMaterial;
        /// <summary>Near-layer logs/stumps/stones (falls back to <see cref="boulderMaterial"/>).</summary>
        public Material groundDetailMaterial;
        /// <summary>Far treeline silhouettes; kept dark so they read as distance haze.</summary>
        public Material treelineMaterial;
        public Vector2 areaMin;
        public Vector2 areaMax;
        public Vector3[] routePoints = System.Array.Empty<Vector3>();
        public Vector3[] keepoutPoints = System.Array.Empty<Vector3>();
        public int pineCount = 420;
        public int boulderCount = 160;
        public int groundDetailCount = 240;
        public int treelineCount = 96;
        public ulong seed = VisualFidelity.CanonicalVisualSeed;

        [Header("Phase I2: clustered groves (LEVEL 3+)")]
        /// <summary>Material for the grove layers; falls back to the pine material when empty.</summary>
        public Material groveMaterial;
        /// <summary>Grove centres inside the area. Each one plants its own canopy, edge, undergrowth and logs.</summary>
        public int groveCount = 14;
        public bool drawGroves = true;
        /// <summary>Probe the scene for ground height under every instance instead
        /// of assuming y = 0. Turn off only for flat analytic tests.</summary>
        public bool sampleGroundHeight = true;

        Mesh _pineMesh;
        Mesh _boulderMesh;
        Mesh _logMesh;
        Matrix4x4[][] _pines;
        Matrix4x4[][] _boulders;
        Matrix4x4[][] _groundDetail;
        Matrix4x4[][] _treeline;
        Matrix4x4[][] _groveCanopy;
        Matrix4x4[][] _groveMid;
        Matrix4x4[][] _groveGround;
        Vector4[][] _groveCanopyTint;
        Vector4[][] _groveMidTint;
        Vector4[][] _groveGroundTint;
        int _groveInstances;
        Matrix4x4[][] _roadsidePosts;
        Matrix4x4[][] _roadsideCairns;
        Matrix4x4[][] _roadsideDeadwood;
        Vector4[][] _roadsidePostTint;
        Vector4[][] _roadsideCairnTint;
        Vector4[][] _roadsideDeadwoodTint;
        int _roadsideInstances;
        /// <summary>Phase I5: shoulder detail (marker posts, cairns, deadwood) is drawn only at LEVEL 3+.</summary>
        public bool drawRoadsideProps = true;

        /// <summary>
        /// BUG 6: the trees that frame the spawn. The slice's spawn keep-out used to be a 42 m no-planting disc, so
        /// the first thing the player saw on the phone was an empty clearing. When this is on, a deterministic ring
        /// of pines (see <see cref="SpawnForestRules"/>) is planted 12–90 m out, 8 m clear of the road, on top of the
        /// ordinary plan.
        /// </summary>
        public bool spawnGrove = true;
        /// <summary>Centre of the spawn grove: the garage spawn, set by the scene builder.</summary>
        public Vector3 spawnGroveCentre;
        /// <summary>Trees in the spawn grove; 0 means "ask <see cref="SpawnForestRules.TreeCountFor"/>".</summary>
        public int spawnGroveTrees;
        /// <summary>Trees the spawn grove actually contributed (0 when disabled or below LEVEL 1).</summary>
        public int SpawnGroveTrees { get; private set; }
        /// <summary>Instances the roadside dressing contributed (0 below LEVEL 3).</summary>
        public int RoadsideInstanceCount => _roadsideInstances;
        bool _warnedGroveInstancing;
        /// <summary>True when the captain's platform split actually gave us groves at this LEVEL.</summary>
        public bool GrovesActive => _groveInstances > 0;
        /// <summary>Instances the grove layers contributed (canopy + mid + ground).</summary>
        public int GroveInstanceCount => _groveInstances;
        bool _warnedPineInstancing;
        bool _warnedBoulderInstancing;
        bool _warnedGroundDetailInstancing;
        bool _warnedTreelineInstancing;

        // ---- contact grounding (photoreal pass) ------------------------------------------------------------
        // A prop with no shadow under it floats, and the phone playtest said exactly that: "the trees look pasted
        // on". One instanced batch of soft, radially faded discs sits under every pine, boulder and ground log, so
        // the forest is planted on the ground instead of hovering over it. Engine-free sizing lives in
        // SurfaceTextureRules.ContactShadowRadiusFor / ContactShadowOpacityFor.
        /// <summary>Draw the contact shadows (one extra instanced batch, one extra texture).</summary>
        public bool drawContactShadows = true;
        /// <summary>Contact discs drawn by the last frame (0 below LEVEL 1 or when disabled).</summary>
        public int ContactShadowCount { get; private set; }
        Material _contactShadowMaterial;
        Matrix4x4[][] _contactShadows;
        bool _warnedContactShadowInstancing;

        /// <summary>Instances the plan accepted (pines + boulders + detail + treeline).</summary>
        public int InstanceCount { get; private set; }
        /// <summary>Instanced draws submitted for the forest dressing.</summary>
        public int DrawCallCount => CountBatches(_pines) + CountBatches(_boulders) +
                                   CountBatches(_groundDetail) + CountBatches(_treeline);

        static int CountBatches(Matrix4x4[][] batches) => batches == null ? 0 : batches.Length;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();

            var routes = new List<ForestSceneryRoute>();
            for (int i = 1; i < routePoints.Length; i++)
            {
                var a = routePoints[i - 1];
                var b = routePoints[i];
                routes.Add(new ForestSceneryRoute(a.x, a.z, b.x, b.z, Mathf.Max(0f, a.y)));
            }

            var keepouts = new List<ForestSceneryKeepout>();
            for (int i = 0; i < keepoutPoints.Length; i++)
            {
                var point = keepoutPoints[i];
                keepouts.Add(new ForestSceneryKeepout(point.x, point.z, Mathf.Max(0f, point.y)));
            }

            var plan = ForestSceneryPlanner.Plan(
                areaMin.x, areaMin.y, areaMax.x, areaMax.y,
                seed, pineCount, boulderCount, routes, keepouts,
                sampleGroundHeight ? (System.Func<float, float, float>)GroundHeightAt : null,
                groundDetailCount, treelineCount);
            InstanceCount = plan.Count;

            var pineMatrices = new List<Matrix4x4>(pineCount);
            var boulderMatrices = new List<Matrix4x4>(boulderCount);
            var detailMatrices = new List<Matrix4x4>(groundDetailCount);
            var treelineMatrices = new List<Matrix4x4>(treelineCount);
            foreach (var placement in plan)
            {
                var position = new Vector3(placement.X, placement.Y, placement.Z);
                switch (placement.Kind)
                {
                    case ForestSceneryKind.Pine:
                        pineMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                    case ForestSceneryKind.Boulder:
                        boulderMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                    case ForestSceneryKind.GroundLog:
                        // Cylinder axis is +Y, so tip it over to lie along the ground.
                        detailMatrices.Add(Matrix4x4.TRS(position + Vector3.up * 0.18f * placement.Scale,
                            Quaternion.Euler(90f, placement.YawDegrees, 0f),
                            new Vector3(0.28f * placement.Scale, 2.6f * placement.Scale, 0.28f * placement.Scale)));
                        break;
                    case ForestSceneryKind.TreelineSilhouette:
                        treelineMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        break;
                }
            }

            // BUG 6: the spawn ring, planted before the batches are frozen.
            if (spawnGrove)
            {
                int level = driver != null ? driver.EffectiveLevel : VisualFidelity.MinLevel;
                int wanted = spawnGroveTrees > 0
                    ? spawnGroveTrees
                    : SpawnForestRules.TreeCountFor(level, PlatformRealismProfile.Current != BuildPlatformProfile.DesktopLaptop);
                var grove = SpawnForestRules.Plan(spawnGroveCentre.x, spawnGroveCentre.z, seed, wanted,
                    DistanceToRoute(routes), sampleGroundHeight ? (System.Func<float, float, float>)GroundHeightAt : null,
                    keepouts);
                for (int i = 0; i < grove.Count; i++)
                {
                    var placement = grove[i];
                    var position = new Vector3(placement.X, placement.Y, placement.Z);
                    if (placement.Kind == ForestSceneryKind.Pine)
                    {
                        pineMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                        SpawnGroveTrees++;
                    }
                    else
                    {
                        boulderMatrices.Add(Matrix4x4.TRS(position,
                            Quaternion.Euler(0f, placement.YawDegrees, 0f), Vector3.one * placement.Scale));
                    }
                }
            }

            _pines = Batch(pineMatrices);
            _boulders = Batch(boulderMatrices);
            _groundDetail = Batch(detailMatrices);
            _treeline = Batch(treelineMatrices);
            BuildContactShadows(plan);
            BuildGroves(routes, keepouts);
            BuildRoadsideProps(routes, keepouts);

            var catalog = StreamingMeshRuntime.LoadDefaultCatalog();
            _pineMesh = StreamingMeshRuntime.LoadMeshById("env.tree.forest_pine", catalog);
            _boulderMesh = StreamingMeshRuntime.LoadMeshById("env.rock.granite_outcrop", catalog);
            _logMesh = VisualMeshFactory.UnitCylinder();
        }

        /// <summary>
        /// Phase I2: the clustered, layered forest. <see cref="ForestGrovePlanner"/> decides where every tree,
        /// sapling, shrub, fern, log and boulder goes (8 m road corridor, 0.15–0.30 m sunk bases, ±8 % tints);
        /// this method only turns the plan into three instanced batches — canopy, mid layer and ground cover —
        /// so a 6× forest is still three draw calls.
        /// </summary>
        void BuildGroves(List<ForestSceneryRoute> routes, List<ForestSceneryKeepout> keepouts)
        {
            _groveInstances = 0;
            if (!drawGroves) return;
            int level = driver != null ? driver.EffectiveLevel : VisualFidelity.MinLevel;
            if (level < ForestDensityRules.MinimumLevel) return;

            var clear = new List<GroveClearRoute>(routes.Count);
            for (int i = 0; i < routes.Count; i++)
            {
                var route = routes[i];
                // The route's own clearance is the authored keep-out (already ≥ the 8 m corridor).
                clear.Add(new GroveClearRoute(route.StartX, route.StartZ, route.EndX, route.EndZ,
                    Mathf.Max(ForestDensityRules.RoadClearanceMeters, route.ClearanceMeters)));
            }
            var pads = new List<GroveKeepout>(keepouts.Count);
            for (int i = 0; i < keepouts.Count; i++)
            {
                var keepout = keepouts[i];
                pads.Add(new GroveKeepout(keepout.X, keepout.Z, keepout.RadiusMeters));
            }

            var plan = ForestGrovePlanner.Plan(areaMin.x, areaMin.y, areaMax.x, areaMax.y, seed, level,
                PlatformRealismProfile.Current == BuildPlatformProfile.DesktopLaptop, clear, pads,
                sampleGroundHeight ? (System.Func<float, float, float>)GroundHeightAt : null,
                sampleSlopeDegrees: null, groveCount: groveCount,
                biome: driver != null ? driver.CurrentBiome : WorldBiome.Forest);

            var canopy = new List<Matrix4x4>(plan.Count);
            var mid = new List<Matrix4x4>(plan.Count);
            var ground = new List<Matrix4x4>(plan.Count);
            var canopyTint = new List<Vector4>(plan.Count);
            var midTint = new List<Vector4>(plan.Count);
            var groundTint = new List<Vector4>(plan.Count);
            for (int i = 0; i < plan.Count; i++)
            {
                var instance = plan[i];
                // The base is sunk into the slope, so nothing hovers on a hillside.
                var position = new Vector3(instance.X, instance.Y - instance.SinkMeters, instance.Z);
                float height = ForestDensityRules.HeightFor(instance.Layer);
                var rotation = instance.Layer == ForestLayer.FallenLog
                    ? Quaternion.Euler(0f, instance.YawDegrees, 90f)     // logs lie along the ground
                    : Quaternion.Euler(0f, instance.YawDegrees, 0f);
                var scale = instance.Layer == ForestLayer.FallenLog
                    ? new Vector3(0.45f * instance.Scale, 3.2f * instance.Scale, 0.45f * instance.Scale)
                    : new Vector3(instance.Scale, height * 0.08f * instance.Scale, instance.Scale);
                var matrix = Matrix4x4.TRS(position, rotation, scale);
                var tint = new Vector4(instance.TintR, instance.TintG, instance.TintB, 1f);
                switch (instance.Layer)
                {
                    case ForestLayer.Canopy:
                    case ForestLayer.Sapling:
                        canopy.Add(matrix);
                        canopyTint.Add(tint);
                        break;
                    case ForestLayer.FallenLog:
                    case ForestLayer.Boulder:
                        mid.Add(matrix);
                        midTint.Add(tint);
                        break;
                    default:
                        ground.Add(matrix);
                        groundTint.Add(tint);
                        break;
                }
            }

            _groveCanopy = Batch(canopy);
            _groveMid = Batch(mid);
            _groveGround = Batch(ground);
            _groveCanopyTint = BatchTints(canopyTint);
            _groveMidTint = BatchTints(midTint);
            _groveGroundTint = BatchTints(groundTint);
            _groveInstances = canopy.Count + mid.Count + ground.Count;
        }

        /// <summary>
        /// Phase I5: the roadside story. <see cref="RoadsidePropRules"/> decides where the marker posts, cairns and
        /// mossy deadwood go (9–15 m off the centreline, so the 8 m corridor stays clear; 0.15–0.30 m sunk; ±8 %
        /// tints); this method turns the plan into three instanced batches. Nothing here adds a collider, so a verge
        /// full of timber cannot change how the rig drives over it.
        /// </summary>
        void BuildRoadsideProps(List<ForestSceneryRoute> routes, List<ForestSceneryKeepout> keepouts)
        {
            _roadsideInstances = 0;
            if (!drawRoadsideProps) return;
            int level = driver != null ? driver.EffectiveLevel : VisualFidelity.MinLevel;
            if (level < RoadsidePropRules.MinimumLevel) return;

            var clear = new List<GroveClearRoute>(routes.Count);
            for (int i = 0; i < routes.Count; i++)
            {
                var route = routes[i];
                clear.Add(new GroveClearRoute(route.StartX, route.StartZ, route.EndX, route.EndZ,
                    Mathf.Max(ForestDensityRules.RoadClearanceMeters, route.ClearanceMeters)));
            }
            var pads = new List<GroveKeepout>(keepouts.Count);
            for (int i = 0; i < keepouts.Count; i++)
                pads.Add(new GroveKeepout(keepouts[i].X, keepouts[i].Z, keepouts[i].RadiusMeters));

            var biome = driver != null ? driver.CurrentBiome : World.WorldBiome.Forest;
            var plan = RoadsidePropRules.Plan(clear, pads, biome,
                PlatformRealismProfile.Current == BuildPlatformProfile.DesktopLaptop, seed, level);
            if (plan.Count == 0) return;

            var posts = new List<Matrix4x4>(plan.Count);
            var cairns = new List<Matrix4x4>(plan.Count);
            var deadwood = new List<Matrix4x4>(plan.Count);
            var postTint = new List<Vector4>(plan.Count);
            var cairnTint = new List<Vector4>(plan.Count);
            var deadwoodTint = new List<Vector4>(plan.Count);
            for (int i = 0; i < plan.Count; i++)
            {
                var prop = plan[i];
                float y = sampleGroundHeight ? GroundHeightAt(prop.X, prop.Z) : 0f;
                var tint = new Vector4(prop.TintR, prop.TintG, prop.TintB, 1f);
                switch (prop.Kind)
                {
                    case RoadsidePropKind.TrailPost:
                    {
                        // A weathered post: 2 m of 18 cm timber standing in the verge, leaning a few degrees.
                        var rotation = Quaternion.Euler(prop.Scale * 2.1f, prop.YawDegrees, prop.Scale * 1.4f);
                        var position = new Vector3(prop.X, y + 1.0f - prop.SinkMeters, prop.Z);
                        posts.Add(Matrix4x4.TRS(position, rotation,
                            new Vector3(0.18f * prop.Scale, 2.0f * prop.Scale, 0.18f * prop.Scale)));
                        postTint.Add(tint);
                        break;
                    }
                    case RoadsidePropKind.Cairn:
                    {
                        var rotation = Quaternion.Euler(0f, prop.YawDegrees, 0f);
                        var position = new Vector3(prop.X, y + 0.30f - prop.SinkMeters, prop.Z);
                        cairns.Add(Matrix4x4.TRS(position, rotation,
                            new Vector3(0.75f * prop.Scale, 0.62f * prop.Scale, 0.75f * prop.Scale)));
                        cairnTint.Add(tint);
                        break;
                    }
                    default:
                    {
                        // Deadwood lies where it fell, half off the verge, tipped over on its side.
                        var rotation = Quaternion.Euler(90f, prop.YawDegrees, 0f);
                        var position = new Vector3(prop.X, y + 0.22f * prop.Scale - prop.SinkMeters, prop.Z);
                        deadwood.Add(Matrix4x4.TRS(position, rotation,
                            new Vector3(0.26f * prop.Scale, 3.0f * prop.Scale, 0.26f * prop.Scale)));
                        deadwoodTint.Add(tint);
                        break;
                    }
                }
            }

            _roadsidePosts = Batch(posts);
            _roadsideCairns = Batch(cairns);
            _roadsideDeadwood = Batch(deadwood);
            _roadsidePostTint = BatchTints(postTint);
            _roadsideCairnTint = BatchTints(cairnTint);
            _roadsideDeadwoodTint = BatchTints(deadwoodTint);
            _roadsideInstances = posts.Count + cairns.Count + deadwood.Count;
        }

        static Vector4[][] BatchTints(List<Vector4> tints)
        {
            const int maxInstancesPerDraw = 1023;
            var batches = new Vector4[(tints.Count + maxInstancesPerDraw - 1) / maxInstancesPerDraw][];
            for (int start = 0, batch = 0; start < tints.Count; start += maxInstancesPerDraw, batch++)
            {
                int count = Mathf.Min(maxInstancesPerDraw, tints.Count - start);
                batches[batch] = new Vector4[count];
                tints.CopyTo(start, batches[batch], 0, count);
            }
            return batches;
        }

        /// <summary>
        /// Distance in metres from (x, z) to the nearest route centreline, for the spawn grove's road keep-out.
        /// Built once from the same route list the plan uses; null when there are no routes.
        /// </summary>
        static System.Func<float, float, float> DistanceToRoute(List<ForestSceneryRoute> routes)
        {
            if (routes == null || routes.Count == 0) return null;
            return (x, z) =>
            {
                float best = float.MaxValue;
                for (int i = 0; i < routes.Count; i++)
                {
                    var route = routes[i];
                    float vx = route.EndX - route.StartX;
                    float vz = route.EndZ - route.StartZ;
                    float lengthSq = vx * vx + vz * vz;
                    float t = lengthSq > 0.0001f
                        ? Mathf.Clamp01(((x - route.StartX) * vx + (z - route.StartZ) * vz) / lengthSq)
                        : 0f;
                    float px = route.StartX + vx * t;
                    float pz = route.StartZ + vz * t;
                    float dx = x - px;
                    float dz = z - pz;
                    float distance = Mathf.Sqrt(dx * dx + dz * dz);
                    if (distance < best) best = distance;
                }
                return best;
            };
        }

        /// <summary>Ground height under (x, z): the top of whatever collider is there,
        /// else 0. Runs once at scene setup, never per frame.</summary>
        float GroundHeightAt(float x, float z)
        {
            var origin = new Vector3(x, GroundProbeHeightMeters, z);
            if (Physics.Raycast(origin, Vector3.down, out var hit, GroundProbeHeightMeters * 2f,
                    ~0, QueryTriggerInteraction.Ignore))
                return hit.point.y;
            return 0f;
        }

        /// <summary>Probe start height: above every mainland heightfield peak.</summary>
        public const float GroundProbeHeightMeters = 600f;

        static Matrix4x4[][] Batch(List<Matrix4x4> matrices)
        {
            const int maxInstancesPerDraw = 1023;
            var batches = new Matrix4x4[(matrices.Count + maxInstancesPerDraw - 1) / maxInstancesPerDraw][];
            for (int start = 0, batch = 0; start < matrices.Count; start += maxInstancesPerDraw, batch++)
            {
                int count = Mathf.Min(maxInstancesPerDraw, matrices.Count - start);
                batches[batch] = new Matrix4x4[count];
                matrices.CopyTo(start, batches[batch], 0, count);
            }
            return batches;
        }

        void LateUpdate()
        {
            RenderImmediate(driver != null ? driver.Camera : Camera.main);
        }

        public void RenderImmediate(Camera camera)
        {
            if (driver == null || driver.EffectiveLevel < 1) return;
            if (camera == null) return;
            Draw(_pineMesh, pineMaterial, _pines, camera, InstanceLayer.Pine);
            Draw(_boulderMesh, boulderMaterial, _boulders, camera, InstanceLayer.Boulder);
            Draw(_logMesh, groundDetailMaterial != null ? groundDetailMaterial : boulderMaterial,
                _groundDetail, camera, InstanceLayer.GroundDetail);
            Draw(_pineMesh, treelineMaterial != null ? treelineMaterial : pineMaterial,
                _treeline, camera, InstanceLayer.Treeline);

            // Phase I2: the clustered groves, three batches with per-instance tints.
            var groveMat = groveMaterial != null ? groveMaterial : pineMaterial;
            DrawTinted(_pineMesh, groveMat, _groveCanopy, _groveCanopyTint, camera, InstanceLayer.Grove);
            DrawTinted(_logMesh, groveMat, _groveMid, _groveMidTint, camera, InstanceLayer.Grove);
            DrawTinted(_logMesh, groveMat, _groveGround, _groveGroundTint, camera, InstanceLayer.Grove);

            // Phase I5: the roadside verges. Same material and tint path as the groves, three extra draws at most.
            var roadsideMat = groundDetailMaterial != null ? groundDetailMaterial : groveMat;
            DrawTinted(_logMesh, roadsideMat, _roadsidePosts, _roadsidePostTint, camera, InstanceLayer.Grove);
            DrawTinted(_boulderMesh, boulderMaterial != null ? boulderMaterial : roadsideMat, _roadsideCairns,
                _roadsideCairnTint, camera, InstanceLayer.Grove);
            DrawTinted(_logMesh, roadsideMat, _roadsideDeadwood, _roadsideDeadwoodTint, camera, InstanceLayer.Grove);

            // Contact grounding last, so it never hides geometry; one instanced batch for the whole forest.
            DrawContactShadows(camera);
        }

        /// <summary>
        /// Grounds every planned prop with a soft shadow disc. The discs are built once from the same placements
        /// (so they sit exactly under the trees and rocks) and drawn as one instanced batch — the cheapest honest
        /// answer to "nothing casts a contact shadow" on a phone that cannot afford a shadow cascade per prop.
        /// </summary>
        void BuildContactShadows(List<ForestSceneryPlacement> plan)
        {
            _contactShadows = null;
            ContactShadowCount = 0;
            if (!drawContactShadows || plan == null || plan.Count == 0) return;

            var matrices = new List<Matrix4x4>(plan.Count);
            for (int i = 0; i < plan.Count; i++)
            {
                var placement = plan[i];
                SurfaceKind kind;
                switch (placement.Kind)
                {
                    case ForestSceneryKind.Pine:
                    case ForestSceneryKind.TreelineSilhouette:
                        kind = SurfaceKind.Bark;
                        break;
                    case ForestSceneryKind.Boulder:
                        kind = SurfaceKind.Rock;
                        break;
                    default:
                        kind = SurfaceKind.Foliage;
                        break;
                }
                // A treeline silhouette is 200 m away: its disc would be invisible and would only cost fill rate.
                if (placement.Kind == ForestSceneryKind.TreelineSilhouette) continue;
                float radius = SurfaceTextureRules.ContactShadowRadiusFor(kind, placement.Scale);
                var position = new Vector3(placement.X, placement.Y + SurfaceTextureRules.ContactShadowLiftMeters,
                    placement.Z);
                matrices.Add(Matrix4x4.TRS(position, Quaternion.Euler(0f, placement.YawDegrees, 0f),
                    new Vector3(radius * 2f, 1f, radius * 2f)));
            }
            if (matrices.Count == 0) return;
            _contactShadows = Batch(matrices);
            ContactShadowCount = matrices.Count;
        }

        /// <summary>The radial fade this batch needs: darkest in the middle, nothing at the rim.</summary>
        Material ContactShadowMaterial()
        {
            if (_contactShadowMaterial != null) return _contactShadowMaterial;
            // Never an unsupported shader: on Android a Wayfinder custom shader that fails to compile is magenta, and
            // a magenta disc under every tree is worse than no disc at all.
            var shader = ShaderGuard.Resolve(Wayfinder.Core.RuntimeShaderCatalog.UrpUnlit,
                Wayfinder.Core.RuntimeShaderCatalog.UrpLit);
            if (shader == null) return null;
            _contactShadowMaterial = new Material(shader) { name = "WayfinderForestContactShadow" };
            _contactShadowMaterial.enableInstancing = true;
            _contactShadowMaterial.SetTexture("_BaseMap", ContactShadowTexture());
            _contactShadowMaterial.SetColor("_BaseColor",
                new Color(0.02f, 0.02f, 0.025f, SurfaceTextureRules.ContactShadowOpacityFor(SurfaceKind.Bark)));
            _contactShadowMaterial.SetFloat("_Surface", 1f);
            _contactShadowMaterial.SetFloat("_Blend", 0f);
            _contactShadowMaterial.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            _contactShadowMaterial.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            _contactShadowMaterial.SetFloat("_ZWrite", 0f);
            _contactShadowMaterial.SetFloat("_Cull", 0f);
            _contactShadowMaterial.SetOverrideTag("RenderType", "Transparent");
            _contactShadowMaterial.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            return _contactShadowMaterial;
        }

        static Texture2D _contactShadowTexture;

        /// <summary>
        /// A 32 x 32 radial gradient, generated once. A flat transparent disc reads as a dark coin; the gradient is
        /// what makes it read as shadow. It is a texture this file owns, freed with the material.
        /// </summary>
        static Texture2D ContactShadowTexture()
        {
            if (_contactShadowTexture != null) return _contactShadowTexture;
            const int size = 32;
            var texture = new Texture2D(size, size, TextureFormat.RGBA32, false)
            {
                name = "WayfinderContactShadowGradient",
                wrapMode = TextureWrapMode.Clamp,
                filterMode = FilterMode.Bilinear,
            };
            var pixels = new Color32[size * size];
            for (int y = 0; y < size; y++)
            {
                for (int x = 0; x < size; x++)
                {
                    float dx = (x + 0.5f) / size * 2f - 1f;
                    float dy = (y + 0.5f) / size * 2f - 1f;
                    float r = Mathf.Sqrt(dx * dx + dy * dy);
                    // Smoothstep toward the rim: solid in the middle, feathering out over the last third.
                    float alpha = Mathf.Clamp01(1f - r);
                    alpha = alpha * alpha * (3f - 2f * alpha);
                    pixels[y * size + x] = new Color32(255, 255, 255, (byte)Mathf.RoundToInt(alpha * 255f));
                }
            }
            texture.SetPixels32(pixels);
            texture.Apply(false, false);
            _contactShadowTexture = texture;
            return texture;
        }

        /// <summary>
        /// Frees what this view created. The instanced batches hold no native memory of their own, but the contact
        /// shadow material and its generated gradient texture do — and a scene reload used to leak both.
        /// </summary>
        void OnDestroy()
        {
            if (_contactShadowMaterial != null) Destroy(_contactShadowMaterial);
            _contactShadowMaterial = null;
            _contactShadows = null;
            ContactShadowCount = 0;
            if (_contactShadowTexture != null) Destroy(_contactShadowTexture);
            _contactShadowTexture = null;
        }

        void DrawContactShadows(Camera camera)
        {
            if (!drawContactShadows || _contactShadows == null) return;
            var material = ContactShadowMaterial();
            if (material == null) return;
            if (!material.enableInstancing)
            {
                if (!_warnedContactShadowInstancing)
                {
                    _warnedContactShadowInstancing = true;
                    Debug.LogError("[Wayfinder] Contact-shadow material lost GPU instancing; ground shadows skipped.");
                }
                return;
            }
            for (int i = 0; i < _contactShadows.Length; i++)
            {
                var batch = _contactShadows[i];
                Graphics.DrawMeshInstanced(UnitQuadMesh.Value, 0, material, batch, batch.Length, null,
                    UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, camera);
            }
        }

        /// <summary>The unit quad the discs are drawn on, created once for the whole project.</summary>
        static class UnitQuadMesh
        {
            internal static readonly Mesh Value = VisualMeshFactory.UnitQuad();
        }

        enum InstanceLayer { Pine, Boulder, GroundDetail, Treeline, Grove }

        /// <summary>Property the Wayfinder instanced shader reads for a per-instance colour (Phase I2 tints).</summary>
        public const string InstanceTintProperty = "_InstanceTint";

        MaterialPropertyBlock _tintBlock;

        /// <summary>Draws one layer with the per-instance earth-tone tint the grove planner authored.</summary>
        void DrawTinted(Mesh mesh, Material material, Matrix4x4[][] batches, Vector4[][] tints, Camera camera,
            InstanceLayer layer)
        {
            if (mesh == null || material == null || batches == null || batches.Length == 0) return;
            if (!material.enableInstancing)
            {
                if (!_warnedGroveInstancing)
                {
                    Debug.LogError("[Wayfinder] Grove material '" + material.name +
                                   "' does not support GPU instancing; its groves were skipped.");
                    _warnedGroveInstancing = true;
                }
                return;
            }
            bool tintSupport = material.HasProperty(InstanceTintProperty);
            for (int i = 0; i < batches.Length; i++)
            {
                MaterialPropertyBlock block = null;
                if (tintSupport && tints != null && i < tints.Length && tints[i].Length == batches[i].Length)
                {
                    _tintBlock ??= new MaterialPropertyBlock();
                    _tintBlock.Clear();
                    _tintBlock.SetVectorArray(InstanceTintProperty, tints[i]);
                    block = _tintBlock;
                }
                Graphics.DrawMeshInstanced(mesh, 0, material, batches[i], batches[i].Length, block,
                    UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, camera);
            }
        }

        void Draw(Mesh mesh, Material material, Matrix4x4[][] batches, Camera camera, InstanceLayer layer)
        {
            if (mesh == null || material == null || batches == null || batches.Length == 0) return;
            if (!material.enableInstancing)
            {
                if (!WarnedInstancing(layer))
                {
                    Debug.LogError("[Wayfinder] Forest material '" + material.name +
                                   "' does not support GPU instancing; its draw batches were skipped.");
                    MarkWarnedInstancing(layer);
                }
                return;
            }
            foreach (var batch in batches)
                Graphics.DrawMeshInstanced(mesh, 0, material, batch, batch.Length, null,
                    UnityEngine.Rendering.ShadowCastingMode.On, true, gameObject.layer, camera);
        }

        bool WarnedInstancing(InstanceLayer layer)
        {
            switch (layer)
            {
                case InstanceLayer.Pine: return _warnedPineInstancing;
                case InstanceLayer.Boulder: return _warnedBoulderInstancing;
                case InstanceLayer.GroundDetail: return _warnedGroundDetailInstancing;
                case InstanceLayer.Grove: return _warnedGroveInstancing;
                default: return _warnedTreelineInstancing;
            }
        }

        void MarkWarnedInstancing(InstanceLayer layer)
        {
            switch (layer)
            {
                case InstanceLayer.Pine: _warnedPineInstancing = true; break;
                case InstanceLayer.Boulder: _warnedBoulderInstancing = true; break;
                case InstanceLayer.GroundDetail: _warnedGroundDetailInstancing = true; break;
                default: _warnedTreelineInstancing = true; break;
            }
        }
    }
}

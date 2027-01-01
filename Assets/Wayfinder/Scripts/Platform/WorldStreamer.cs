using System;
using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Platform
{
    /// <summary>
    /// Runtime world chunk streamer (§6.4, §14.2, §18.3, KI-037). Hosts <see cref="ChunkStreamPlanner"/>
    /// inside a Unity scene, executing its state transitions cleanly (<c>Request → DataReady →
    /// Activate → Active → Deactivate → DataReady/Unloaded</c>), building 3D heightfield chunk
    /// meshes + colliders, instantiating verified 3D biome scatter <c>.obj</c> models via
    /// <see cref="StreamingAssetBindings"/>, and attaching verified <c>winch_anchor_bollard.obj</c>
    /// road-shoulder <see cref="WinchAnchor"/> posts with zero handle leaks.
    /// </summary>
    public sealed class WorldStreamer : MonoBehaviour
    {
        public Transform FollowTarget;
        public Material TerrainMaterial;
        public Material ForestTerrainMaterial;
        public Material CanyonTerrainMaterial;
        public Material CityTerrainMaterial;
        public Material WetlandsTerrainMaterial;
        public Material HighlandsTerrainMaterial;
        public Material PropMaterial;
        public Material WinchAnchorMaterial;
        public int ActiveSubdivisions = 16;

        /// <summary>
        /// Phase E2: where the streamer reads the campaign facts that change how the world looks
        /// (repaired bridges, lit relay beacons, cleared rockfalls). Optional: a world with no provider
        /// simply never rebuilds.
        /// </summary>
        public System.Func<WorldRebuildState> RebuildStateProvider;

        /// <summary>
        /// Optional zero-allocation change token for <see cref="RebuildStateProvider"/> (PR #57 hotfix,
        /// BUG 4). When set, the streamer polls this instead of the provider every frame and only builds a
        /// <see cref="WorldRebuildState"/> (which sorts and copies) when the token actually changes.
        /// </summary>
        public System.Func<int> RebuildTokenProvider;

        /// <summary>
        /// Garage apron centres (x.z as a <see cref="Vector2"/>), used for the Phase E2 set-piece 40 m
        /// keep-out (§6.4). A non-readonly <c>List&lt;Vector2&gt;</c> on purpose: Unity serializes neither
        /// <c>readonly</c> fields nor <c>ValueTuple</c>s, so the old field loaded empty in a built scene and
        /// silently disabled the keep-out (BUG 3).
        /// </summary>
        public List<Vector2> GarageAnchors = new List<Vector2>();

        /// <summary>
        /// Phase E4 (A3): distance to the nearest authored road edge, or +inf when there is no route graph.
        /// One implementation lives here because the streamer already owns the scatter surface that answers it.
        /// </summary>
        public float DistanceToRoadEdgeMeters(float x, float z) =>
            ScatterSurface != null ? ScatterSurface.DistanceToRoadEdgeMeters(x, z) : float.PositiveInfinity;

        /// <summary>
        /// The grip a contact point deserves (Phase E4, A3): road surface inside the authored corridor, the
        /// biome's off-road surface outside it. Allocation-free and safe to call from the physics step.
        /// </summary>
        public SurfaceType SurfaceAt(float x, float z)
        {
            var biome = WorldHydrology.NearestBiome(x, z);
            return RoadSurfaceResolver.Resolve(DistanceToRoadEdgeMeters(x, z), biome);
        }

        /// <summary>
        /// Phase E4 (KI-069): where the field events the world should build props for come from. Optional:
        /// with no provider (the slice scene, tests) no event props are ever placed.
        /// </summary>
        public Func<IReadOnlyList<WorldEventDefinition>> FieldEventsProvider;

        WorldRebuildState _rebuildState;
        WorldRebuildView _rebuildView;
        int _lastRebuildToken;
        bool _rebuildPolledOnce;

        public ChunkStreamPlanner Planner { get; private set; }
        public MainlandRouteGraph Routes { get; private set; }
        public WorldScatterSurface ScatterSurface { get; private set; }

        /// <summary>
        /// KI-037: the frame budget that turns "this chunk should activate" into "this chunk activates this
        /// frame, the rest queue". One chunk build per frame once the world is up, four while the starting
        /// 3 × 3 fills in. Created in <see cref="Initialize"/> (never in a field initializer — KI-056).
        /// </summary>
        public ChunkBuildScheduler BuildScheduler { get; private set; }

        /// <summary>
        /// KI-037: true while the chunk the player is standing in is still waiting for its mesh. The HUD asks
        /// this once per refresh to show a loading badge instead of leaving a freeze unexplained.
        /// </summary>
        public bool CurrentChunkPending { get; private set; }

        // Reused every frame: draining the scheduler must not allocate (KI-037).
        readonly List<ChunkCoord> _pendingActivations = new List<ChunkCoord>(ChunkBuildScheduler.DefaultCapacity);
        int _builtThisFrame = -1;

        readonly NoiseField _noise = new NoiseField();
        readonly Dictionary<(int x, int z), GameObject> _activeObjects = new Dictionary<(int, int), GameObject>();
        IReadOnlyDictionary<string, StreamingAssetDefinition> _catalog;

        public int LiveChunkObjectCount => _activeObjects.Count;

        public void Initialize(
            MainlandRouteGraph routes = null,
            IEnumerable<ReservedSocket> reservedSockets = null,
            IReadOnlyDictionary<string, StreamingAssetDefinition> catalog = null)
        {
            Planner = new ChunkStreamPlanner();
            BuildScheduler = new ChunkBuildScheduler();
            _pendingActivations.Clear();
            CurrentChunkPending = false;
            Routes = routes ?? new MainlandRouteGraph();
            TerrainCorridors.Bind(Routes);   // Phase E2: grade relief away from authored roads before baking
            ScatterSurface = new WorldScatterSurface(Routes, reservedSockets, _noise);
            _catalog = catalog ?? StreamingMeshRuntime.LoadDefaultCatalog();
        }

        void Awake()
        {
            if (Planner == null) Initialize();
        }

        void Update()
        {
            if (FollowTarget == null)
            {
                var vc = FindFirstObjectByType<VehicleController>();
                if (vc != null) FollowTarget = vc.transform;
            }
            if (FollowTarget != null)
            {
                Vector3 v = Vector3.zero;
                var rb = FollowTarget.GetComponent<Rigidbody>();
                if (rb != null) v = rb.linearVelocity;
                StepAt(FollowTarget.position.x, FollowTarget.position.z, v.x, v.z);
            }

            // KI-037: build at most MaxChunksPerFrame chunk meshes per frame. Without this, every chunk the
            // planner activates in one step was baked in that same step, which is the frame hitch a player
            // felt crossing a chunk border.
            DrainChunkBuilds();

            // Phase F3: build at most MaxPropsSpawnedPerFrame props, so a chunk streaming in is spread over a
            // few frames instead of one stutter.
            if (_spawnQueue != null && _spawnQueue.Pending > 0) _spawnQueue.Drain();
        }

        /// <summary>
        /// KI-037: executes up to the scheduler's per-frame budget. Chunks whose build was cancelled while it
        /// waited are dropped by the scheduler itself, so this loop never builds a chunk the planner no longer
        /// wants; every chunk it does build is reported back to the planner as active.
        /// </summary>
        void DrainChunkBuilds()
        {
            if (BuildScheduler == null || Planner == null) return;
            int built = BuildScheduler.Drain(_pendingActivations);
            _builtThisFrame = built;
            for (int i = 0; i < _pendingActivations.Count; i++)
            {
                var coord = _pendingActivations[i];
                SpawnChunk(coord.X, coord.Z);
                Planner.MarkActive(coord.X, coord.Z);
            }
        }


        public void StepAt(float worldX, float worldZ, float velX = 0f, float velZ = 0f)
        {
            if (Planner == null) Initialize();
            var commands = Planner.Step(worldX, worldZ, velX, velZ);
            foreach (var cmd in commands)
            {
                switch (cmd.Kind)
                {
                    case StreamCommandKind.Request:
                        // Data is procedural here, so it is ready the moment it is asked for. The *build* is
                        // what costs a frame, and that is what the scheduler below spreads out (KI-037).
                        Planner.MarkDataReady(cmd.ChunkX, cmd.ChunkZ);
                        break;
                    case StreamCommandKind.Activate:
                        QueueChunkBuild(cmd.ChunkX, cmd.ChunkZ, worldX, worldZ);
                        break;
                    case StreamCommandKind.Deactivate:
                        BuildScheduler?.Cancel(new ChunkCoord(cmd.ChunkX, cmd.ChunkZ));
                        DespawnChunk(cmd.ChunkX, cmd.ChunkZ);
                        Planner.MarkDeactivated(cmd.ChunkX, cmd.ChunkZ, out _);
                        break;
                    case StreamCommandKind.Cancel:
                        BuildScheduler?.Cancel(new ChunkCoord(cmd.ChunkX, cmd.ChunkZ));
                        DespawnChunk(cmd.ChunkX, cmd.ChunkZ);
                        break;
                }
            }
            CurrentChunkPending = BuildScheduler != null &&
                Planner != null &&
                BuildScheduler.IsCurrentChunkPending(Planner.CurrentChunk);
        }

        /// <summary>
        /// KI-037: queues one chunk build, ordered by how far the vehicle is from the chunk's centre so the
        /// chunk under or just ahead of the wheels is built first.
        /// </summary>
        void QueueChunkBuild(int cx, int cz, float worldX, float worldZ)
        {
            if (BuildScheduler == null) return;
            float centreX = cx * WorldConstants.ChunkSizeMeters + WorldConstants.ChunkSizeMeters * 0.5f;
            float centreZ = cz * WorldConstants.ChunkSizeMeters + WorldConstants.ChunkSizeMeters * 0.5f;
            float dx = centreX - worldX, dz = centreZ - worldZ;
            BuildScheduler.Enqueue(new ChunkCoord(cx, cz), (float)System.Math.Sqrt(dx * dx + dz * dz));
        }

        int _solidCollidersInChunk;

        /// <summary>
        /// Phase F3: props are built through a per-frame queue, so crossing a chunk boundary cannot create every
        /// prop of that chunk in a single frame. Set to 0 to restore the old single-frame behaviour.
        /// </summary>
        public int MaxPropsSpawnedPerFrame = SpawnBudgetRules.DefaultPerFrame;

        PropSpawnQueue _spawnQueue;
        PropSpawnQueue SpawnQueue => _spawnQueue ?? (_spawnQueue = new PropSpawnQueue());

        void EnqueueProp(in PropSpawnRequest request)
        {
            var queue = SpawnQueue;
            queue.MaxPerFrame = MaxPropsSpawnedPerFrame;
            queue.Enqueue(request);
        }

        public int PendingPropCount => _spawnQueue != null ? _spawnQueue.Pending : 0;

        void SpawnChunk(int cx, int cz)
        {
            DespawnChunk(cx, cz);
            _solidCollidersInChunk = 0;
            float originX = cx * WorldConstants.ChunkSizeMeters;
            float originZ = cz * WorldConstants.ChunkSizeMeters;

            var root = new GameObject($"Chunk_{cx}_{cz}");
            root.transform.SetParent(transform, false);
            root.transform.position = new Vector3(originX, 0f, originZ);

            Mesh mesh = BuildChunkMesh(_noise, cx, cz, Mathf.Clamp(ActiveSubdivisions, 8, 64));
            var mf = root.AddComponent<MeshFilter>();
            mf.sharedMesh = mesh;
            var mr = root.AddComponent<MeshRenderer>();
            var biome = WorldHydrology.NearestBiome(originX + 128f, originZ + 128f);
            var terrainMaterial = TerrainMaterialFor(biome);
            if (terrainMaterial != null) mr.sharedMaterial = terrainMaterial;
            var mc = root.AddComponent<MeshCollider>();
            mc.sharedMesh = mesh;

            var surfaceLabel = root.AddComponent<SurfaceLabel>();
            surfaceLabel.surface = biome switch
            {
                WorldBiome.Wetlands => SurfaceType.ShallowMud,
                WorldBiome.Canyon => SurfaceType.Gravel,
                WorldBiome.City => SurfaceType.BrokenAsphalt,
                _ => SurfaceType.PackedDirt
            };

            if (_catalog != null && _catalog.TryGetValue(StreamingAssetBindings.WinchBollardAssetId, out var winchDef))
            {
                var anchors = ScatterSurface.PlaceWinchAnchorsForChunk(cx, cz);
                for (int i = 0; i < anchors.Count; i++)
                {
                    var a = anchors[i];
                    EnqueueProp(new PropSpawnRequest
                    {
                        Def = winchDef,
                        Material = WinchAnchorMaterial,
                        Parent = root.transform,
                        AddCollider = true,
                        AddWinchAnchor = true,
                        Name = $"WinchAnchor_{cx}_{cz}_{i}",
                        Position = new Vector3(a.X, a.Y, a.Z),
                        Rotation = Quaternion.identity,
                        Scale = Vector3.one
                    });
                }
            }

            foreach (var rules in WorldScatterSurface.DefaultBiomeRules(biome))
            {
                string speciesAssetId = StreamingAssetBindings.ScatterSpeciesAssetFor(rules.SpeciesId);
                if (_catalog == null || !_catalog.TryGetValue(speciesAssetId, out var scatterDef))
                    continue;

                var points = ScatterPlacer.PlaceChunk(cx, cz, rules, ScatterSurface);
                // A2: solid props stop the rig now. The rule (and its per-chunk budget) is engine-free and
                // unit-tested; spread the budget over the whole chunk instead of clustering it at the start.
                bool solid = ScatterColliderRules.IsSolid(scatterDef);
                int stride = solid && points.Count > ScatterColliderRules.MaxSolidCollidersPerChunk
                    ? points.Count / ScatterColliderRules.MaxSolidCollidersPerChunk
                    : 1;
                for (int i = 0; i < points.Count; i++)
                {
                    var p = points[i];
                    bool collides = solid && i % stride == 0 &&
                                    ScatterColliderRules.ShouldAttachCollider(scatterDef, _solidCollidersInChunk) ;
                    if (collides) _solidCollidersInChunk++;
                    EnqueueProp(new PropSpawnRequest
                    {
                        Def = scatterDef,
                        Material = PropMaterial,
                        Parent = root.transform,
                        AddCollider = collides,
                        Name = $"{rules.SpeciesId}_{p.CandidateIndex}",
                        Position = new Vector3(p.X, p.Y, p.Z),
                        Rotation = Quaternion.Euler(0f, p.YawDegrees, 0f),
                        Scale = Vector3.one * p.Scale
                    });
                }
            }

            // Phase E1/E2: curated biome micro-places. Each plan belongs to exactly one chunk (its
            // anchor's), so it is spawned once as that chunk streams in and removed with it.
            if (_catalog != null)
            {
                var plans = BiomeSetPiecePlan.PlansInChunk(cx, cz);
                for (int p = 0; p < plans.Count; p++)
                {
                    var plan = plans[p];
                    var placed = BiomeSetPiecePlan.Place(
                        plan,
                        (x, z) => HeightField.Quantize(_noise.BaseHeight(x, z)),
                        (x, z) => ScatterSurface.DistanceToRoadEdgeMeters(x, z),
                        GarageApronDistance,
                        (x, z) => _noise.SlopeDegrees(x, z, 8f));
                    for (int i = 0; i < placed.Count; i++)
                    {
                        var prop = placed[i];
                        if (!_catalog.TryGetValue(prop.AssetId, out var def)) continue;
                        // A2: a micro-place's shed or canopy post must stop the rig too, under the same
                        // per-chunk budget as the scatter.
                        bool solidProp = ScatterColliderRules.ShouldAttachCollider(def, _solidCollidersInChunk);
                        if (solidProp) _solidCollidersInChunk++;
                        EnqueueProp(new PropSpawnRequest
                        {
                            Def = def,
                            Material = PropMaterial,
                            Parent = root.transform,
                            AddCollider = solidProp,
                            Name = $"{plan.Id}_{i}_{prop.AssetId}",
                            Position = new Vector3(prop.X, prop.Y, prop.Z),
                            Rotation = Quaternion.Euler(0f, prop.YawDegrees, 0f),
                            Scale = Vector3.one * prop.Scale
                        });
                    }
                }
            }

            SpawnFieldEventProps(cx, cz, root);

            _activeObjects[(cx, cz)] = root;
        }

        /// <summary>
        /// Phase E4 (KI-069): one prop per placed, unresolved field event anchored in this chunk, with the
        /// component the player interacts with. Everything is parented to the chunk, so chunk unload removes it
        /// with no extra bookkeeping (and no material is ever mutated — the shared prop material is read-only).
        /// </summary>
        void SpawnFieldEventProps(int cx, int cz, GameObject root)
        {
            if (FieldEventsProvider == null || _catalog == null) return;
            var events = FieldEventsProvider();
            if (events == null) return;

            float minX = cx * WorldConstants.ChunkSizeMeters, minZ = cz * WorldConstants.ChunkSizeMeters;
            float maxX = minX + WorldConstants.ChunkSizeMeters, maxZ = minZ + WorldConstants.ChunkSizeMeters;

            for (int i = 0; i < events.Count; i++)
            {
                var def = events[i];
                if (def == null || !def.HasPosition) continue;
                if (def.X < minX || def.X >= maxX || def.Z < minZ || def.Z >= maxZ) continue;

                string assetId = WorldEventInteractionRules.PropAssetId(def);
                if (string.IsNullOrEmpty(assetId) || !_catalog.TryGetValue(assetId, out var asset)) continue;

                bool solid = WorldEventInteractionRules.PropIsSolid(def) &&
                             ScatterColliderRules.ShouldAttachCollider(asset, _solidCollidersInChunk);
                if (solid) _solidCollidersInChunk++;

                EnqueueProp(new PropSpawnRequest
                {
                    Def = asset,
                    Material = PropMaterial,
                    Parent = root.transform,
                    AddCollider = solid,
                    // A winch obstacle offers an anchor, so the cable attaches to it like any bollard.
                    AddWinchAnchor = def.Type == WorldEventType.WinchObstacle,
                    Name = $"FieldEvent_{def.Id}",
                    Position = new Vector3(def.X, HeightField.Quantize(_noise.BaseHeight(def.X, def.Z)), def.Z),
                    Rotation = Quaternion.identity,
                    Scale = Vector3.one
                });
            }
        }

        /// <summary>Distance to the nearest garage apron centre; +∞ when no garages are registered.</summary>
        float GarageApronDistance(float x, float z)
        {
            float best = float.PositiveInfinity;
            if (GarageAnchors == null) return best;
            for (int i = 0; i < GarageAnchors.Count; i++)
            {
                var g = GarageAnchors[i];
                float dx = x - g.x, dz = z - g.y;   // Vector2 carries (x, z) in .x/.y
                float d = (float)System.Math.Sqrt(dx * dx + dz * dz);
                if (d < best) best = d;
            }
            return best;
        }

        /// <summary>The view that owns this world's rebuildable objects (created once, on demand).</summary>
        public WorldRebuildView RebuildView
        {
            get
            {
                if (_rebuildView == null)
                    _rebuildView = GetComponent<WorldRebuildView>() ?? gameObject.AddComponent<WorldRebuildView>();
                return _rebuildView;
            }
        }

        /// <summary>
        /// Applies the current campaign state once, ignoring the change token. Called on scene load so a
        /// save's repaired bridge and lit relays are already drawn in the first frame (BUG 1.3).
        /// </summary>
        public void ApplyRebuildStateNow()
        {
            if (RebuildStateProvider == null) return;
            var current = RebuildStateProvider();
            _rebuildState = current;
            _lastRebuildToken = RebuildTokenProvider != null ? RebuildTokenProvider() : 0;
            _rebuildPolledOnce = true;
            RebuildView.ApplyInitial(current);
        }

        void LateUpdate()
        {
            if (RebuildStateProvider == null) return;

            // BUG 4: poll cheap facts first. Building a WorldRebuildState sorts and copies both lists, so
            // it must not happen once per frame; with a token provider an unchanged world costs one int.
            if (RebuildTokenProvider != null)
            {
                int token = RebuildTokenProvider();
                if (_rebuildPolledOnce && token == _lastRebuildToken) return;
                _lastRebuildToken = token;
            }
            _rebuildPolledOnce = true;

            var current = RebuildStateProvider();
            if (!WorldRebuildRules.RequiresVisualUpdate(_rebuildState, current)) return;
            _rebuildState = current;
            RebuildView.Apply(current);
        }

        Material TerrainMaterialFor(WorldBiome biome)
        {
            switch (biome)
            {
                case WorldBiome.Canyon: return CanyonTerrainMaterial != null ? CanyonTerrainMaterial : TerrainMaterial;
                case WorldBiome.City: return CityTerrainMaterial != null ? CityTerrainMaterial : TerrainMaterial;
                case WorldBiome.Wetlands: return WetlandsTerrainMaterial != null ? WetlandsTerrainMaterial : TerrainMaterial;
                case WorldBiome.Highlands: return HighlandsTerrainMaterial != null ? HighlandsTerrainMaterial : TerrainMaterial;
                default: return ForestTerrainMaterial != null ? ForestTerrainMaterial : TerrainMaterial;
            }
        }

        public static Mesh BuildChunkMesh(NoiseField noise, int chunkX, int chunkZ, int quadsPerSide)
        {
            int vertsPerSide = quadsPerSide + 1;
            float step = (float)WorldConstants.ChunkSizeMeters / quadsPerSide;
            float originX = chunkX * WorldConstants.ChunkSizeMeters;
            float originZ = chunkZ * WorldConstants.ChunkSizeMeters;

            var verts = new Vector3[vertsPerSide * vertsPerSide];
            var uvs = new Vector2[vertsPerSide * vertsPerSide];
            var tris = new int[quadsPerSide * quadsPerSide * 6];

            for (int z = 0; z < vertsPerSide; z++)
            for (int x = 0; x < vertsPerSide; x++)
            {
                int idx = z * vertsPerSide + x;
                float lx = x * step, lz = z * step;
                float wy = HeightField.Quantize(noise.BaseHeight(originX + lx, originZ + lz));
                verts[idx] = new Vector3(lx, wy, lz);
                uvs[idx] = new Vector2((float)x / quadsPerSide, (float)z / quadsPerSide);
            }

            int t = 0;
            for (int z = 0; z < quadsPerSide; z++)
            for (int x = 0; x < quadsPerSide; x++)
            {
                int i0 = z * vertsPerSide + x;
                int i1 = i0 + 1;
                int i2 = i0 + vertsPerSide;
                int i3 = i2 + 1;
                tris[t++] = i0; tris[t++] = i2; tris[t++] = i1;
                tris[t++] = i1; tris[t++] = i2; tris[t++] = i3;
            }

            var mesh = new Mesh { name = $"chunk_{chunkX}_{chunkZ}" };
            mesh.vertices = verts;
            mesh.uv = uvs;
            mesh.triangles = tris;
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        void DespawnChunk(int cx, int cz)
        {
            if (!_activeObjects.TryGetValue((cx, cz), out var go)) return;
            _activeObjects.Remove((cx, cz));   // note: the mesh is about to die with the object
            if (go == null) return;

            // A1: the heightfield mesh is built for this chunk alone, so nothing else will ever free it.
            // Destroying only the GameObject leaked one mesh per chunk crossing.
            var filter = go.GetComponent<MeshFilter>();
            if (filter != null && filter.sharedMesh != null) ReleaseUnityObject(filter.sharedMesh);

            // A1: DestroyImmediate in play mode stalls the frame and is not safe during physics callbacks.
            if (Application.isPlaying) Destroy(go);
            else DestroyImmediate(go);
        }

        /// <summary>
        /// Frees a Unity object with the right call for the current mode. Named <c>ReleaseUnityObject</c> and not
        /// <c>DestroyObject</c> because <c>Object.DestroyObject</c> is an inherited member: the old name shadowed
        /// it and every real Unity compile emitted CS0108 (Phase H5 warning cleanup).
        /// </summary>
        static void ReleaseUnityObject(UnityEngine.Object target)
        {
            if (target == null) return;
            if (Application.isPlaying) Destroy(target);
            else DestroyImmediate(target);
        }

        void OnDestroy()
        {
            var keys = new List<(int x, int z)>(_activeObjects.Keys);
            foreach (var k in keys) DespawnChunk(k.x, k.z);
        }
    }
}

using System;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H3, part B: the renderer for <see cref="WildlifeFlock"/> (LEVEL 5+).
    ///
    /// Twenty-four instances in one instanced batch: a procedural V-wing silhouette for birds (the flap is a roll
    /// applied to the instance matrix, so there is no skinned mesh and no per-bone cost) and a small amber quad for
    /// fireflies. Everything the view needs is read from the engine-free flock; the view allocates its pool, its two
    /// meshes and its two materials once and destroys them in <see cref="OnDestroy"/>.
    ///
    /// The horn arrives through <see cref="StartleByHorn"/>, which the driver calls when the player sounds it — the
    /// same call the HUD button makes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(225)]
    public sealed class WildlifeView : MonoBehaviour
    {
        /// <summary>First visual level that draws wildlife.</summary>
        /// <summary>Lowest LEVEL that draws wildlife; the value itself lives in <see cref="WildlifeFlock"/>.</summary>
        public static int MinimumLevel => WildlifeFlock.MinimumLevel;
        /// <summary>Seconds between biome/night re-checks (a flock is not rebuilt every frame).</summary>
        public const float ReseedIntervalSeconds = 1f;

        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public VehicleController controller;
        public Camera cameraOverride;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public int levelOverride;
        public bool freezeForCapture;
        public float frozenTimeSeconds = 12.5f;

        public bool Active { get; private set; }
        public int LiveCount { get; private set; }
        public WildlifeKind ActiveKind => _flock.ActiveKind;
        public int StartledCount => _flock.StartledCount;
        public string LastNote { get; private set; } = "wildlife idle";
        public WildlifeFlock Flock => _flock;
        /// <summary>Phase I3: which species instance <paramref name="index"/> is drawn as in the current biome.</summary>
        public BirdSpecies SpeciesFor(int index) => WildlifeEcosystemRules.BirdSpeciesFor(_flock.Biome, index);

        readonly WildlifeFlock _flock = new WildlifeFlock();
        readonly Matrix4x4[] _birdChunk = new Matrix4x4[WildlifeFlock.MaxCapacity];
        readonly Matrix4x4[] _flyChunk = new Matrix4x4[WildlifeFlock.MaxCapacity];
        readonly Matrix4x4[] _speciesChunk = new Matrix4x4[WildlifeFlock.MaxCapacity];
        Mesh _wingMesh;
        Mesh _quadMesh;
        Material _birdMaterial;
        Material _fireflyMaterial;
        // Built in Awake, not in a field initializer (KI-056).
        Material[] _speciesMaterials;
        float _time;
        float _reseedIn = ReseedIntervalSeconds;
        bool _hornRequested;
        WorldBiome _seededBiome = (WorldBiome)(-1);
        bool _seededNight;
        Vector3 _seedCentre;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (controller == null) controller = FindFirstObjectByType<VehicleController>();
            if (cameraOverride == null && driver != null) cameraOverride = driver.Camera;
            _wingMesh = BuildWingMesh();
            _quadMesh = BuildQuadMesh();
            _birdMaterial = BuildMaterial("WayfinderWildlifeBird", new Color(0.16f, 0.17f, 0.19f, 0.85f));
            _fireflyMaterial = BuildMaterial("WayfinderWildlifeFirefly", new Color(0.86f, 0.96f, 0.42f, 0.9f));
            // Phase I3: one tint per species, so a hawk is not a crow with a bigger scale.
            _speciesMaterials = new Material[6];
            for (int species = (int)BirdSpecies.Hawk; species <= (int)BirdSpecies.Pigeon; species++)
            {
                WildlifeEcosystemRules.TintFor((BirdSpecies)species, out float r, out float g, out float b);
                _speciesMaterials[species] = BuildMaterial("WayfinderWildlife" + (BirdSpecies)species,
                    new Color(r, g, b, 0.9f));
            }
        }

        Material BuildMaterial(string name, Color colour)
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return null;
            var material = new Material(shader) { name = name };
            // DrawMeshInstanced throws every frame on a material without instancing (KI-060 class).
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
        /// A V-wing silhouette: two triangles swept back from a body point. Four vertices, six indices — cheap
        /// enough that 24 of them cost less than one skinned bird.
        /// </summary>
        static Mesh BuildWingMesh()
        {
            var mesh = new Mesh { name = "WayfinderWildlifeWing" };
            mesh.vertices = new[]
            {
                new Vector3(0f, 0f, 0.15f),      // nose
                new Vector3(-1.1f, 0.12f, -0.45f), // left wingtip
                new Vector3(0f, 0f, -0.25f),     // tail
                new Vector3(1.1f, 0.12f, -0.45f)   // right wingtip
            };
            mesh.triangles = new[] { 0, 1, 2, 0, 2, 3 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        static Mesh BuildQuadMesh()
        {
            var mesh = new Mesh { name = "WayfinderWildlifeQuad" };
            mesh.vertices = new[]
            {
                new Vector3(-0.5f, -0.5f, 0f), new Vector3(0.5f, -0.5f, 0f),
                new Vector3(-0.5f, 0.5f, 0f), new Vector3(0.5f, 0.5f, 0f)
            };
            mesh.triangles = new[] { 0, 2, 1, 2, 3, 1 };
            mesh.RecalculateNormals();
            mesh.RecalculateBounds();
            return mesh;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            int level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            bool wanted = level >= WildlifeFlock.MinimumLevel && activeTier != VisualFidelityTier.BatteryLow;
            if (!wanted)
            {
                Active = false;
                LiveCount = 0;
                _seededBiome = (WorldBiome)(-1);
                LastNote = "wildlife off @ LEVEL " + level;
                return;
            }
            Active = true;
            // Phase H4: the platform pool. 24 on a phone, up to 48 on a desktop; the flock scales the biome's
            // authored count by the same ratio, so a bigger pool means more birds, not empty slots.
            int pool = Math.Min(PlatformRealismProfile.WildlifeCap(level), WildlifeFlock.MaxCapacity);
            _flock.CapacityLimit = Math.Max(WildlifeFlock.Capacity, pool);
            _reseedIn = 0f;   // reseed on the next step
            LastNote = "wildlife LEVEL " + level + " (" + activeTier + ", pool " + _flock.CapacityLimit + ")";
        }

        /// <summary>Sounds the horn at the flock: perched birds inside <see cref="WildlifeFlock.HornStartleMeters"/> lift.</summary>
        public void StartleByHorn() => _hornRequested = true;

        Vector3 Centre()
        {
            if (controller != null) return controller.transform.position;
            var camera = cameraOverride != null ? cameraOverride : Camera.main;
            return camera != null ? camera.transform.position : transform.position;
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
                var sky = driver != null ? driver.CurrentSky : null;
                bool night = sky != null ? sky.IsNight : false;
                var biome = WorldHydrology.NearestBiome(centre.x, centre.z);
                if (biome != _seededBiome || night != _seededNight || Vector3.Distance(centre, _seedCentre) > 120f)
                {
                    _seededBiome = biome;
                    _seededNight = night;
                    _seedCentre = centre;
                    _flock.Reset((ulong)VisualFidelity.CanonicalVisualSeed ^ (ulong)(biome + 1) * 7919UL,
                        biome, night, centre.x, centre.z);
                    LastNote = _flock.ToString();
                }
            }

            _flock.Step(freezeForCapture ? 0f : dt, centre.x, centre.z, _hornRequested);
            _hornRequested = false;
        }

        /// <summary>Draws the flock (called by the driver next to the weather and mote fields).</summary>
        public void Draw(Camera camera)
        {
            if (!Active) return;
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            int birds = 0, flies = 0;
            for (int i = 0; i < WildlifeFlock.MaxCapacity; i++)
            {
                if (!_flock.TryGet(i, out var instance) || !instance.Alive) continue;
                var position = new Vector3(instance.X, instance.Y, instance.Z);
                if (instance.Kind == WildlifeKind.Firefly)
                {
                    if (flies >= _flyChunk.Length) continue;
                    _flyChunk[flies++] = Matrix4x4.TRS(position,
                        cam != null ? Quaternion.LookRotation(position - cam.transform.position, Vector3.up) : Quaternion.identity,
                        new Vector3(0.16f, 0.16f, 1f));
                    continue;
                }
                if (WildlifeFlock.HasDeparted(instance)) continue;
                if (birds >= _birdChunk.Length) continue;
                // Flap is a roll of the silhouette: at phase 0 the wings are level, at 0.5 they are folded up.
                float flap = Mathf.Sin(WildlifeFlock.FlapCycle(instance, _time) * Mathf.PI * 2f) * 38f;
                var heading = cam != null ? cam.transform.position - position : Vector3.forward;
                heading.y = 0f;
                var yaw = heading.sqrMagnitude > 0.001f ? Quaternion.LookRotation(heading.normalized, Vector3.up)
                    : Quaternion.identity;
                float scale = 0.8f + instance.Startle * 0.2f;
                _birdChunk[birds++] = Matrix4x4.TRS(position, yaw * Quaternion.Euler(0f, 0f, flap),
                    new Vector3(scale, scale, scale));
            }

            LiveCount = birds + flies;
            // Phase I3: draw one batch per species. A hawk glides (its wing-roll is damped almost to nothing) and
            // is drawn half again as large; a songbird beats constantly at two-thirds the size. Same mesh, same
            // instancing cost — only the transform differs.
            int drawn = 0;
            for (int species = (int)BirdSpecies.Hawk; species <= (int)BirdSpecies.Pigeon; species++)
            {
                var material = _speciesMaterials[species];
                if (material == null || _wingMesh == null || !material.enableInstancing) continue;
                int count = 0;
                for (int i = 0; i < WildlifeFlock.MaxCapacity; i++)
                {
                    if (!_flock.TryGet(i, out var instance) || !instance.Alive) continue;
                    if (instance.Kind == WildlifeKind.Firefly) continue;
                    if (WildlifeFlock.HasDeparted(instance)) continue;
                    if ((int)WildlifeEcosystemRules.BirdSpeciesFor(_flock.Biome, i) != species) continue;
                    if (count >= _speciesChunk.Length) break;
                    var position = new Vector3(instance.X, instance.Y, instance.Z);
                    float flap = Mathf.Sin(WildlifeFlock.FlapCycle(instance, _time) * Mathf.PI * 2f) * 38f;
                    // Glide bias damps the beat; a third of the birds still beat while they glide, so a thermal
                    // reads as a mix rather than a frozen flock.
                    float glide = WildlifeEcosystemRules.GlideBiasFor((BirdSpecies)species);
                    float beat = Mathf.Abs(Mathf.Sin(_time * 0.7f + instance.Phase)) > 0.55f ? 1f : (1f - glide);
                    var heading = cam != null ? cam.transform.position - position : Vector3.forward;
                    heading.y = 0f;
                    var yaw = heading.sqrMagnitude > 0.001f
                        ? Quaternion.LookRotation(heading.normalized, Vector3.up)
                        : Quaternion.identity;
                    float scale = WildlifeEcosystemRules.ScaleFor((BirdSpecies)species) *
                                  (0.85f + instance.Startle * 0.2f);
                    _speciesChunk[count++] = Matrix4x4.TRS(position, yaw * Quaternion.Euler(0f, 0f, flap * beat),
                        new Vector3(scale, scale, scale));
                }
                if (count <= 0) continue;
                Graphics.DrawMeshInstanced(_wingMesh, 0, material, _speciesChunk, count, null,
                    ShadowCastingMode.Off, false, gameObject.layer, cam);
                drawn += count;
            }
            // Anything the species pass did not claim (an unusual biome) still draws with the original material.
            if (drawn == 0 && birds > 0 && _birdMaterial != null && _wingMesh != null && _birdMaterial.enableInstancing)
                Graphics.DrawMeshInstanced(_wingMesh, 0, _birdMaterial, _birdChunk, birds, null,
                    ShadowCastingMode.Off, false, gameObject.layer, cam);
            if (flies > 0 && _fireflyMaterial != null && _quadMesh != null && _fireflyMaterial.enableInstancing)
                Graphics.DrawMeshInstanced(_quadMesh, 0, _fireflyMaterial, _flyChunk, flies, null,
                    ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        void OnDestroy()
        {
            if (_birdMaterial != null) Destroy(_birdMaterial);
            if (_fireflyMaterial != null) Destroy(_fireflyMaterial);
            for (int i = 0; i < _speciesMaterials.Length; i++)
            {
                if (_speciesMaterials[i] != null) Destroy(_speciesMaterials[i]);
                _speciesMaterials[i] = null;
            }
            if (_wingMesh != null) Destroy(_wingMesh);
            if (_quadMesh != null) Destroy(_quadMesh);
            _birdMaterial = null;
            _fireflyMaterial = null;
            _wingMesh = null;
            _quadMesh = null;
        }
    }
}

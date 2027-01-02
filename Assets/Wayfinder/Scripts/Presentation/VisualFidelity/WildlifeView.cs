using System;
using System.Collections.Generic;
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
        /// <summary>Last frame's altitude per bird slot, for the climb rate. NaN until a bird is first seen.</summary>
        readonly float[] _previousAltitude = CreateNaNs(WildlifeFlock.MaxCapacity);

        static float[] CreateNaNs(int count)
        {
            var values = new float[count];
            for (int i = 0; i < count; i++) values[i] = float.NaN;
            return values;
        }

        /// <summary>
        /// Climb signal 0..1 for one bird: its vertical speed this frame over the flock's lift speed. Zero on the first
        /// frame a bird is seen (no rate yet) and whenever it is descending or level.
        /// </summary>
        float ClimbFraction(int slot, float altitude)
        {
            float previous = _previousAltitude[slot];
            _previousAltitude[slot] = altitude;
            float dt = Time.deltaTime;
            if (float.IsNaN(previous) || dt <= 0f) return 0f;
            float rate = (altitude - previous) / dt;
            return Mathf.Clamp01(rate / WildlifeFlock.LiftSpeedMetersPerSecond);
        }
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
        /// A sculpted bird (I3.1 realism pass), still one instanced mesh and ~34 triangles: a streamlined torso,
        /// a head with a beak, a flared tail fan, and a cambered two-panel wing per side (an inner arm panel and a
        /// swept outer primaries panel, each angled up a little so the bird is not a flat cross).
        ///
        /// The flap is a roll applied to the instance matrix — no bones, no skinned mesh, no per-bird cost.
        /// </summary>
        static Mesh BuildWingMesh()
        {
            var mesh = new Mesh { name = "WayfinderWildlifeBird" };
            var vertices = new List<Vector3>();
            var triangles = new List<int>();

            void Tri(Vector3 a, Vector3 b, Vector3 c)
            {
                int first = vertices.Count;
                vertices.Add(a);
                vertices.Add(b);
                vertices.Add(c);
                triangles.Add(first);
                triangles.Add(first + 1);
                triangles.Add(first + 2);
            }

            // Torso: nose, crown, chin, flanks, rump — a stretched octahedron is plenty at 30 m.
            var nose = new Vector3(0f, 0f, 0.30f);
            var crown = new Vector3(0f, 0.06f, 0.06f);
            var chin = new Vector3(0f, -0.05f, 0.04f);
            var left = new Vector3(-0.055f, 0f, 0f);
            var right = new Vector3(0.055f, 0f, 0f);
            var rump = new Vector3(0f, 0f, -0.20f);
            Tri(nose, crown, right);
            Tri(nose, left, crown);
            Tri(nose, right, chin);
            Tri(nose, chin, left);
            Tri(rump, right, crown);
            Tri(rump, crown, left);
            Tri(rump, chin, right);
            Tri(rump, left, chin);

            // Head and beak: a small wedge ahead of the nose.
            var head = new Vector3(0f, 0.035f, 0.30f);
            var beak = new Vector3(0f, 0.02f, 0.44f);
            Tri(head, beak, nose + new Vector3(0.02f, 0.01f, 0f));
            Tri(head, nose + new Vector3(-0.02f, 0.01f, 0f), beak);

            // Flared tail fan.
            var tailLeft = new Vector3(-0.13f, 0f, -0.42f);
            var tailRight = new Vector3(0.13f, 0f, -0.42f);
            var tailCentre = new Vector3(0f, 0.005f, -0.36f);
            Tri(rump, tailLeft, tailCentre);
            Tri(rump, tailCentre, tailRight);
            Tri(tailCentre, tailLeft, tailRight + new Vector3(0f, 0.001f, 0f));

            // Wings: inner arm panel + swept outer primaries panel per side, cambered upward.
            for (int side = -1; side <= 1; side += 2)
            {
                var shoulderFront = new Vector3(side * 0.04f, 0.02f, 0.10f);
                var shoulderBack = new Vector3(side * 0.04f, 0.01f, -0.06f);
                var elbowFront = new Vector3(side * 0.30f, 0.075f, 0.02f);
                var elbowBack = new Vector3(side * 0.28f, 0.055f, -0.20f);
                var tipFront = new Vector3(side * 0.62f, 0.15f, -0.10f);
                var tipBack = new Vector3(side * 0.50f, 0.10f, -0.28f);
                // Two quads per side, wound consistently for each side's facing.
                int baseIndex = vertices.Count;
                vertices.Add(shoulderFront);
                vertices.Add(elbowFront);
                vertices.Add(elbowBack);
                vertices.Add(shoulderBack);
                vertices.Add(tipFront);
                vertices.Add(tipBack);
                int[] quads = side > 0
                    ? new[] { 0, 1, 2, 0, 2, 3, 1, 4, 5, 1, 5, 2 }
                    : new[] { 0, 2, 1, 0, 3, 2, 1, 5, 4, 1, 2, 5 };
                for (int i = 0; i < quads.Length; i++) triangles.Add(baseIndex + quads[i]);
            }

            mesh.vertices = vertices.ToArray();
            mesh.triangles = triangles.ToArray();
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

        /// <summary>
        /// Phase I4: 0..1 of the flock that stays airborne. In a storm the rest are under the canopy, which is
        /// both the honest behaviour and the cheapest frame-rate win in the game.
        /// </summary>
        public float activityScale = 1f;

        /// <summary>Phase I4: 0..1 firefly presence — they only fly on a calm, warm, dry night.</summary>
        public float fireflyScale = 1f;

        /// <summary>True when a bird at <paramref name="index"/> is still out in this weather (stable, no alloc).</summary>
        public bool IsAirborne(int index) =>
            activityScale >= 0.999f || StableHash.CandidateSeed(0x57494C44UL, index) % 1000UL <
            (ulong)Mathf.RoundToInt(Mathf.Clamp01(activityScale) * 1000f);

        /// <summary>Sounds the horn at the flock: perched birds inside <see cref="WildlifeFlock.HornStartleMeters"/> lift.</summary>
        public void StartleByHorn() => _hornRequested = true;

        /// <summary>
        /// I3.1: the heading a bird is *travelling*, not the direction the camera happens to be in.
        /// A circling bird orbits, so its forward is the tangent of the orbit — d/dt of (cos θ, sin θ) — which
        /// flips with the sign of <see cref="WildlifeInstance.AngularSpeed"/>; a perched bird simply faces out.
        /// </summary>
        bool FireflyVisible(int index) =>
            fireflyScale >= 0.999f ||
            StableHash.CandidateSeed(0x464C5921UL, index) % 1000UL < (ulong)Mathf.RoundToInt(
                Mathf.Clamp01(fireflyScale) * 1000f);

        static Quaternion FlightYaw(in WildlifeInstance instance)
        {
            float direction = instance.AngularSpeed < 0f ? -1f : 1f;
            var forward = instance.Perched
                ? new Vector3(Mathf.Cos(instance.Angle), 0f, Mathf.Sin(instance.Angle))
                : new Vector3(-Mathf.Sin(instance.Angle), 0f, Mathf.Cos(instance.Angle)) * direction;
            if (forward.sqrMagnitude < 0.001f) forward = Vector3.forward;
            return Quaternion.LookRotation(forward.normalized, Vector3.up);
        }

        /// <summary>
        /// I3.1: roll into the turn. 12° in a wide thermal, up to 24° in a tight one; perched birds sit level.
        /// This is the cheapest cue that a silhouette is flying rather than pasted on the sky.
        /// </summary>
        static float FlightBank(in WildlifeInstance instance)
        {
            if (instance.Perched) return 0f;
            // Coordinated turn: the bird banks by the turn rate (AngularSpeed, rad/s) times its tangential speed
            // (|ω|·R), through the gravity relation in WildlifeLifelikeRules.BankDegFor. The sign is kept from the
            // earlier fallback so the wing-roll direction does not change.
            float tangentialSpeed = Mathf.Abs(instance.AngularSpeed) * Mathf.Max(instance.RadiusMeters, 0f);
            return -WildlifeLifelikeRules.BankDegFor(instance.AngularSpeed, tangentialSpeed);
        }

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

            // Phase I5: ecosystem-climate harmony. The flock follows the weather the driver already publishes, so a
            // squall empties the sky as it arrives, and fireflies only glow on a calm, humid night.
            var climate = driver != null ? driver.ClimateNow : null;
            _flock.ApplyWeather(climate.HasValue ? climate.Value.PrecipitationIntensity01 : 0f,
                climate.HasValue ? climate.Value.WindSpeedMps : 0f);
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
                if (instance.Kind == WildlifeKind.Firefly && fireflyScale < 0.999f && !FireflyVisible(i))
                    continue;
                if (instance.Kind == WildlifeKind.Firefly)
                {
                    if (flies >= _flyChunk.Length) continue;
                    _flyChunk[flies++] = Matrix4x4.TRS(position,
                        cam != null ? Quaternion.LookRotation(position - cam.transform.position, Vector3.up) : Quaternion.identity,
                        new Vector3(0.16f, 0.16f, 1f));
                    continue;
                }
                if (WildlifeFlock.HasDeparted(instance)) continue;
                if (!IsAirborne(i)) continue;
                if (birds >= _birdChunk.Length) continue;
                // Flap is a roll of the silhouette: at phase 0 the wings are level, at 0.5 they are folded up.
                float flap = Mathf.Sin(WildlifeFlock.FlapCycle(instance, _time) * Mathf.PI * 2f) * 38f;
                float scale = 0.8f + instance.Startle * 0.2f;
                // I3.1: even this fallback batch flies along its own tangent instead of facing the camera.
                _birdChunk[birds++] = Matrix4x4.TRS(position,
                    FlightYaw(instance) * Quaternion.Euler(0f, 0f, flap + FlightBank(instance)),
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
                    if (!IsAirborne(i)) continue;
                    if ((int)WildlifeEcosystemRules.BirdSpeciesFor(_flock.Biome, i) != species) continue;
                    if (count >= _speciesChunk.Length) break;
                    var position = new Vector3(instance.X, instance.Y, instance.Z);
                    // Phase J: the wing cycle is a real flap/glide duty cycle. A bird lifting off (its startle is its
                    // climb signal) beats most of the cycle; one on a thermal beats little. The species glide bias
                    // shortens the duty further for the soaring hawk.
                    float glide = WildlifeEcosystemRules.GlideBiasFor((BirdSpecies)species);
                    // The climb signal is the bird's measured climb rate: the altitude it gained since the last frame,
                    // over the frame time, against the flock's lift speed. A bird on a thermal barely climbs and beats
                    // little; one lifting off climbs fast and beats most of the cycle.
                    float climb = ClimbFraction(i, instance.Y);
                    float duty = WildlifeLifelikeRules.FlapDutyFor(climb, instance.Startle) * (1f - glide);

                    // I3.1: face where the bird is actually going. A circling bird's forward is the tangent of
                    // its orbit (d/dt of (cos, sin)), not the camera — and it banks into the turn, which is the
                    // single cheapest thing that makes a bird read as flying rather than as a decal.
                    var yaw = FlightYaw(instance);
                    float bank = FlightBank(instance);
                    // A perched bird tucks its wings; a startled one pitches nose-up as it climbs.
                    float pitch = instance.Perched ? 0f : -16f * instance.Startle;
                    float scale = WildlifeEcosystemRules.ScaleFor((BirdSpecies)species) *
                                  (instance.Perched ? 0.8f : 0.85f + instance.Startle * 0.2f);
                    float wingRoll = instance.Perched
                        ? 6f
                        : WildlifeLifelikeRules.WingAngleDeg(WildlifeFlock.FlapCycle(instance, _time), duty);
                    _speciesChunk[count++] = Matrix4x4.TRS(position,
                        yaw * Quaternion.Euler(pitch, 0f, bank + wingRoll),
                        new Vector3(scale, scale, instance.Perched ? scale * 0.7f : scale));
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

using System;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H1, part C: floating atmospheric matter — pollen, fireflies, canyon grit, highland flakes and city
    /// haze — drawn as one instanced batch.
    ///
    /// The budget, the wrap box and the "which biome gets what" decision all live in
    /// <see cref="AtmosphereMoteRules"/> so they can be asserted without a renderer; this component only owns the
    /// pool. The pool is allocated once (at most <see cref="AtmosphereMoteRules.PoolCapacity"/> entries) and every
    /// mote is recycled by wrapping it inside the box around the camera — nothing is ever spawned or destroyed at
    /// runtime, so <see cref="Update"/> allocates nothing.
    ///
    /// Visual only: no colliders, no raycasts, no gameplay writes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(220)]
    public sealed class AtmosphereMotesView : MonoBehaviour
    {
        [Header("References (auto-found when left empty)")]
        public VisualFidelityDriver driver;
        public WeatherStreaksView weatherView;
        public Camera cameraOverride;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        /// <summary>Capture hook: pins the field so a screenshot pair differs only by level.</summary>
        public bool freezeForCapture;
        public float frozenTimeSeconds = 12.5f;
        /// <summary>0 = follow the driver's level; otherwise force the ladder height for a single view.</summary>
        public int levelOverride;

        public MoteKind ActiveKind { get; private set; }
        public int ActiveCount { get; private set; }
        public int LiveCount { get; private set; }
        public string LastNote { get; private set; } = "motes idle";

        struct Mote
        {
            public Vector3 Position;
            public float Phase;
            public float Size;
            public float Life;
        }

        Mote[] _motes = Array.Empty<Mote>();
        Matrix4x4[] _chunk = new Matrix4x4[AtmosphereMoteRules.MaxPoolCapacity];
        Material _material;
        Mesh _mesh;
        MoteProfile _profile;
        float _time;
        float _clock;
        float _reevaluateIn = 1f;
        int _level = AtmosphereMoteRules.MinimumLevel;

        void Awake()
        {
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (weatherView == null) weatherView = FindFirstObjectByType<WeatherStreaksView>();
            if (cameraOverride == null && driver != null) cameraOverride = driver.Camera;
            _mesh = VisualMeshFactory.UnitQuad();
            BuildMaterial();
        }

        void BuildMaterial()
        {
            var shader = Shader.Find("Universal Render Pipeline/Unlit");
            if (shader == null) return;
            _material = new Material(shader) { name = "WayfinderAtmosphereMotes" };
            // Graphics.DrawMeshInstanced throws every frame on a material without instancing (KI-060 class).
            _material.enableInstancing = true;
            _material.SetFloat("_Surface", 1f);
            _material.SetFloat("_Blend", 0f);
            _material.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _material.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _material.SetFloat("_ZWrite", 0f);
            _material.SetFloat("_Cull", 0f);
            _material.SetOverrideTag("RenderType", "Transparent");
            _material.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            _level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            var camera = cameraOverride != null ? cameraOverride : Camera.main;
            var biome = ResolveBiome(camera);
            var weather = ResolveWeather();
            // The sun's actual elevation decides fireflies vs pollen, so read the dome when it is live and fall
            // back to the same default time of day the sky view starts at.
            var sky = driver != null ? driver.CurrentSky : null;
            float elevation = sky != null ? sky.SunElevationDeg : AtmosphericSkyRules.SunElevationDeg(0.42f);
            _profile = AtmosphereMoteRules.For(biome, weather, elevation);
            ActiveKind = _profile.Kind;
            // Phase H4: the LEVEL decides whether motes exist at all, the biome decides the look, and the
            // platform budget caps how many of them the machine draws.
            ActiveCount = Math.Min(AtmosphereMoteRules.CountFor(_profile, _level, activeTier),
                PlatformRealismProfile.MoteCap(_level));
            EnsurePool(ActiveCount);
            ApplyTint();
            LastNote = ActiveCount == 0
                ? "motes off (" + _profile.Kind + " @ LEVEL " + _level + ", " + activeTier + ")"
                : "motes " + _profile.Kind + " x" + ActiveCount;
        }

        void ApplyTint()
        {
            if (_material == null) return;
            var tint = _profile.Tint;
            _material.SetColor("_BaseColor", new Color(tint.R, tint.G, tint.B, _profile.Glow > 0f ? 0.9f : 0.55f));
        }

        /// <summary>
        /// Seeds (or re-seeds) the pool. Positions come from <see cref="AtmosphereMoteRules.Hash01"/>, so the same
        /// index always starts in the same place: the field is reproducible across sessions and captures.
        /// </summary>
        void EnsurePool(int count)
        {
            if (count <= _motes.Length && count == ActiveCount) return;
            _motes = count <= 0 ? Array.Empty<Mote>() : new Mote[count];
            var camera = cameraOverride != null ? cameraOverride : Camera.main;
            var origin = camera != null ? camera.transform.position : transform.position;
            for (int i = 0; i < _motes.Length; i++)
            {
                _motes[i] = new Mote
                {
                    Position = new Vector3(
                        origin.x + (AtmosphereMoteRules.Hash01(i, 0) - 0.5f) * AtmosphereMoteRules.BoxHalfExtentMeters * 2f,
                        origin.y + AtmosphereMoteRules.Hash01(i, 1) * AtmosphereMoteRules.BoxHalfExtentMeters,
                        origin.z + (AtmosphereMoteRules.Hash01(i, 2) - 0.5f) * AtmosphereMoteRules.BoxHalfExtentMeters * 2f),
                    Phase = AtmosphereMoteRules.Hash01(i, 3) * 6.2831853f,
                    Size = _profile.SizeMeters * (0.7f + 0.6f * AtmosphereMoteRules.Hash01(i, 4)),
                    Life = 0.8f + 0.4f * AtmosphereMoteRules.Hash01(i, 5)
                };
            }
        }

        WorldBiome ResolveBiome(Camera camera)
        {
            var origin = camera != null ? camera.transform.position : transform.position;
            return WorldHydrology.NearestBiome(origin.x, origin.z);
        }

        WeatherState ResolveWeather()
        {
            if (weatherView != null && weatherView.isActiveAndEnabled)
                return AtmosphericSkyRules.FromWeatherMode(weatherView.ActiveMode);
            return WeatherState.Clear;
        }

        void Update()
        {
            if (ActiveCount == 0 || _motes.Length == 0) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!freezeForCapture) _time += dt;
            _clock = freezeForCapture ? frozenTimeSeconds : _time;

            var camera = cameraOverride != null ? cameraOverride : Camera.main;
            if (camera == null) return;
            var origin = camera.transform.position;

            // Dusk does not stop the frame to tell us it arrived: re-check the profile once a second so the
            // fireflies appear (and the pollen goes) within a second of the sun crossing the horizon.
            _reevaluateIn -= dt;
            if (_reevaluateIn <= 0f)
            {
                _reevaluateIn = 1f;
                ReconsiderProfile(origin);
            }

            float drift = _profile.DriftMetersPerSecond;
            float rise = _profile.RiseMetersPerSecond;

            for (int i = 0; i < _motes.Length; i++)
            {
                var mote = _motes[i];
                float wander = Mathf.Sin(_clock * 0.7f + mote.Phase) * 0.35f;
                float wanderZ = Mathf.Cos(_clock * 0.53f + mote.Phase * 1.7f) * 0.35f;
                mote.Position.x += (drift + wander) * dt;
                mote.Position.y += (rise + Mathf.Sin(_clock * 0.9f + mote.Phase) * 0.08f) * dt;
                mote.Position.z += (drift * 0.6f + wanderZ) * dt;

                // Wrap in place: the mote that leaves one face re-enters the opposite one, so the field is
                // both seamless and stateless (no respawns, no randomization).
                AtmosphereMoteRules.Wrap(ref mote.Position.x, ref mote.Position.y, ref mote.Position.z,
                    origin.x, origin.y + AtmosphereMoteRules.BoxHalfExtentMeters * 0.5f, origin.z);
                _motes[i] = mote;
            }
        }

        /// <summary>
        /// Cheap once-a-second check: if the moment's profile changed kind (day to dusk, clear to rain) the pool is
        /// rebuilt from the same deterministic seed, so the switch is a fade of kind rather than a random reshuffle.
        /// </summary>
        void ReconsiderProfile(Vector3 origin)
        {
            var next = AtmosphereMoteRules.For(WorldHydrology.NearestBiome(origin.x, origin.z), ResolveWeather(),
                driver != null && driver.CurrentSky != null
                    ? driver.CurrentSky.SunElevationDeg
                    : AtmosphericSkyRules.SunElevationDeg(0.42f));
            if (next.Kind == ActiveKind && Math.Abs(next.CapacityFraction - _profile.CapacityFraction) < 0.001f) return;
            _profile = next;
            ActiveKind = next.Kind;
            ActiveCount = AtmosphereMoteRules.CountFor(next, _level, tier);
            EnsurePool(ActiveCount);
            ApplyTint();
            LastNote = ActiveCount == 0
                ? "motes off (" + next.Kind + " @ LEVEL " + _level + ", " + tier + ")"
                : "motes " + next.Kind + " x" + ActiveCount;
        }

        /// <summary>Draws the pool (called by the driver in LateUpdate, like the weather and spray fields).</summary>
        public void Draw(Camera camera)
        {
            if (ActiveCount == 0 || _material == null || _mesh == null) return;
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            if (cam == null) return;
            if (!_material.enableInstancing)
            {
                LastNote = "motes material lost instancing";
                return;
            }

            var cameraPosition = cam.transform.position;
            int count = 0;
            for (int i = 0; i < _motes.Length && count < _chunk.Length; i++)
            {
                var mote = _motes[i];
                var toCamera = mote.Position - cameraPosition;
                float distance = toCamera.magnitude;
                if (distance < AtmosphereMoteRules.NearFadeMeters) continue;   // never in the player's face
                float fade = Mathf.Clamp01(distance / (AtmosphereMoteRules.NearFadeMeters * 1.5f));
                float scale = mote.Size * mote.Life * fade;
                var rotation = Quaternion.LookRotation(toCamera / Mathf.Max(0.0001f, distance), Vector3.up);
                _chunk[count++] = Matrix4x4.TRS(mote.Position, rotation, new Vector3(scale, scale, 1f));
            }

            LiveCount = count;
            if (count == 0) return;
            Graphics.DrawMeshInstanced(_mesh, 0, _material, _chunk, count,
                null, ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
            _material = null;
            _motes = Array.Empty<Mote>();
        }
    }
}

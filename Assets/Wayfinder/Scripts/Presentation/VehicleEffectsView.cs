using System;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H2, part B: the engine half of the reactive lamps and the load-driven exhaust plume (LEVEL 4+).
    ///
    /// <see cref="VehicleEffectsRules"/> decides *what* every lamp is doing and how hard the exhaust is breathing;
    /// this view only applies it:
    /// <list type="bullet">
    /// <item>emissive lamp quads are tinted through a <see cref="MaterialPropertyBlock"/> — the shared material is
    /// never written, so nothing leaks between rigs and no material is instanced per frame (Phase B3 rule);</item>
    /// <item>headlight <see cref="Light"/> components follow the rules' on/off decision, while the ladder still
    /// decides whether lamps exist at all (<see cref="VehicleLightRig.SetActive"/>);</item>
    /// <item>exhaust is a fixed pool of <see cref="VehicleEffectsRules.ExhaustPoolCapacity"/> puffs drawn in one
    /// instanced batch — nothing is allocated after <see cref="EnsurePool"/>.</item>
    /// </list>
    /// Visual only: no colliders, no forces, no gameplay writes.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(160)]
    public sealed class VehicleEffectsView : MonoBehaviour
    {
        public const string ShaderName = "Universal Render Pipeline/Unlit";

        [Header("References (auto-found when left empty)")]
        public VehicleController controller;
        public VehicleLightRig lightRig;
        /// <summary>The most opaque an exhaust puff may be (BUG 4: a 0.65-alpha puff read as black smoke).</summary>
        public const float MaxPuffAlpha = 0.15f;
        /// <summary>The largest a puff is ever drawn, in metres.</summary>
        public const float MaxPuffScaleMeters = 0.30f;
        public VisualFidelityDriver driver;
        public Camera cameraOverride;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public int levelOverride;
        public bool freezeForCapture;
        /// <summary>0 = derive dusk/night from the sky when a driver exists, otherwise from this flag.</summary>
        public bool nightOverride;
        public bool manualHeadlights;
        public bool hazardsEnabled = true;

        public VehicleLampState Lamps { get; private set; }
        public ExhaustPlumeState Plume { get; private set; }
        public int Level { get; private set; }
        public bool Active => Level >= VehicleEffectsRules.MinimumLevel;
        public int LivePuffs { get; private set; }
        public string LastNote { get; private set; } = "effects idle";

        struct Puff
        {
            public Vector3 Position;
            public Vector3 Velocity;
            public float Age;
            public float Life;
            public float Size;
            public bool Alive;
        }

        Puff[] _puffs = Array.Empty<Puff>();
        Matrix4x4[] _chunk = new Matrix4x4[VehicleEffectsRules.MaxExhaustPoolCapacity];
        Material _exhaustMaterial;
        Mesh _mesh;
        MaterialPropertyBlock _lampBlock;
        MaterialPropertyBlock _exhaustBlock;
        float _emitAccumulator;
        float _time;
        int _poolSize;

        static readonly int BaseColorId = Shader.PropertyToID("_BaseColor");

        void Awake()
        {
            if (controller == null) controller = GetComponent<VehicleController>();
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (lightRig == null) lightRig = GetComponent<VehicleLightRig>();
            if (cameraOverride == null && driver != null) cameraOverride = driver.Camera;
            _mesh = VisualMeshFactory.UnitQuad();
            BuildMaterial();
        }

        void BuildMaterial()
        {
            var shader = Shader.Find(ShaderName);
            if (shader == null) return;
            _exhaustMaterial = new Material(shader) { name = "WayfinderExhaust" };
            // DrawMeshInstanced throws every frame without instancing (KI-060 class).
            _exhaustMaterial.enableInstancing = true;
            _exhaustMaterial.SetFloat("_Surface", 1f);
            _exhaustMaterial.SetFloat("_Blend", 0f);
            _exhaustMaterial.SetFloat("_SrcBlend", (float)BlendMode.SrcAlpha);
            _exhaustMaterial.SetFloat("_DstBlend", (float)BlendMode.OneMinusSrcAlpha);
            _exhaustMaterial.SetFloat("_ZWrite", 0f);
            _exhaustMaterial.SetFloat("_Cull", 0f);
            _exhaustMaterial.SetOverrideTag("RenderType", "Transparent");
            _exhaustMaterial.renderQueue = (int)RenderQueue.Transparent;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            Level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            if (activeTier == VisualFidelityTier.BatteryLow) Level = Mathf.Min(Level, VehicleEffectsRules.MinimumLevel - 1);
            if (!Active)
            {
                ClearPuffs();
                RestoreLamps();
                LastNote = "effects off @ LEVEL " + Level;
                return;
            }
            LastNote = "effects @ LEVEL " + Level + " (" + activeTier + ", plume " +
                       Math.Min(PlatformRealismProfile.ExhaustCap(Level), VehicleEffectsRules.MaxExhaustPoolCapacity) + ")";
        }

        void RestoreLamps()
        {
            if (lightRig == null) return;
            var lights = lightRig.Headlights;
            if (lights == null) return;
            for (int i = 0; i < lights.Length; i++)
                if (lights[i] != null) lights[i].enabled = lightRig.lightsActive;
        }

        void EnsurePool(int size)
        {
            if (size <= 0)
            {
                _poolSize = 0;
                return;
            }
            if (_poolSize == size && _puffs.Length == size) return;
            _poolSize = size;
            _puffs = new Puff[size];
            _emitAccumulator = 0f;
        }

        void ClearPuffs()
        {
            for (int i = 0; i < _puffs.Length; i++) _puffs[i].Alive = false;
            LivePuffs = 0;
        }

        void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f) return;
            if (!freezeForCapture) _time += dt;

            var lampInput = BuildLampInput();
            var lamps = VehicleEffectsRules.Lamps(lampInput);
            if (!hazardsEnabled) lamps.Hazard = 0f;
            Lamps = lamps;
            ApplyLamps(lamps);

            var plumeInput = BuildExhaustInput();
            Plume = VehicleEffectsRules.Exhaust(plumeInput);
            // Phase H4: the plume is capped at the platform's puff budget (32 on a phone, 64 on a desktop).
            EnsurePool(Math.Min(PlatformRealismProfile.ExhaustCap(Level),
                VehicleEffectsRules.MaxExhaustPoolCapacity));
            EmitExhaust(Plume, dt);
            Integrate(dt);
        }

        VehicleLampInput BuildLampInput()
        {
            var sky = driver != null ? driver.CurrentSky : null;
            bool night = nightOverride || (sky != null && sky.IsNight);
            bool storm = sky != null && (sky.Weather == WeatherState.Storm || sky.Weather == WeatherState.Rain);
            var input = new VehicleLampInput
            {
                TimeSeconds = _time,
                DuskOrNight = night,
                Storm = storm,
                ManualHeadlights = manualHeadlights,
                EngineOn = controller == null || controller.EngineOn,
                EngineCondition = controller != null ? controller.EngineCondition01 : 1f,
                WinchTension = controller != null ? controller.WinchTension01 : 0f,
                Reversing = controller != null && controller.ForwardSpeedKph < -1f,
                Braking = controller != null && controller.LastBrake > 0.05f
            };
            return input;
        }

        ExhaustInput BuildExhaustInput()
        {
            float throttle = controller != null ? controller.LastThrottle : 0f;
            float speed = controller != null ? Mathf.Abs(controller.SpeedKph) : 0f;
            var sky = driver != null ? driver.CurrentSky : null;
            bool cold = sky != null && (sky.Weather == WeatherState.Snow || sky.Biome == World.WorldBiome.Highlands);
            // Phase I5: the living climate knows the air temperature, so condensation follows it exactly instead
            // of switching on at a biome boundary.
            float temperature = 0f;
            bool hasTemperature = false;
            var climate = driver != null ? driver.ClimateNow : null;
            if (climate.HasValue)
            {
                temperature = climate.Value.TemperatureCelsius;
                hasTemperature = true;
                cold = VehicleEffectsRules.IsCondensing(temperature, true, cold);
            }
            return new ExhaustInput
            {
                Throttle = throttle,
                Rpm01 = Mathf.Clamp01(throttle * 0.85f + speed / 120f),
                EngineCondition = controller != null ? controller.EngineCondition01 : 1f,
                SpeedKph = speed,
                EngineOn = controller == null || controller.EngineOn,
                ColdClimate = cold,
                TemperatureCelsius = temperature,
                HasTemperature = hasTemperature,
                TimeSeconds = _time
            };
        }

        /// <summary>
        /// Writes the lamp state through a property block on the rig's emissive quads. The block is reused, so a
        /// frame allocates nothing and no material asset is touched.
        /// </summary>
        void ApplyLamps(VehicleLampState lamps)
        {
            if (lightRig != null)
            {
                var lights = lightRig.Headlights;
                if (lights != null)
                {
                    for (int i = 0; i < lights.Length; i++)
                        if (lights[i] != null) lights[i].enabled = lamps.HeadlightsOn && lightRig.lightsActive;
                }
            }

            var quads = lightRig != null ? lightRig.EmissiveQuads : null;
            if (quads == null || quads.Length == 0) return;
            if (_lampBlock == null) _lampBlock = new MaterialPropertyBlock();

            // One tint for the quad batch, chosen by the brightest lamp that is currently on: a brake light must
            // never be out-shouted by a dim tail glow.
            Color colour = new Color(0.10f, 0.012f, 0.010f, 1f) * lamps.TailGlow;
            if (lamps.Hazard > 0.5f) colour = new Color(1.00f, 0.55f, 0.08f, 1f);
            if (lamps.Reverse > 0.5f) colour = new Color(0.94f, 0.97f, 1.00f, 1f);
            if (lamps.Brake > 0.5f) colour = new Color(0.95f, 0.10f, 0.06f, 1f);
            colour.a = VehicleLightRig.MaxQuadAlpha;
            _lampBlock.SetColor(BaseColorId, colour);
            // BUG 4: a lamp that is dark is *hidden*, not tinted black. Two black squares on the tailgate were an
            // opaque quad with a near-black tint; the headlight pair is index 0/1, the tail pair 2/3.
            bool lit = Mathf.Max(colour.r, Mathf.Max(colour.g, colour.b)) > 0.02f;
            for (int i = 0; i < quads.Length; i++)
            {
                if (quads[i] == null) continue;
                quads[i].SetPropertyBlock(_lampBlock);
                lightRig.SetQuadLit(i, lit);
            }
        }

        void EmitExhaust(ExhaustPlumeState plume, float dt)
        {
            if (!plume.Emitting || _poolSize == 0) return;
            _emitAccumulator += plume.Rate * dt;
            int emits = Mathf.FloorToInt(_emitAccumulator);
            if (emits <= 0) return;
            _emitAccumulator -= emits;
            emits = Mathf.Min(emits, 4);   // never more than four per frame: a stall cannot spawn the pool at once
            var origin = ExhaustOrigin();
            var back = -transform.forward;
            for (int e = 0; e < emits; e++)
            {
                int slot = -1;
                for (int i = 0; i < _puffs.Length; i++)
                {
                    if (_puffs[i].Alive) continue;
                    slot = i;
                    break;
                }
                if (slot < 0) return;   // pool full: drop the excess, never grow
                _puffs[slot] = new Puff
                {
                    Alive = true,
                    Age = 0f,
                    Life = plume.LifetimeSeconds * (0.8f + 0.4f * AtmosphereMoteRules.Hash01(slot + e * 31, 6)),
                    Size = 0.22f + 0.16f * AtmosphereMoteRules.Hash01(slot + e * 31, 7),
                    Position = origin,
                    Velocity = back * (1.1f + 0.7f * AtmosphereMoteRules.Hash01(slot + e * 31, 8))
                               + Vector3.up * (0.35f + 0.25f * AtmosphereMoteRules.Hash01(slot + e * 31, 9))
                };
            }
        }

        Vector3 ExhaustOrigin() => transform.position - transform.forward * 1.85f + transform.up * 0.42f;

        void Integrate(float dt)
        {
            int live = 0;
            for (int i = 0; i < _puffs.Length; i++)
            {
                if (!_puffs[i].Alive) continue;
                _puffs[i].Age += dt;
                if (_puffs[i].Age >= _puffs[i].Life)
                {
                    _puffs[i].Alive = false;
                    continue;
                }
                // Puffs are hot: they decelerate hard, spread and rise (buoyancy beats gravity here).
                _puffs[i].Velocity *= Mathf.Clamp01(1f - dt * 2.6f);
                _puffs[i].Velocity += Vector3.up * (0.55f * dt);
                _puffs[i].Position += _puffs[i].Velocity * dt;
                live++;
            }
            LivePuffs = live;
        }

        /// <summary>Draws the plume (called by the driver in LateUpdate, next to spray and motes).</summary>
        public void Draw(Camera camera)
        {
            if (!Active || LivePuffs == 0 || _exhaustMaterial == null || _mesh == null) return;
            if (!_exhaustMaterial.enableInstancing)
            {
                LastNote = "exhaust material lost instancing";
                return;
            }
            var cam = camera != null ? camera : (cameraOverride != null ? cameraOverride : Camera.main);
            int count = 0;
            for (int i = 0; i < _puffs.Length && count < _chunk.Length; i++)
            {
                if (!_puffs[i].Alive) continue;
                float t = Mathf.Clamp01(_puffs[i].Age / Mathf.Max(0.01f, _puffs[i].Life));
                // BUG 4: a puff is a wisp of warm air, not a smoke bomb. The drawn size is capped at
                // MaxPuffScaleMeters so the plume can never be the grey cloud that hid the truck on the phone.
                float scale = Mathf.Min(_puffs[i].Size * (1f + t * 2.4f), MaxPuffScaleMeters);
                Vector3 position = _puffs[i].Position;
                Quaternion rotation = cam != null
                    ? Quaternion.LookRotation(position - cam.transform.position, Vector3.up)
                    : Quaternion.identity;
                _chunk[count++] = Matrix4x4.TRS(position, rotation, new Vector3(scale, scale, 1f));
            }
            if (count == 0) return;

            if (_exhaustBlock == null) _exhaustBlock = new MaterialPropertyBlock();
            var tint = Plume.Tint;
            // Puffs fade as they age; one block covers the batch, so the average of the live set is the honest
            // number to publish (per-instance colour would need a custom instanced shader for a marginal gain).
            _exhaustBlock.SetColor(BaseColorId,
                new Color(tint.R, tint.G, tint.B, Mathf.Min(Plume.Opacity * 0.65f, MaxPuffAlpha)));
            Graphics.DrawMeshInstanced(_mesh, 0, _exhaustMaterial, _chunk, count, _exhaustBlock,
                ShadowCastingMode.Off, false, gameObject.layer, cam);
        }

        void OnDestroy()
        {
            if (_exhaustMaterial != null) Destroy(_exhaustMaterial);
            _exhaustMaterial = null;
            _puffs = Array.Empty<Puff>();
        }
    }
}

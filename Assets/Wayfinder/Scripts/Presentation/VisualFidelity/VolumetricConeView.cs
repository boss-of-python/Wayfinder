using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// LEVEL 7 light cones for Wayfinder's mobile path: registered lamp and
    /// headlight emitters drawn as additive soft cones (see
    /// <c>Assets/Wayfinder/Shaders/SoftCone.shader</c>). The sheet's
    /// 24–32-step half-resolution ray march is the reference profile
    /// (<see cref="VisualFidelityProfile.VolumetricSteps"/>); the marching
    /// pass itself is tracked in KI-053 because it cannot be verified
    /// without the Unity editor/device frame timings (KI-050). Draws nothing
    /// unless the fidelity driver has LEVEL 7 active (or no driver is present
    /// and <see cref="forceActiveForStandaloneUse"/> is set).
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VolumetricConeView : MonoBehaviour
    {
        public const string ShaderName = "Wayfinder/SoftCone";

        struct Emitter
        {
            public Vector3 Origin;
            public Vector3 Direction;
            public float Length;
            public float Radius;
            public float Intensity;
        }

        readonly List<Emitter> _emitters = new List<Emitter>();
        readonly Matrix4x4[] _matrices = new Matrix4x4[64];
        readonly Vector4[] _instanceColors = new Vector4[64];
        readonly float[] _instanceIntensities = new float[64];
        // Created on first use, NOT as a field initializer: Unity forbids
        // CreateImpl (Material/Mesh/MaterialPropertyBlock…) from a MonoBehaviour
        // constructor, and Unity logs "CreateImpl is not allowed to be called
        // from a MonoBehaviour constructor" then leaves the field null, which
        // NullReferenceExceptions every frame at LEVEL 7. Caught by the cloud
        // build of PR #44 (Tools/Build/monobehaviour_lifecycle_check.py).
        MaterialPropertyBlock _properties;
        Material _material;
        bool _warnedMissingShader;
        bool _warnedMissingInstancing;

        /// <summary>Set by VisualFidelityDriver. When no driver exists in the
        /// scene this view stays dormant unless forced (avoids stray cones).</summary>
        public bool levelActive;
        public bool forceActiveForStandaloneUse;
        /// <summary>
        /// Sun elevation in degrees, published by the driver every frame from the sky. A light cone is a
        /// night-time effect: with the sun up it is invisible in reality, and on the phone it was two opaque
        /// white blobs hovering over the truck (BUG 4). The default is noon, so a scene that forgets to publish
        /// the sky draws no cones rather than the wrong ones.
        /// </summary>
        public float sunElevationDegrees = 90f;
        /// <summary>
        /// Phase I5: how much the air the beam travels through scatters it. 1 = the authored LEVEL 7 look; a
        /// downpour or a misty night raises it (VehicleEffectsRules.BeamScatterGain), which is the difference
        /// between a cone you can see in the rain and one you cannot. Set by VisualFidelityDriver.
        /// </summary>
        public float scatterGain = 1f;

        public int EmitterCount => _emitters.Count;
        /// <summary>How many cones were actually drawn by the last <see cref="RenderImmediate"/>.</summary>
        public int DrawnCount { get; private set; }
        /// <summary>Why the last draw was skipped, for the device log and the guard tests.</summary>
        public string LastSkipReason { get; private set; } = "not drawn yet";

        public void SetLevelActive(bool active) => levelActive = active;

        /// <summary>True when this platform may draw a cone at all (see <see cref="ShaderPolicy.ConeAllowed"/>).</summary>
        public bool ConeAllowedNow =>
            ShaderPolicy.ConeAllowed(Application.platform == RuntimePlatform.Android, SoftConeUsable(),
                sunElevationDegrees);

        /// <summary>True when the authored soft-cone shader compiled for this device.</summary>
        static bool SoftConeUsable()
        {
            var shader = Shader.Find(ShaderName);
            return ShaderGuard.IsUsable(shader);
        }

        public void RegisterEmitter(Vector3 origin, Vector3 direction, float length, float radius, float intensity = 1f)
        {
            if (direction.sqrMagnitude < 0.0001f || length <= 0f || radius <= 0f) return;
            _emitters.Add(new Emitter
            {
                Origin = origin,
                Direction = direction.normalized,
                Length = length,
                Radius = radius,
                Intensity = Mathf.Max(0f, intensity),
            });
        }

        public void ClearEmitters() => _emitters.Clear();

        /// <summary>Registers cones at the plan's lit lamp heads nearest the focus:
        /// each beam points from the lamp toward the road centreline, tilted down,
        /// so beams rake across the street the way real lamp spill does.</summary>
        public void RegisterLampHeads(ProceduralInstancePlan plan, Vector3 focus, int maxCount = 12)
        {
            ClearEmitters();
            if (plan == null) return;
            var parms = plan.Params;
            var heads = new List<InstancePlacement>();
            var lamps = plan.OfPart(InstancePart.LampHead);
            lamps.Sort((a, b) => a.DistanceTo(focus.x, focus.z).CompareTo(b.DistanceTo(focus.x, focus.z)));
            float dx = parms.EndX - parms.OriginX;
            float dz = parms.EndZ - parms.OriginZ;
            float lenSq = dx * dx + dz * dz;
            for (int i = 0; i < lamps.Count && heads.Count < maxCount; i++)
            {
                var lamp = lamps[i];
                heads.Add(lamp);
                float relX = lamp.X - parms.OriginX;
                float relZ = lamp.Z - parms.OriginZ;
                float t = lenSq > 0f ? Mathf.Clamp01((relX * dx + relZ * dz) / lenSq) : 0f;
                var roadPoint = new Vector3(parms.OriginX + dx * t, lamp.Y, parms.OriginZ + dz * t);
                var origin = new Vector3(lamp.X, lamp.Y, lamp.Z);
                var dir = (roadPoint - origin);
                dir.y = -lamp.Y * 0.35f; // spill reaches the ground a few metres out
                RegisterEmitter(origin, dir, 14f, 3.5f, 0.8f);
            }
        }

        Material ConeMaterial()
        {
            if (_material != null) return _material;
            var shader = Shader.Find(ShaderName);
            // BUG 4: there is no fallback. A stock URP/Lit cone is opaque, unlit geometry — the "two big opaque
            // white cones with black squares" the phone photographed. A missing or unsupported SoftCone shader
            // means no cones at all, which is the intended look by day anyway.
            if (!ShaderGuard.IsUsable(shader))
            {
                if (!_warnedMissingShader)
                {
                    _warnedMissingShader = true;
                    Debug.LogWarning("[Wayfinder] Volumetric cone shader '" + ShaderName +
                                     "' is missing or unsupported on this device; LEVEL 7 cones are skipped " +
                                     "(no opaque stand-in is drawn).");
                }
                return null;
            }
            _material = new Material(shader) { name = "WayfinderSoftConeMat" };
            _material.SetColor("_Color", new Color(1f, 0.78f, 0.48f, 1f));
            _material.SetFloat("_Intensity", 0.55f);
            _material.enableInstancing = true;
            return _material;
        }

        void LateUpdate()
        {
            RenderImmediate(Camera.main);
        }

        public void RenderImmediate(Camera camera)
        {
            DrawnCount = 0;
            if (!levelActive && !forceActiveForStandaloneUse)
            {
                LastSkipReason = "LEVEL 7 inactive";
                return;
            }
            if (_emitters.Count == 0)
            {
                LastSkipReason = "no emitters";
                return;
            }
            if (!ConeAllowedNow)
            {
                // Daylight, or an Android device that could not compile the soft cone: draw nothing at all.
                LastSkipReason = ShaderPolicy.IsDaylight(sunElevationDegrees)
                    ? "daylight (sun " + sunElevationDegrees.ToString("0.0") + "°)"
                    : "soft-cone shader unusable on this device";
                return;
            }
            var material = ConeMaterial();
            if (material == null)
            {
                LastSkipReason = "soft-cone shader unusable";
                return;
            }
            LastSkipReason = string.Empty;
            if (!material.enableInstancing)
            {
                if (!_warnedMissingInstancing)
                {
                    _warnedMissingInstancing = true;
                    Debug.LogError("[Wayfinder] Volumetric cone material does not support GPU instancing; cone draw was skipped.");
                }
                return;
            }

            int count = Math.Min(_emitters.Count, 64);
            for (int i = 0; i < count; i++)
            {
                var e = _emitters[i];
                var rotation = Quaternion.LookRotation(e.Direction, Vector3.up);
                _matrices[i] = Matrix4x4.TRS(e.Origin, rotation, new Vector3(e.Radius, e.Radius, e.Length));
                _instanceColors[i] = new Vector4(1f, 0.78f, 0.48f, 1f);
                _instanceIntensities[i] = e.Intensity * scatterGain;
            }
            var properties = Properties();
            properties.SetVectorArray("_Color", _instanceColors);
            properties.SetFloatArray("_Intensity", _instanceIntensities);
            Graphics.DrawMeshInstanced(VisualMeshFactory.UnitCone(), 0, material, _matrices, count,
                properties, UnityEngine.Rendering.ShadowCastingMode.Off, false, gameObject.layer, camera);
            DrawnCount = count;
        }

        /// <summary>Instance property block, allocated on first draw (never in the
        /// constructor, see the field comment).</summary>
        MaterialPropertyBlock Properties() => _properties ??= new MaterialPropertyBlock();

        void OnDestroy()
        {
            if (_material != null) Destroy(_material);
        }
    }
}

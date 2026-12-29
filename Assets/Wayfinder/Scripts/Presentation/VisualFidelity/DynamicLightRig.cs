using System;
using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 7 / LEVEL 6 real-light budget (ISS-019): keeps URP's additional-light
    /// slot count at the tier's budget (30 high / 8 balanced / 0 battery-low) by
    /// driving that many pooled point lights onto the nearest avenue lamp heads.
    ///
    /// Selection and slot assignment are engine-free and already tested
    /// (<see cref="DynamicLightSelection"/>, <see cref="DynamicLightPool"/>); this
    /// MonoBehaviour is the thin engine half. Nothing is created, destroyed or
    /// resized after <see cref="EnsurePool"/> — a light that leaves the
    /// neighbourhood is overwritten by the nearest newcomer, which arrives at
    /// weight ~0 and therefore cannot pop.
    ///
    /// It never adds or moves a collider (placement is untouched) and it is off
    /// below LEVEL 6, so LEVEL 0-5 renders exactly what it always did.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(205)]
    public sealed class DynamicLightRig : MonoBehaviour
    {
        /// <summary>Seconds between candidate rebuilds (lamps do not move).</summary>
        public const float CandidateRefreshSeconds = 0.5f;
        /// <summary>Point-light range for a lamp head (metres).</summary>
        public const float LampRangeMeters = 9f;
        /// <summary>Base intensity the selected weight is multiplied by.</summary>
        public const float LampBaseIntensity = 2.2f;

        [Header("References (auto-found when left empty)")]
        public InstancedScatterView scatterView;
        public Transform focusOverride;
        public VisualFidelityDriver driver;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        public bool lightsActive;

        public int ActiveLightCount { get; private set; }
        public int CandidateCount => _candidates.Count;
        public string LastNote { get; private set; } = "dynamic lights idle";

        readonly List<LightCandidate> _candidates = new List<LightCandidate>();
        Light[] _pool = Array.Empty<Light>();
        float _refreshTimer;
        Vector3 _lastFocus;
        bool _hasFocus;

        void Awake()
        {
            if (scatterView == null) scatterView = FindFirstObjectByType<InstancedScatterView>();
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
        }

        /// <summary>Applies the tier budget. Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            bool wanted = profile != null && profile.Has(VisualFeature.EmissiveAndBloom);
            EnsurePool(DynamicLightPool.CapacityFor(activeTier));
            SetActive(wanted);
            RebuildCandidates();
        }

        public void SetActive(bool active)
        {
            lightsActive = active && _pool.Length > 0;
            if (!lightsActive)
            {
                for (int i = 0; i < _pool.Length; i++)
                    if (_pool[i] != null) _pool[i].intensity = 0f;
                ActiveLightCount = 0;
            }
            LastNote = lightsActive
                ? string.Format(System.Globalization.CultureInfo.InvariantCulture,
                    "dynamic lights on, budget {0}", _pool.Length)
                : "dynamic lights off";
        }

        void EnsurePool(int capacity)
        {
            if (capacity <= 0)
            {
                if (_pool.Length > 0) DisableAndDropPool();
                return;
            }
            if (_pool.Length >= capacity)
            {
                // A larger budget already built: park the surplus slots at zero.
                for (int i = capacity; i < _pool.Length; i++)
                    if (_pool[i] != null) _pool[i].intensity = 0f;
                return;
            }
            var rebuilt = new Light[capacity];
            for (int i = 0; i < capacity; i++)
            {
                if (i < _pool.Length && _pool[i] != null)
                {
                    rebuilt[i] = _pool[i];
                    continue;
                }
                var go = new GameObject("WayfinderDynamicLight " + i);
                go.transform.SetParent(transform, false);
                go.layer = gameObject.layer;
                var light = go.AddComponent<Light>();
                light.type = LightType.Point;
                light.shadows = LightShadows.None;
                light.range = LampRangeMeters;
                light.intensity = 0f;
                light.enabled = false;
                rebuilt[i] = light;
            }
            _pool = rebuilt;
        }

        void DisableAndDropPool()
        {
            for (int i = 0; i < _pool.Length; i++)
            {
                if (_pool[i] == null) continue;
                _pool[i].intensity = 0f;
                _pool[i].enabled = false;
            }
            _pool = Array.Empty<Light>();
        }

        /// <summary>Lamp heads come from the deterministic avenue plan — no scene-wide
        /// light scan, so the cost is a fixed O(lamps) once every half second.</summary>
        void RebuildCandidates()
        {
            _candidates.Clear();
            if (scatterView == null || scatterView.Plan == null) return;
            var lamps = scatterView.Plan.OfPart(InstancePart.LampHead);
            for (int i = 0; i < lamps.Count; i++)
            {
                var p = lamps[i];
                if (!p.EmissiveLit) continue;
                _candidates.Add(new LightCandidate(p.X, p.Y - 0.4f, p.Z,
                    DynamicLightRules.CanonicalLampEmissive, DynamicLightRules.PaletteWarmAmber, LampRangeMeters));
            }
        }

        void Update()
        {
            if (!lightsActive) return;

            Vector3 focus = FocusPosition();
            if (!_hasFocus || Vector3.Distance(focus, _lastFocus) > 3f)
            {
                _lastFocus = focus;
                _hasFocus = true;
                _refreshTimer = Mathf.Min(_refreshTimer, 0.05f);
            }
            _refreshTimer -= Time.deltaTime;
            if (_refreshTimer <= 0f)
            {
                _refreshTimer = CandidateRefreshSeconds;
                RebuildCandidates();
            }

            Apply(focus);
        }

        Vector3 FocusPosition()
        {
            if (focusOverride != null) return focusOverride.position;
            if (driver != null && driver.vehicleBody != null) return driver.vehicleBody.position;
            return transform.position;
        }

        void Apply(Vector3 focus)
        {
            var assignments = DynamicLightPool.Assign(_candidates, focus.x, focus.z, tier);
            int count = Math.Min(assignments.Count, _pool.Length);
            for (int i = 0; i < count; i++)
            {
                var light = _pool[i];
                if (light == null) continue;
                var selected = assignments[i].Light;
                var candidate = selected.Candidate;
                float weight = DynamicLightSelection.EffectiveIntensity(selected);
                var colour = DynamicLightPool.PaletteColour(candidate.PaletteIndex);
                light.enabled = weight > 0.001f;
                light.transform.position = new Vector3(candidate.X, candidate.Y, candidate.Z);
                light.color = new Color(colour.R, colour.G, colour.B, 1f);
                light.range = DynamicLightPool.RangeFor(selected);
                light.intensity = LampBaseIntensity * weight;
            }
            for (int i = count; i < _pool.Length; i++)
                if (_pool[i] != null) _pool[i].intensity = 0f;
            ActiveLightCount = count;
        }

        void OnDisable()
        {
            SetActive(false);
        }
    }
}

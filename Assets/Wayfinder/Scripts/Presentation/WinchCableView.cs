using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The visible winch line (Phase F1): one <see cref="LineRenderer"/> from the fairlead to the
    /// anchor, sagging when slack and pulling straight under load. Geometry comes from the
    /// engine-free <see cref="WinchCableMath"/>; this class only owns the Unity objects and the
    /// colour.
    ///
    /// Hygiene: the material is a per-instance copy created here and destroyed in
    /// <see cref="OnDestroy"/> (never <c>sharedMaterial</c>), both point buffers are pre-sized once,
    /// and the renderer is switched off — not re-created — whenever the line is not attached.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class WinchCableView : MonoBehaviour
    {
        public static readonly Color SlackColor = new Color(0.52f, 0.54f, 0.56f);
        public static readonly Color TautColor = new Color(0.66f, 0.68f, 0.70f);
        public static readonly Color WarningColor = new Color(0.93f, 0.62f, 0.18f);

        [Header("References (auto-found when left empty)")]
        public VehicleController vehicle;

        [Header("Cable (blueprint §4.6)")]
        [Range(4, 16)] public int segments = WinchCableMath.DefaultSegments;

        LineRenderer _line;
        Material _material;
        CablePoint[] _cable;
        Vector3[] _points;
        bool _warned;

        public bool Visible { get; private set; }
        public int PointCount { get; private set; }

        /// <summary>Exposed so a test can prove the material copy is ours and the shader is pinned.</summary>
        public Material CableMaterial => _material;

        void Awake()
        {
            if (vehicle == null) vehicle = GetComponentInParent<VehicleController>();
            BuildLine();
        }

        void BuildLine()
        {
            var shader = Shader.Find(RuntimeShaderCatalog.UrpUnlit);
            if (shader == null) shader = Shader.Find(RuntimeShaderCatalog.SpritesDefault);
            if (shader == null)
            {
                if (!_warned)
                {
                    _warned = true;
                    Debug.LogWarning("[Wayfinder] No unlit shader for the winch cable; the line stays hidden.");
                }
                enabled = false;
                return;
            }

            _material = new Material(shader) { name = "WinchCable (instance)" };
            // Unlit materials are not guaranteed to carry either property; set what exists.
            if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", SlackColor);
            if (_material.HasProperty("_Color")) _material.SetColor("_Color", SlackColor);

            _line = GetComponent<LineRenderer>();
            if (_line == null) _line = gameObject.AddComponent<LineRenderer>();
            _line.sharedMaterial = _material;
            _line.useWorldSpace = true;
            _line.alignment = LineAlignment.View;
            _line.numCapVertices = 2;
            _line.numCornerVertices = 1;
            _line.textureMode = LineTextureMode.Stretch;
            _line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
            _line.receiveShadows = false;

            PointCount = WinchCableMath.PointsFor(segments);
            _cable = new CablePoint[PointCount];
            _points = new Vector3[PointCount];
            _line.positionCount = PointCount;
            _line.enabled = false;
            Visible = false;
        }

        void LateUpdate()
        {
            if (_line == null || vehicle == null) return;

            var winch = vehicle.Winch;
            bool attached = winch != null &&
                            (winch.State == WinchState.Attached || winch.State == WinchState.OverloadPaused);
            if (!attached)
            {
                if (Visible)
                {
                    _line.enabled = false;
                    Visible = false;
                }
                return;
            }

            var anchor = winch.AttachedAnchorPosition;
            Vector3 fairlead = vehicle.FairleadWorldPosition;
            float tension = vehicle.WinchTension01;
            int count = WinchCableMath.ComputePoints(
                new CablePoint(fairlead.x, fairlead.y, fairlead.z),
                new CablePoint(anchor.x, anchor.y, anchor.z),
                tension, _cable, segments);
            if (count <= 0) return;

            for (int i = 0; i < count; i++)
                _points[i] = new Vector3(_cable[i].X, _cable[i].Y, _cable[i].Z);

            if (!_line.enabled) _line.enabled = true;
            _line.positionCount = count;
            _line.SetPositions(_points);
            float width = WinchCableMath.WidthFor(tension);
            _line.startWidth = width;
            _line.endWidth = width;
            Color color = ColorFor(tension);
            _line.startColor = color;
            _line.endColor = color;
            if (_material != null)
            {
                if (_material.HasProperty("_BaseColor")) _material.SetColor("_BaseColor", color);
                if (_material.HasProperty("_Color")) _material.SetColor("_Color", color);
            }
            Visible = true;
        }

        /// <summary>Steel when slack, warm amber once the line is above 80 % of its rating.</summary>
        public static Color ColorFor(float tension01)
        {
            float t = Mathf.Clamp01(tension01);
            if (t >= WinchCableMath.WarningTension01)
            {
                float blend = (t - WinchCableMath.WarningTension01) / (1f - WinchCableMath.WarningTension01);
                return Color.Lerp(TautColor, WarningColor, Mathf.Clamp01(blend));
            }
            return Color.Lerp(SlackColor, TautColor, t / WinchCableMath.WarningTension01);
        }

        void OnDestroy()
        {
            if (_line != null)
            {
                _line.enabled = false;
                _line.sharedMaterial = null;
            }
            if (_material != null)
            {
                Destroy(_material);
                _material = null;
            }
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Wayfinder.Campaign;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The top-edge compass ribbon (Phase F2). A strip of pooled labels, repositioned from the engine-free
    /// <see cref="CompassRibbonModel"/>; the model owns every rule (arc, bearing wrap, range, distance text)
    /// and this class owns eight <see cref="Text"/> objects and one backdrop.
    ///
    /// Pooled on purpose: a target that leaves the arc hides its label instead of destroying it, so a
    /// player driving in a circle never makes the garbage collector work.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class CompassRibbonView : MonoBehaviour
    {
        public const int MaxLabels = 8;
        /// <summary>Rebuild rate: a compass does not need 60 Hz to read as smooth.</summary>
        public const float RefreshIntervalSeconds = 0.1f;

        RectTransform _strip;
        readonly Text[] _labels = new Text[MaxLabels];
        readonly CompassRibbonModel _model = new CompassRibbonModel();
        readonly List<CompassCandidate> _candidates = new List<CompassCandidate>(32);
        Image _backdrop;

        public CompassRibbonModel Model => _model;
        /// <summary>Visible while the drive HUD is up and no overlay owns the screen.</summary>
        public bool Visible => _strip != null && _strip.gameObject.activeSelf;

        /// <summary>
        /// Builds the strip into <paramref name="parent"/>. Rect bounds are normalised canvas coordinates,
        /// so the same call works at 100 % and 150 % UI scale without double-scaling any font.
        /// </summary>
        public static CompassRibbonView Create(RectTransform parent, Vector2 min, Vector2 max)
        {
            var strip = PrototypeUi.Rect("CompassRibbon", parent, min, max);
            var view = strip.gameObject.AddComponent<CompassRibbonView>();
            view.Build(strip);
            return view;
        }

        void Build(RectTransform strip)
        {
            _strip = strip;
            _backdrop = strip.gameObject.AddComponent<Image>();
            _backdrop.color = new Color(0f, 0f, 0f, 0.25f);
            _backdrop.raycastTarget = false;   // never steals a touch from the road

            for (int i = 0; i < MaxLabels; i++)
            {
                var label = PrototypeUi.Label(strip, string.Empty, Vector2.zero, Vector2.one, 14);
                label.alignment = TextAnchor.MiddleCenter;
                label.raycastTarget = false;
                label.horizontalOverflow = HorizontalWrapMode.Overflow;
                label.gameObject.SetActive(false);
                _labels[i] = label;
            }
        }

        /// <summary>Shows or hides the whole ribbon (the driver hides it under overlays and the map).</summary>
        public void SetVisible(bool visible)
        {
            if (_strip != null && _strip.gameObject.activeSelf != visible)
                _strip.gameObject.SetActive(visible);
        }

        /// <summary>High contrast: an opaque plate instead of a translucent one.</summary>
        public void SetHighContrast(bool highContrast)
        {
            if (_backdrop != null)
                _backdrop.color = highContrast ? Color.black : new Color(0f, 0f, 0f, 0.25f);
        }

        /// <summary>
        /// Rebuilds and redraws the ribbon. <paramref name="candidates"/> is copied into the view's own list,
        /// so the caller's collection may be reused for anything else immediately afterwards.
        /// </summary>
        public void Refresh(float headingDegrees, float rigX, float rigZ, IReadOnlyList<CompassCandidate> candidates)
        {
            _candidates.Clear();
            if (candidates != null)
                for (int i = 0; i < candidates.Count; i++) _candidates.Add(candidates[i]);
            _model.Build(headingDegrees, rigX, rigZ, _candidates);
            Redraw();
        }

        void Redraw()
        {
            var targets = _model.Targets;
            int shown = 0;
            for (int i = 0; i < targets.Count && shown < MaxLabels; i++)
            {
                var target = targets[i];
                var label = _labels[shown++];
                bool cardinal = target.Kind == CompassTargetKind.Cardinal;
                string text = cardinal
                    ? target.Label
                    : string.IsNullOrEmpty(target.DistanceText)
                        ? target.Label
                        : target.Label + " · " + target.DistanceText;
                if (label.text != text) label.text = text;
                label.color = ColorFor(target.Kind);
                label.fontStyle = cardinal ? FontStyle.Bold : FontStyle.Normal;

                // -1..+1 maps to the strip, with a small inset so an edge label is still readable.
                float x = 0.5f + 0.46f * Mathf.Clamp(target.Arc01, -1f, 1f);
                var rect = label.rectTransform;
                rect.anchorMin = new Vector2(x, 0f);
                rect.anchorMax = new Vector2(x, 1f);
                rect.offsetMin = new Vector2(-60f, 0f);
                rect.offsetMax = new Vector2(60f, 0f);
                if (!label.gameObject.activeSelf) label.gameObject.SetActive(true);
            }
            for (int i = shown; i < MaxLabels; i++)
                if (_labels[i].gameObject.activeSelf) _labels[i].gameObject.SetActive(false);
        }

        /// <summary>
        /// Phase I5: the ribbon speaks the design system's palette — the objective is the one amber mark, a lit
        /// relay is sage, a player pin is muted ink — so the compass reads the same as the HUD it floats over.
        /// </summary>
        static Color ColorFor(CompassTargetKind kind)
        {
            switch (kind)
            {
                case CompassTargetKind.Cardinal:
                    return UiTheme.Of(UiThemeRules.CompassTone("Cardinal"));
                case CompassTargetKind.Objective:
                    return UiTheme.Of(UiThemeRules.CompassTone("Objective"));
                case CompassTargetKind.Relay:
                    return UiTheme.Of(UiThemeRules.CompassTone("Relay"));
                case CompassTargetKind.Waypoint:
                    return UiTheme.Of(UiThemeRules.CompassTone("Waypoint"), enabled: true);
                default:
                    return UiTheme.Of(UiThemeRules.CompassTone("Cardinal"));
            }
        }
    }
}

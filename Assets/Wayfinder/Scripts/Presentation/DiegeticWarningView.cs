using UnityEngine;
using UnityEngine.UI;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// A quiet coloured rim around the screen edge for low fuel, deep water and a damaged chassis
    /// (Phase F2, §3.5). Four thin bars, not a full-screen wash: the road in the middle must stay
    /// exactly as readable as it was.
    ///
    /// The bars never take a touch (<c>raycastTarget = false</c>), and under reduced camera motion the
    /// tint is static — <see cref="DiegeticWarningRules"/> returns no pulse at all in that case.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class DiegeticWarningView : MonoBehaviour
    {
        /// <summary>Thickness of the rim as a fraction of the screen, per edge.</summary>
        public const float EdgeThickness = 0.06f;

        readonly Image[] _bars = new Image[4];
        RectTransform _root;

        public EdgeWarning Current { get; private set; }
        public float CurrentAlpha { get; private set; }

        public static DiegeticWarningView Create(RectTransform parent)
        {
            var root = PrototypeUi.Rect("EdgeWarnings", parent, Vector2.zero, Vector2.one);
            var view = root.gameObject.AddComponent<DiegeticWarningView>();
            view.Build(root);
            return view;
        }

        void Build(RectTransform root)
        {
            _root = root;
            float t = EdgeThickness;
            _bars[0] = Bar(root, "Top", new Vector2(0f, 1f - t), new Vector2(1f, 1f));
            _bars[1] = Bar(root, "Bottom", new Vector2(0f, 0f), new Vector2(1f, t));
            _bars[2] = Bar(root, "Left", new Vector2(0f, t), new Vector2(t, 1f - t));
            _bars[3] = Bar(root, "Right", new Vector2(1f - t, t), new Vector2(1f, 1f - t));
            SetColor(new Color(1f, 1f, 1f, 0f));
        }

        static Image Bar(RectTransform parent, string name, Vector2 min, Vector2 max)
        {
            var rect = PrototypeUi.Rect("Edge" + name, parent, min, max);
            var image = rect.gameObject.AddComponent<Image>();
            image.color = new Color(1f, 1f, 1f, 0f);
            image.raycastTarget = false;
            return image;
        }

        /// <summary>
        /// Applies the rules' answer for this frame. Passing <see cref="EdgeWarning.None"/> fades the rim
        /// out completely rather than leaving a faint border on the screen forever.
        /// </summary>
        public void Apply(EdgeWarning kind, float severity01, float timeSeconds, bool reducedMotion)
        {
            Current = kind;
            float alpha = DiegeticWarningRules.EdgeAlpha(kind, severity01, timeSeconds, reducedMotion);
            if (Mathf.Abs(alpha - CurrentAlpha) < 0.002f) return;   // no needless canvas rebuilds
            CurrentAlpha = alpha;
            SetColor(ColorFor(kind, alpha));
        }

        void SetColor(Color color)
        {
            for (int i = 0; i < _bars.Length; i++)
                if (_bars[i] != null) _bars[i].color = color;
        }

        static Color ColorFor(EdgeWarning kind, float alpha)
        {
            switch (kind)
            {
                case EdgeWarning.LowFuel: return new Color(0.95f, 0.72f, 0.16f, alpha);   // amber
                case EdgeWarning.DeepWater: return new Color(0.24f, 0.52f, 0.86f, alpha); // river blue
                case EdgeWarning.Damage: return new Color(0.86f, 0.24f, 0.18f, alpha);    // warning red
                default: return new Color(1f, 1f, 1f, 0f);
            }
        }
    }
}

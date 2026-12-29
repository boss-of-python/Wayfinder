using System;
using System.Collections.Generic;
using UnityEngine;
using UnityEngine.UI;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Accessibility glue for uGUI controls (§19, ISS-033).
    ///
    /// What it does on device:
    ///   * names the control with its localized label (what UI inspection shows, and what a
    ///     native bridge would read),
    ///   * stores the localized label and hint on an <see cref="AccessibleLabel"/> component,
    ///     so a TalkBack/VoiceOver bridge can enumerate the UI without touching call sites,
    ///   * grows the *hit* area (an invisible raycast child) to the 48 dp floor when the
    ///     visible button is smaller — a thumb can hit it without moving the artwork.
    ///
    /// What it deliberately does not do: claim TalkBack/VoiceOver speaks these labels.
    /// Unity has no built-in bridge; that needs a native Android/iOS plugin (KI-064).
    /// </summary>
    public static class AccessibleControl
    {
        /// <summary>Controls whose hit area had to be grown, for the driver to log once.</summary>
        public static readonly List<string> GrownHitAreas = new List<string>();

        /// <summary>Approximate dp → pixels using the device DPI (160 dpi = 1 dp).</summary>
        public static float DpToPixels(float dp)
        {
            float dpi = Screen.dpi;
            if (dpi <= 0f || float.IsNaN(dpi)) dpi = 160f;      // editor / unknown device
            dpi = Mathf.Clamp(dpi, 96f, 640f);
            return dp * dpi / 160f;
        }

        /// <summary>
        /// Applies label, hint and the touch-target floor to a button. Returns the label
        /// component so callers can re-apply text after a language change.
        /// </summary>
        public static AccessibleLabel Apply(Button button, string controlId, Canvas canvas = null)
        {
            if (button == null) throw new ArgumentNullException(nameof(button));
            string label = AccessibleControls.LabelFor(controlId);
            string hint = AccessibleControls.HintFor(controlId);

            var accessible = button.GetComponent<AccessibleLabel>();
            if (accessible == null) accessible = button.gameObject.AddComponent<AccessibleLabel>();
            accessible.Apply(controlId, label, hint);

            // Screen readers and UI inspection read the GameObject name.
            button.gameObject.name = "A11y " + controlId + (string.IsNullOrEmpty(label) ? "" : " · " + label);
            EnsureTouchTarget(button, controlId, canvas);
            return accessible;
        }

        /// <summary>
        /// Labels a non-interactive element (a HUD readout, a heading) so a screen reader has
        /// text for it. No hit area is grown: nothing to press.
        /// </summary>
        public static AccessibleLabel ApplyTo(Component target, string controlId)
        {
            if (target == null) throw new ArgumentNullException(nameof(target));
            var accessible = target.GetComponent<AccessibleLabel>();
            if (accessible == null) accessible = target.gameObject.AddComponent<AccessibleLabel>();
            accessible.Apply(controlId, AccessibleControls.LabelFor(controlId), AccessibleControls.HintFor(controlId));
            string label = accessible.Label;
            target.gameObject.name = "A11y " + controlId + (string.IsNullOrEmpty(label) ? "" : " · " + label);
            return accessible;
        }

        static void EnsureTouchTarget(Button button, string controlId, Canvas canvas)
        {
            var rect = button.transform as RectTransform;
            if (rect == null) return;

            float minPixels = DpToPixels(AccessibilityRules.MinTouchTargetDp);
            // Canvas reference resolution scales the units the rect actually uses.
            if (canvas != null && canvas.scaleFactor > 0.0001f) minPixels /= canvas.scaleFactor;

            var size = rect.rect.size;
            if (size.x <= 0f || size.y <= 0f)
            {
                // Anchors are fractions, so the size only exists after the first layout:
                // check then instead of guessing here.
                var deferred = rect.gameObject.AddComponent<AccessibleTouchTarget>();
                deferred.Configure(controlId, minPixels);
                return;
            }
            if (AccessibilityRules.MeetsTouchTarget(size.x, size.y)) return;
            GrowHitArea(rect, controlId, minPixels);
        }

        static void GrowHitArea(RectTransform owner, string controlId, float minPixels)
        {
            var existing = owner.Find("A11y HitArea") as RectTransform;
            RectTransform hit;
            if (existing != null)
            {
                hit = existing;
            }
            else
            {
                hit = PrototypeUi.Rect("A11y HitArea", owner, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
                var image = hit.gameObject.AddComponent<Image>();
                image.color = new Color(0f, 0f, 0f, 0f);   // invisible, still raycastable
                image.raycastTarget = true;
                var relay = hit.gameObject.AddComponent<ButtonRelay>();
                relay.Target = owner.GetComponent<Button>();
                hit.SetAsLastSibling();
            }

            var size = owner.rect.size;
            hit.sizeDelta = new Vector2(Mathf.Max(size.x, minPixels), Mathf.Max(size.y, minPixels));
            if (!GrownHitAreas.Contains(controlId)) GrownHitAreas.Add(controlId);
        }

        /// <summary>Re-applies every label after a language change. Returns how many were updated.</summary>
        public static int RefreshAll()
        {
            int updated = 0;
            foreach (var label in UnityEngine.Object.FindObjectsByType<AccessibleLabel>(FindObjectsSortMode.None))
            {
                label.Apply(label.ControlId, AccessibleControls.LabelFor(label.ControlId),
                    AccessibleControls.HintFor(label.ControlId));
                updated++;
            }
            return updated;
        }
    }

    /// <summary>
    /// The localized label/hint for one control, kept as data so a native accessibility
    /// bridge (KI-064) can enumerate the UI without knowing anything about gameplay code.
    /// </summary>
    public sealed class AccessibleLabel : MonoBehaviour
    {
        public string ControlId { get; private set; } = string.Empty;
        public string Label { get; private set; } = string.Empty;
        public string Hint { get; private set; } = string.Empty;

        public void Apply(string controlId, string label, string hint)
        {
            ControlId = controlId ?? string.Empty;
            Label = label ?? string.Empty;
            Hint = hint ?? string.Empty;
        }

        /// <summary>True when the visible rect already meets the 48 dp floor (layout-time answer).</summary>
        public bool MeetsTouchTarget
        {
            get
            {
                var rect = transform as RectTransform;
                if (rect == null || rect.rect.width <= 0f) return false;
                return AccessibilityRules.MeetsTouchTarget(rect.rect.width, rect.rect.height);
            }
        }
    }

    /// <summary>Checks the 48 dp floor once, after the first layout pass has real sizes.</summary>
    public sealed class AccessibleTouchTarget : MonoBehaviour
    {
        string _controlId = string.Empty;
        float _minPixels;
        bool _done;

        public void Configure(string controlId, float minPixels)
        {
            _controlId = controlId;
            _minPixels = minPixels;
        }

        void LateUpdate()
        {
            if (_done) return;
            var rect = transform as RectTransform;
            if (rect == null || rect.rect.width <= 0f) return;
            _done = true;
            if (AccessibilityRules.MeetsTouchTarget(rect.rect.width, rect.rect.height))
            {
                Destroy(this);
                return;
            }

            var button = GetComponent<Button>();
            if (button != null)
            {
                var hit = PrototypeUi.Rect("A11y HitArea", rect, new Vector2(.5f, .5f), new Vector2(.5f, .5f));
                var image = hit.gameObject.AddComponent<Image>();
                image.color = new Color(0f, 0f, 0f, 0f);
                image.raycastTarget = true;
                var relay = hit.gameObject.AddComponent<ButtonRelay>();
                relay.Target = button;
                hit.sizeDelta = new Vector2(Mathf.Max(rect.rect.width, _minPixels),
                    Mathf.Max(rect.rect.height, _minPixels));
                if (!AccessibleControl.GrownHitAreas.Contains(_controlId))
                    AccessibleControl.GrownHitAreas.Add(_controlId);
            }
            Destroy(this);
        }
    }

    /// <summary>Forwards a tap on the invisible expanded hit area to the real button.</summary>
    public sealed class ButtonRelay : MonoBehaviour, UnityEngine.EventSystems.IPointerClickHandler
    {
        public Button Target;

        public void OnPointerClick(UnityEngine.EventSystems.PointerEventData eventData)
        {
            if (Target != null && Target.IsInteractable()) Target.onClick.Invoke();
        }
    }
}

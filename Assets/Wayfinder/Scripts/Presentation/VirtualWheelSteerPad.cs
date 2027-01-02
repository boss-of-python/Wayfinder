using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The "virtual wheel" steering mode (Phase F2): a thumb drags sideways in the left-hand zone and the
    /// amount it has travelled from where the drag started becomes the steering angle, smoothed and
    /// returned to centre by the engine-free <see cref="SteeringInputRules"/>.
    ///
    /// It is a drag, not a tap, and it never latches: lift the thumb and the wheel returns to centre at
    /// the rules' return time constant. The visual indicator is a small bar whose fill shows the current
    /// steering, so a thumb on the glass still gets feedback.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VirtualWheelSteerPad : MonoBehaviour, IDragHandler, IPointerDownHandler, IPointerUpHandler
    {
        /// <summary>Reference width, in pixels, that counts as the full-lock drag on a 1600 px-wide canvas.</summary>
        public const float ReferencePixels = 1600f;

        public RectTransform zone;
        public Image fill;
        /// <summary>Phase I5: the pad's own backdrop, lifted while a thumb is on the glass.</summary>
        public Image backdrop;

        float _press;
        Color _backdropTint;
        bool _backdropCaptured;

        void Awake()
        {
            if (backdrop != null) CaptureBackdrop();
        }

        void CaptureBackdrop()
        {
            _backdropTint = backdrop.color;
            _backdropCaptured = true;
        }

        float _dragStartX;
        bool _dragging;
        float _steering;

        /// <summary>Current steering, -1..1. The driver reads this when the setting is "wheel".</summary>
        public float Steering => _steering;
        public bool IsDragging => _dragging;

        public void OnPointerDown(PointerEventData eventData)
        {
            _dragging = true;
            _dragStartX = eventData.position.x;
        }

        /// <summary>One 180 ms fade per touch: the zone brightens under the thumb, then settles back.</summary>
        void PressFeedback()
        {
            float target = _dragging ? 1f : 0f;
            if (_press == target) return;
            _press = UiThemeRules.FadeAlpha(_press, target, Time.unscaledDeltaTime);
            if (Mathf.Abs(_press - target) < 0.002f) _press = target;
            if (backdrop == null) return;
            if (!_backdropCaptured) CaptureBackdrop();
            float lift = Mathf.Lerp(1f, UiThemeRules.PressedLift(true), _press);
            backdrop.color = new Color(Mathf.Clamp01(_backdropTint.r * lift), Mathf.Clamp01(_backdropTint.g * lift),
                Mathf.Clamp01(_backdropTint.b * lift), _backdropTint.a);
        }

        public void OnDrag(PointerEventData eventData)
        {
            if (!_dragging) return;
            float width = zone != null ? Mathf.Max(1f, zone.rect.width) : ReferencePixels;
            // Normalised by the zone's own width, then expressed against the rules' full-lock fraction.
            float drag01 = (eventData.position.x - _dragStartX) / Mathf.Max(1f, width * 0.5f);
            _steering = SteeringInputRules.WheelDragToSteer(drag01, Time.deltaTime, _steering);
            RefreshFill();
        }

        public void OnPointerUp(PointerEventData eventData)
        {
            _dragging = false;
        }

        void Update()
        {
            PressFeedback();
            if (_dragging) return;
            if (Mathf.Abs(_steering) > 0.001f)
            {
                _steering = SteeringInputRules.WheelReturnToCentre(_steering, Time.deltaTime);
                RefreshFill();
            }
        }

        void RefreshFill()
        {
            if (fill == null) return;
            fill.fillAmount = Mathf.Abs(_steering);
            var rect = fill.rectTransform;
            rect.anchorMin = _steering < 0f ? new Vector2(0.5f, 0f) : new Vector2(0.5f, 0f);
            rect.anchorMax = new Vector2(0.5f + Mathf.Abs(_steering) * 0.5f, 1f);
            rect.offsetMin = new Vector2(0f, 0f);
            rect.offsetMax = new Vector2(0f, 0f);
        }

        /// <summary>Shows or hides the pad with the steering mode; hiding also centres it.</summary>
        public void SetVisible(bool visible)
        {
            if (gameObject.activeSelf == visible) return;
            if (!visible) ResetPad();
            gameObject.SetActive(visible);
        }

        /// <summary>Called when the mode is left, so a stale drag can never steer a parked rig.</summary>
        public void ResetPad()
        {
            _dragging = false;
            _steering = 0f;
            RefreshFill();
        }
    }
}

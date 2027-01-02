using System;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace Wayfinder.Presentation
{
    /// <summary>Each control owns one pointer; a second finger cannot release the first.</summary>
    public sealed class TouchHoldButton : MonoBehaviour, IPointerDownHandler, IPointerUpHandler, IPointerExitHandler
    {
        public event Action<bool> Changed;

        /// <summary>
        /// Release when the finger leaves the button (default). The gas and brake pedals turn this off: a thumb
        /// that slides a centimetre off the pedal must not cut the throttle halfway up a climb. Every hard stop
        /// — pointer up, disable, pause, focus loss — still releases immediately (QA Case 15: never latch).
        /// </summary>
        public bool releaseOnPointerExit = true;

        /// <summary>
        /// Phase I5 touch feedback. A held control shrinks to 96 % and its fill lifts, over the system's 180 ms
        /// beat, so a thumb on the glass knows the press landed before the vehicle moves. Both are optional and
        /// both are restored the instant the finger lifts — a pedal can never look stuck.
        /// </summary>
        public Transform pressTarget;
        /// <summary>The fill whose brightness lifts while held (usually the button's own image).</summary>
        public Graphic pressGraphic;

        float _press;
        Color _baseTint;
        bool _baseCaptured;

        int? _pointer;

        void Awake()
        {
            if (pressTarget == null) pressTarget = transform;
            if (pressGraphic != null) CaptureBase();
        }

        void CaptureBase()
        {
            _baseTint = pressGraphic.color;
            _baseCaptured = true;
        }

        void Update()
        {
            float target = _pointer.HasValue ? 1f : 0f;
            if (_press == target) return;
            _press = UiThemeRules.FadeAlpha(_press, target, Time.unscaledDeltaTime);
            if (Mathf.Abs(_press - target) < 0.002f) _press = target;
            ApplyFeedback();
        }

        void ApplyFeedback()
        {
            float scale = Mathf.Lerp(1f, UiThemeRules.PressScale, _press);
            if (pressTarget != null) pressTarget.localScale = new Vector3(scale, scale, 1f);
            if (pressGraphic == null) return;
            if (!_baseCaptured) CaptureBase();
            float lift = Mathf.Lerp(1f, UiThemeRules.PressedLift(true), _press);
            pressGraphic.color = new Color(
                Mathf.Clamp01(_baseTint.r * lift), Mathf.Clamp01(_baseTint.g * lift),
                Mathf.Clamp01(_baseTint.b * lift), _baseTint.a);
        }

        public void OnPointerDown(PointerEventData data)
        {
            if (_pointer.HasValue) return;
            _pointer = data.pointerId;
            Changed?.Invoke(true);
        }
        public void OnPointerUp(PointerEventData data)
        {
            if (_pointer != data.pointerId) return;
            Release();
        }
        public void OnPointerExit(PointerEventData data)
        {
            if (releaseOnPointerExit) OnPointerUp(data);
        }

        void OnDisable()
        {
            Release();
            // A disabled control must never keep its pressed look: focus loss and pause both land here.
            _press = 0f;
            ApplyFeedback();
        }

        // Focus loss and backgrounding are not optional: the throttle must never survive them.
        void OnApplicationPause(bool paused)
        {
            if (paused) Release();
        }

        void OnApplicationFocus(bool focused)
        {
            if (!focused) Release();
        }
        public void Release()
        {
            if (!_pointer.HasValue) return;
            _pointer = null;
            Changed?.Invoke(false);
        }
    }
}

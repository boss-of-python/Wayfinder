using System;
using UnityEngine;
using UnityEngine.EventSystems;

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

        int? _pointer;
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

        void OnDisable() => Release();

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

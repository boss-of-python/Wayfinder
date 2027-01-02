using System;
using UnityEngine;
using UnityEngine.EventSystems;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// The invisible surface that turns a drag anywhere on the photo-mode frame into an orbit, and a tap into
    /// "bring the toolbar back".
    ///
    /// <para>
    /// BUG 2 on the Moto G45: photo mode was a frosted dialog with five buttons and no way to move the camera —
    /// the player could not frame a shot at all. This component is the whole interaction: one full-screen
    /// transparent <see cref="UnityEngine.UI.Image"/> under the toolbar, a drag that publishes yaw/pitch deltas to
    /// <see cref="Orbit"/>, and a tap that publishes to <see cref="Tapped"/> (the hide-UI toggle's way back).
    /// </para>
    ///
    /// It goes through the EventSystem (<c>IDragHandler</c>/<c>IPointerClickHandler</c>) rather than
    /// <c>Input.touchCount</c>, so it behaves identically with the old input manager, the new Input System and a
    /// mouse, which is the same reason every other control in this project is a UI element.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PhotoOrbitSurface : MonoBehaviour, IDragHandler, IPointerClickHandler
    {
        /// <summary>Yaw degrees per dense pixel of horizontal drag.</summary>
        public const float YawDegreesPerPixel = 0.25f;
        /// <summary>Pitch degrees per dense pixel of vertical drag.</summary>
        public const float PitchDegreesPerPixel = 0.15f;

        /// <summary>Receives (yaw degrees, pitch degrees) for the frame's drag.</summary>
        public Action<float, float> Orbit;
        /// <summary>Receives a tap (used to bring the hidden toolbar back).</summary>
        public Action Tapped;

        /// <summary>Total yaw the surface has asked for, in degrees (diagnostics and the guard tests).</summary>
        public float RequestedYawDegrees { get; private set; }
        /// <summary>Total pitch the surface has asked for, in degrees.</summary>
        public float RequestedPitchDegrees { get; private set; }
        /// <summary>Drag frames handled since the surface was created.</summary>
        public int DragFrames { get; private set; }

        public void OnDrag(PointerEventData eventData)
        {
            if (eventData == null) return;
            Vector2 delta = eventData.delta;
            if (delta.sqrMagnitude <= 0f) return;
            float yaw = -delta.x * YawDegreesPerPixel;
            float pitch = delta.y * PitchDegreesPerPixel;
            RequestedYawDegrees += yaw;
            RequestedPitchDegrees += pitch;
            DragFrames++;
            Orbit?.Invoke(yaw, pitch);
        }

        public void OnPointerClick(PointerEventData eventData) => Tapped?.Invoke();
    }
}

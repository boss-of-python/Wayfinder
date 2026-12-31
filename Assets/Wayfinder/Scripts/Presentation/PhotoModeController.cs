using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Photo Mode (Phase F4.4). Presentation only: it owns the camera lens, a lighting preview and one pause
    /// token from <see cref="ScreenFlowController"/>, and it never touches <c>Time.timeScale</c> directly.
    ///
    /// The clock invariant is the important part. The preview changes <see cref="RenderSettings"/> ambient
    /// light, never the simulation clock: entering, sliding and leaving photo mode cannot skip a tide, burn
    /// fuel or move the day forward by a second. <see cref="Exit"/> puts the exact ambient intensity back.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class PhotoModeController : MonoBehaviour
    {
        ScreenFlowController _flow;
        ChaseCameraBehaviour _camera;
        VerticalSliceDriver _driver;

        float _entryAmbientIntensity;
        int _preset = -1;              // -1 = showing the real time of day
        bool _active;

        public bool Active => _active;
        public int PreviewPreset => _preset;
        /// <summary>True while the preview is showing something other than the real clock.</summary>
        public bool Previewing => _preset >= 0;

        public void Configure(VerticalSliceDriver driver, ChaseCameraBehaviour camera, ScreenFlowController flow)
        {
            _driver = driver;
            _camera = camera;
            _flow = flow;
        }

        /// <summary>
        /// Enters photo mode: pause through the flow (one token, released on exit), free the camera lens, and
        /// remember the ambient so the exit is exact.
        /// </summary>
        public void Enter()
        {
            if (_active) return;
            _active = true;
            _preset = -1;
            _entryAmbientIntensity = RenderSettings.ambientIntensity;
            if (_camera != null) _camera.SetPhotoMode(true);
            if (_flow != null) _flow.PushModal(ScreenFlowController.Screen.PauseMenu, pauseSimulation: true);
        }

        /// <summary>Cycles the time-of-day preview. Display only — the simulation clock is not consulted.</summary>
        public void CyclePreview()
        {
            if (!_active) return;
            _preset = PhotoModeRules.NextPreset(_preset);
            ApplyPreview();
        }

        /// <summary>Back to the real time of day without leaving photo mode.</summary>
        public void ClearPreview()
        {
            _preset = -1;
            if (_active) RestoreAmbient();
        }

        /// <summary>Free orbit and zoom, in the same units the chase camera uses.</summary>
        public void Lens(float deltaYawDegrees, float deltaPitchDegrees, float deltaDistance)
        {
            if (_camera != null) _camera.SetPhotoLens(deltaYawDegrees, deltaPitchDegrees, deltaDistance);
        }

        /// <summary>Leaves photo mode and puts the lighting back exactly as it was.</summary>
        public void Exit()
        {
            if (!_active) return;
            _active = false;
            _preset = -1;
            RestoreAmbient();
            if (_camera != null) _camera.SetPhotoMode(false);
            // Only pop the token this controller pushed.
            if (_flow != null) _flow.TryCancel();
        }

        void ApplyPreview()
        {
            float fraction = PhotoModeRules.FractionOf(_preset);
            RenderSettings.ambientIntensity = _entryAmbientIntensity * PhotoModeRules.AmbientMultiplierFor(fraction);
        }

        void RestoreAmbient()
        {
            RenderSettings.ambientIntensity = _entryAmbientIntensity;
        }

        void OnDisable()
        {
            // Never leave the world darker (or paused) because a scene unloaded mid-photo.
            if (!_active) return;
            _active = false;
            _preset = -1;
            RestoreAmbient();
            if (_camera != null) _camera.SetPhotoMode(false);
        }
    }
}

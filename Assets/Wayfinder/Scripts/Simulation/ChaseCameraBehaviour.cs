using System;
using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Simulation
{
    /// <summary>
    /// Third-person chase camera (§3.4): distance 5.8 m, height 2.4 m, velocity look-ahead 2–6 m,
    /// FOV 60°→68°, spherecast obstruction (r 0.25 m), orbit ±160° yaw / −15..+55° pitch,
    /// recenter after 2 s without camera input. Independent toggles for shake/FOV motion/
    /// horizon stabilization/recenter (accessibility §3.5).
    /// </summary>
    public sealed class ChaseCameraBehaviour : MonoBehaviour
    {
        [Header("References")]
        public Transform target;

        [Header("Tuning (blueprint §3.4)")]
        public float distance = 5.8f;
        public float height = 2.4f;
        public float lookAheadMin = 2f;
        public float lookAheadMax = 6f;
        public float fovNormal = 60f;
        /// <summary>
        /// Ceiling on the widened field of view. Phase F1 made the widening a real curve
        /// (<see cref="CameraFeelRules"/>: +0°…+6° between 0 and 70 km/h), so the ceiling is
        /// 66° rather than the old flat 68°.
        /// </summary>
        public float fovMax = 66f;
        public float positionSmoothingSeconds = 0.15f;
        public float lookSmoothingSeconds = 0.10f;
        public float obstructionRadius = 0.25f;
        public float obstructionRecoverSeconds = 0.4f;
        public float orbitYawLimitDegrees = 160f;
        public float orbitPitchMinDegrees = -15f;
        public float orbitPitchMaxDegrees = 55f;
        public float recenterDelaySeconds = 2f;

        [Header("Accessibility toggles")]
        public bool enableFovMotion = true;
        public bool enableHorizonStabilization = true;
        public bool enableRecenter = true;
        /// <summary>
        /// How far the camera rolls with the vehicle when horizon stabilisation is OFF (§3.5):
        /// 0 = always level (identical to stabilisation), 1 = fully follows the chassis up vector.
        /// </summary>
        [Range(0f, 1f)] public float vehicleRollBlend = 0.75f;

        /// <summary>
        /// Player setting (SettingsFile.reducedCameraMotion): no FOV widening, no look-ahead
        /// sweep, no landing bob. Set by <c>VerticalSliceDriver</c>; safe to leave false in a
        /// scene that has no settings owner.
        /// </summary>
        public bool reducedCameraMotion;

        [Header("Phase H2 camera suite")]
        /// <summary>
        /// Which curated camera is active. Defaults to <see cref="CameraMode.ChaseDynamic"/>, whose numbers are the
        /// ones this behaviour has always used, so a scene that never cycles cameras behaves exactly as before.
        /// </summary>
        public CameraMode mode = CameraMode.ChaseDynamic;

        /// <summary>Fires with the new mode whenever it changes (the HUD uses it to relabel its button).</summary>
        public event Action<CameraMode> ModeChanged;

        /// <summary>The active mode's tuning — read straight from the engine-free rules.</summary>
        public CameraModeProfile ModeProfile => CameraModeRules.For(mode);

        /// <summary>Localized label key for the active mode (<c>hud.camera.chase</c> and friends).</summary>
        public string ModeLabelKey => CameraModeRules.LabelKey(mode);

        Vector3 _blendFromPosition;
        Quaternion _blendFromRotation = Quaternion.identity;
        float _blendFromFov;
        float _blendElapsed;
        bool _blending;

        /// <summary>True while a mode change is still travelling (450 ms).</summary>
        public bool Blending => _blending;

        /// <summary>0..1 through the current camera move, or 1 when there is nothing to move.</summary>
        public float BlendWeight => _blending
            ? CameraModeRules.TransitionWeight(_blendElapsed, reducedCameraMotion, _photoMode)
            : 1f;

        /// <summary>Cycles Chase → Cinematic → Hood → Chase (the <c>C</c> key and the HUD button both call this).</summary>
        public CameraMode CycleMode()
        {
            SetMode(CameraModeRules.Next(mode));
            return mode;
        }

        /// <summary>
        /// Switches cameras. Distance/height/look-ahead/FOV come from <see cref="CameraModeRules"/>; the obstruction
        /// radius comes from the profile too. Nothing here touches physics or the vehicle.
        /// </summary>
        public void SetMode(CameraMode next)
        {
            var profile = CameraModeRules.For(next);
            mode = next;
            distance = profile.Distance;
            height = profile.Height;
            lookAheadMin = profile.LookAheadMin;
            lookAheadMax = profile.LookAheadMax;
            fovNormal = profile.FovIdle;
            fovMax = profile.FovMax;
            obstructionRadius = profile.ObstructionRadius;
            _currentDistance = distance;
            // A camera change is a move, not a cut: remember where the lens was and cross-fade to the new mode over
            // CameraModeRules.TransitionSeconds. The smoothed state still snaps, so the new mode starts from its own
            // pose rather than sliding through the chassis — the cross-fade is what hides the difference.
            _blendFromPosition = transform.position;
            _blendFromRotation = transform.rotation;
            _blendFromFov = _cam != null ? _cam.fieldOfView : fovNormal;
            _blendElapsed = 0f;
            _blending = true;
            _initialized = false;
            _lookInitialized = false;
            ModeChanged?.Invoke(mode);
        }

        Camera _cam;
        float _yawOffset;
        float _pitchOffset = 8f;
        float _lastCameraInputTime = -999f;
        float _currentDistance;
        Vector3 _smoothedPosition;
        Vector3 _lookVelocity;
        Vector3 _smoothedLookPoint;
        bool _lookInitialized;
        bool _initialized;
        float _lastVerticalSpeed;
        float _impactTime = -999f;
        float _impactStrength;

        public void NotifyCameraInput() => _lastCameraInputTime = Time.time;

        public void SetOrbitInput(float yawDelta, float pitchDelta)
        {
            _yawOffset = MathUtil.Clamp(_yawOffset + yawDelta, -orbitYawLimitDegrees, orbitYawLimitDegrees);
            _pitchOffset = MathUtil.Clamp(_pitchOffset + pitchDelta, orbitPitchMinDegrees, orbitPitchMaxDegrees);
            NotifyCameraInput();
        }

        void Awake()
        {
            _cam = GetComponent<Camera>();
            if (_cam == null) _cam = Camera.main;
            _currentDistance = distance;
        }

        void LateUpdate()
        {
            if (target == null) return;

            float dt = Time.deltaTime;

            if (_photoMode)
            {
                // Photo mode: the lens is the player's, not the chase rig's.
                _yawOffset = _photoYaw;
                _pitchOffset = _photoPitch;
                _currentDistance = _photoDistance;
            }

            // Recenter after 2 s of driving without camera input.
            if (enableRecenter && !_photoMode && Time.time - _lastCameraInputTime > recenterDelaySeconds)
            {
                _yawOffset = MathUtil.Lerp(_yawOffset, 0f, MathUtil.SmoothFactor(0.35f, dt));
                _pitchOffset = MathUtil.Lerp(_pitchOffset, 8f, MathUtil.SmoothFactor(0.35f, dt));
            }

            if (mode == CameraMode.HoodBonnet && !_photoMode)
            {
                UpdateHoodCamera(target, dt);
                return;
            }

            Quaternion orbit = Quaternion.Euler(_pitchOffset, target.eulerAngles.y + _yawOffset, 0f);
            Vector3 desiredPosition = target.position + orbit * new Vector3(0f, 0f, -EffectiveDistance) + Vector3.up * height;

            // Obstruction: spherecast from target toward camera; shorten immediately, recover slowly.
            float desiredDistance = EffectiveDistance;
            Vector3 castOrigin = target.position + Vector3.up * (height * 0.5f);
            Vector3 castDir = (desiredPosition - castOrigin).normalized;
            float castDist = Vector3.Distance(castOrigin, desiredPosition);
            if (Physics.SphereCast(castOrigin, obstructionRadius, castDir, out RaycastHit hit, castDist,
                    Physics.DefaultRaycastLayers, QueryTriggerInteraction.Ignore))
            {
                desiredDistance = Mathf.Max(1.2f, hit.distance - obstructionRadius);
                if (!_photoMode) _currentDistance = desiredDistance; // immediate shorten
            }
            else
            {
                // Slow recovery (0.4 s time constant).
                if (!_photoMode)
                    _currentDistance = Mathf.Lerp(_currentDistance, desiredDistance,
                        MathUtil.SmoothFactor(obstructionRecoverSeconds, dt));
            }

            desiredPosition = target.position + orbit * new Vector3(0f, 0f, -_currentDistance) + Vector3.up * height;

            if (!_initialized)
            {
                _smoothedPosition = desiredPosition;
                _initialized = true;
            }
            _smoothedPosition = Vector3.Lerp(_smoothedPosition, desiredPosition,
                MathUtil.SmoothFactor(positionSmoothingSeconds, dt));
            transform.position = _smoothedPosition;

            // Look-ahead 2–6 m scaled by speed.
            float speed01 = MathUtil.Clamp01(target.GetComponent<Rigidbody>() != null
                ? target.GetComponent<Rigidbody>().linearVelocity.magnitude / 20f
                : 0f);
            Vector3 lookPoint = target.position + Vector3.up * 1.2f
                                + target.forward * Mathf.Lerp(lookAheadMin, lookAheadMax, speed01)
                                  * CameraFeelRules.LookAheadScale(SpeedKph(target), reducedCameraMotion, _photoMode);
            // Initialised on the first frame: starting at the world origin made the camera swivel
            // from (0,0,0) at start-up (DEF-013).
            if (!_lookInitialized)
            {
                _smoothedLookPoint = lookPoint;
                _lookVelocity = Vector3.zero;
                _lookInitialized = true;
            }
            _smoothedLookPoint = Vector3.SmoothDamp(_smoothedLookPoint, lookPoint, ref _lookVelocity,
                lookSmoothingSeconds, Mathf.Infinity, dt);

            // DEF-013: until 2026-10-19 this built the stabilised and unstabilised rotations from the
            // identical expression and slerped with t = 1f, so `enableHorizonStabilization` was a
            // no-op and the camera was always horizon-locked — one of the four §3.5 motion
            // accessibility toggles simply did not exist.
            Vector3 lookDirection = _smoothedLookPoint - transform.position;
            Vector3 lookUp = Vector3.up;                     // stabilised: the horizon stays level.
            if (!enableHorizonStabilization && vehicleRollBlend > 0f)
            {
                // Unstabilised: follow the vehicle's own up so the horizon tilts with the slope.
                // Guarded so a flipped or near-vertical chassis can never invert the view.
                Vector3 vehicleUp = target.up.y > 0.2f ? target.up : Vector3.up;
                lookUp = Vector3.Lerp(Vector3.up, vehicleUp, MathUtil.Clamp01(vehicleRollBlend)).normalized;
            }
            transform.rotation = Quaternion.LookRotation(lookDirection, lookUp);

            if (_cam != null && enableFovMotion)
            {
                // Phase F1: the widening is a curve, not a lerp — and it is exactly 0° when the
                // player asked for reduced motion or is in photo mode (§3.5).
                // Phase H2: the curve lives in CameraModeRules (60° at rest → 72° at 90 km/h for the chase cam),
                // and it is exactly flat under reduced motion or in photo mode, as before.
                _cam.fieldOfView = CameraModeRules.FovDegrees(mode, SpeedKph(target), reducedCameraMotion, _photoMode);
            }

            // Landing bob: a damped micro-dip when the chassis stops falling. Suppressed with the
            // rest of the motion by CameraFeelRules, so reduced motion never bobs.
            UpdateLandingBob(target, dt);
            float bob = CameraFeelRules.BobOffsetMeters(_impactStrength, Time.time - _impactTime,
                reducedCameraMotion, _photoMode);
            if (bob != 0f) transform.position += Vector3.up * bob;
            ApplyModeBlend(dt);
        }

        /// <summary>
        /// The cross-fade itself. Runs at the end of both camera paths, after the smoothing, the spring arm, the
        /// look-at and the landing bob have placed the new camera, so the move is from the pose the player was
        /// looking at to the pose they asked for — never through the chassis.
        /// </summary>
        void ApplyModeBlend(float dt)
        {
            if (!_blending) return;
            _blendElapsed += dt;
            float weight = CameraModeRules.TransitionWeight(_blendElapsed, reducedCameraMotion, _photoMode);
            if (weight >= 1f || !CameraModeRules.InTransition(_blendElapsed, reducedCameraMotion, _photoMode))
            {
                _blending = false;
                return;
            }
            transform.position = Vector3.Lerp(_blendFromPosition, transform.position, weight);
            transform.rotation = Quaternion.Slerp(_blendFromRotation, transform.rotation, weight);
            if (_cam != null && enableFovMotion)
                _cam.fieldOfView = Mathf.Lerp(_blendFromFov, _cam.fieldOfView, weight);
        }

        /// <summary>Photo mode orbit bound (§3.4): never farther than 20 m from the vehicle.</summary>
        public const float PhotoModeMaxDistance = 20f;

        bool _photoMode;

        /// <summary>True while photo mode bounds the orbit (§3.4). Read by the camera update every frame.</summary>
        public bool PhotoMode => _photoMode;

        /// <summary>
        /// Photo mode: bounded orbit within 20 m; no map reveal or trigger activation (§3.4).
        /// The bound is applied per frame instead of mutating the authored <see cref="distance"/>,
        /// so leaving photo mode restores the tuned distance exactly.
        /// </summary>
        public void SetPhotoMode(bool photoMode)
        {
            if (_photoMode == photoMode) return;
            _photoMode = photoMode;
            if (photoMode)
            {
                // Seed the photo lens from wherever the chase camera already was, so entering photo mode
                // does not jump the view.
                _photoYaw = _yawOffset;
                _photoPitch = _pitchOffset;
                _photoDistance = Mathf.Min(distance, PhotoModeMaxDistance);
            }
            else
            {
                // Leaving restores the tuned chase framing exactly: nothing authored was mutated.
                _currentDistance = distance;
            }
            NotifyCameraInput();
        }

        // ---- Phase F4: photo mode lens -------------------------------------------------------------
        float _photoYaw;
        float _photoPitch = 8f;
        float _photoDistance = 8f;

        public const float PhotoModeMinDistance = 2f;
        public const float PhotoModeYawLimitDegrees = 180f;
        public const float PhotoModePitchMinDegrees = -10f;
        public const float PhotoModePitchMaxDegrees = 80f;

        /// <summary>Photo-mode lens state, exposed so the HUD can show what it is looking at.</summary>
        public float PhotoDistance => _photoDistance;
        public float PhotoYawDegrees => _photoYaw;
        public float PhotoPitchDegrees => _photoPitch;

        /// <summary>
        /// Free orbit and zoom for photo mode (§F4.4). Only meaningful while photo mode owns the camera; the
        /// bounds keep the camera inside 20 m (§3.4) and above the ground.
        /// </summary>
        public void SetPhotoLens(float deltaYawDegrees, float deltaPitchDegrees, float deltaDistance)
        {
            if (!_photoMode) return;
            _photoYaw = MathUtil.Clamp(_photoYaw + deltaYawDegrees,
                -PhotoModeYawLimitDegrees, PhotoModeYawLimitDegrees);
            _photoPitch = MathUtil.Clamp(_photoPitch + deltaPitchDegrees,
                PhotoModePitchMinDegrees, PhotoModePitchMaxDegrees);
            _photoDistance = MathUtil.Clamp(_photoDistance + deltaDistance,
                PhotoModeMinDistance, PhotoModeMaxDistance);
            NotifyCameraInput();
        }

        void UpdateLandingBob(Transform chassis, float dt)
        {
            var body = chassis.GetComponent<Rigidbody>();
            if (body == null) return;
            float vertical = body.linearVelocity.y;
            // A landing is the frame the chassis stops falling: the drop of vertical speed is the impact.
            float drop = _lastVerticalSpeed - vertical;
            if (drop > 1.5f && _lastVerticalSpeed < -1.0f)
            {
                _impactStrength = CameraFeelRules.ImpactStrength(drop);
                _impactTime = Time.time;
            }
            _lastVerticalSpeed = vertical;
        }

        static float SpeedKph(Transform chassis)
        {
            var body = chassis != null ? chassis.GetComponent<Rigidbody>() : null;
            return body != null ? body.linearVelocity.magnitude * 3.6f : 0f;
        }

        /// <summary>Authored distance, clamped to the photo-mode bound while photo mode is active.</summary>
        float EffectiveDistance => _photoMode ? Mathf.Min(distance, PhotoModeMaxDistance) : distance;

        /// <summary>
        /// The hood/bonnet camera: rigidly mounted just behind the windshield, looking over the hood and both front
        /// fenders. It rides the chassis (so a rut is felt, not smoothed away) and never collides — there is nothing
        /// between the lens and the bonnet to collide with.
        /// </summary>
        void UpdateHoodCamera(Transform chassis, float dt)
        {
            var profile = ModeProfile;
            Vector3 mounted = chassis.position
                              + chassis.forward * profile.MountForwardMeters
                              + chassis.up * profile.Height;
            if (!_initialized)
            {
                _smoothedPosition = mounted;
                _initialized = true;
            }
            // A very short smoothing only: enough to take the edge off rigidbody jitter, not enough to lag a rut.
            _smoothedPosition = Vector3.Lerp(_smoothedPosition, mounted, MathUtil.SmoothFactor(0.04f, dt));
            transform.position = _smoothedPosition;

            Vector3 forward = chassis.forward;
            Vector3 look = forward + chassis.up * Mathf.Tan(profile.PitchBiasDeg * Mathf.Deg2Rad * 0.15f);
            Vector3 lookUp = enableHorizonStabilization ? Vector3.up
                : (chassis.up.y > 0.2f ? chassis.up : Vector3.up);
            transform.rotation = Quaternion.LookRotation(look, lookUp);

            if (_cam != null && enableFovMotion)
                _cam.fieldOfView = CameraModeRules.FovDegrees(mode, SpeedKph(chassis), reducedCameraMotion, false);

            // Impact shake still applies in first-person: it is the one motion a mounted camera should have.
            UpdateLandingBob(chassis, dt);
            float shake = CameraFeelRules.BobOffsetMeters(_impactStrength, Time.time - _impactTime,
                reducedCameraMotion, false);
            if (shake != 0f) transform.position += Vector3.up * shake;
            ApplyModeBlend(dt);
        }
    }
}

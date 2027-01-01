using UnityEngine;
using Wayfinder.Core;
using Wayfinder.Simulation;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase H2, part A: applies <see cref="VehicleVisualDynamicsRules"/> to the chassis mesh.
    ///
    /// The one rule this view must never break: **it rotates a visual child, never the Rigidbody**. The mesh root
    /// passed in as <see cref="visualRoot"/> is a child of the physics body, so the collider, the centre of mass,
    /// the wheel colliders and every physics assertion are untouched — the body leans for the camera and the
    /// simulation never notices.
    ///
    /// The four wheel meshes are already driven from <c>WheelCollider.GetWorldPose</c> in
    /// <see cref="VehicleController"/>'s own <c>LateUpdate</c> (position and rotation, which carries both steering
    /// yaw and rolling spin), so this view does not duplicate that sync; <see cref="WheelsSyncedElsewhere"/> exists
    /// so the HUD/diagnostics and the tests can say so out loud instead of implying otherwise.
    ///
    /// Below <see cref="VehicleVisualDynamicsRules.MinimumLevel"/> the view holds the captured base rotation and
    /// does nothing, which is what keeps LEVEL 0 identical.
    /// </summary>
    [DisallowMultipleComponent]
    [DefaultExecutionOrder(150)]
    public sealed class VehicleVisualDynamicsView : MonoBehaviour
    {
        [Header("References (auto-found when left empty)")]
        public VehicleController controller;
        public VisualFidelityDriver driver;
        /// <summary>The child the tilt is applied to. Defaults to this transform.</summary>
        public Transform visualRoot;

        [Header("State")]
        public VisualFidelityTier tier = VisualFidelityTier.High;
        /// <summary>0 = follow the driver's ladder; otherwise force a level (captures, tests).</summary>
        public int levelOverride;
        public bool freezeForCapture;

        public VehicleVisualState State { get; private set; }
        public int Level { get; private set; }
        public bool Active => Level >= VehicleVisualDynamicsRules.MinimumLevel;
        /// <summary>Wheel pose sync lives in <see cref="VehicleController"/>; kept visible for diagnostics.</summary>
        public bool WheelsSyncedElsewhere => controller != null && controller.wheelFrontLeft != null;
        public string LastNote { get; private set; } = "dynamics idle";

        Quaternion _baseRotation = Quaternion.identity;
        Rigidbody _body;
        DrivetrainState _lastDrivetrain;
        bool _hasDrivetrain;
        float _time;

        void Awake()
        {
            if (controller == null) controller = GetComponent<VehicleController>();
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (visualRoot == null)
            {
                visualRoot = FindVisualChild(transform);
            }
            if (visualRoot == null) visualRoot = transform;
            _baseRotation = visualRoot.localRotation;
            _body = controller != null ? controller.GetComponent<Rigidbody>() : GetComponent<Rigidbody>();
        }

        /// <summary>
        /// Looks for a child whose name says it is the shell (the physics body is usually "PlayerVehicle" with a
        /// "Body"/"Chassis"/"Visual" child). Falls back to the first child, then to this transform.
        /// </summary>
        static Transform FindVisualChild(Transform root)
        {
            for (int i = 0; i < root.childCount; i++)
            {
                var child = root.GetChild(i);
                string name = child.name.ToLowerInvariant();
                if (name.Contains("body") || name.Contains("chassis") || name.Contains("visual") ||
                    name.Contains("shell") || name.Contains("mesh"))
                    return child;
            }
            return null;
        }

        /// <summary>Called by the driver on every level change.</summary>
        public void Configure(VisualFidelityProfile profile, VisualFidelityTier activeTier)
        {
            tier = activeTier;
            Level = levelOverride > 0 ? levelOverride : (profile != null ? profile.Level : 0);
            // A battery-low tier keeps the cheap camera but not the extra articulation: it is the tier the
            // whole feature is meant to disappear on.
            if (activeTier == VisualFidelityTier.BatteryLow) Level = Mathf.Min(Level, 4);
            if (!Active)
            {
                State = default;
                if (visualRoot != null) visualRoot.localRotation = _baseRotation;
                LastNote = "dynamics off @ LEVEL " + Level;
                return;
            }
            LastNote = "dynamics @ LEVEL " + Level + " (" + activeTier + ")";
        }

        void LateUpdate()
        {
            if (!Active) return;
            float dt = Time.deltaTime;
            if (dt <= 0f || visualRoot == null) return;
            if (!freezeForCapture) _time += dt;

            var input = new VehicleVisualInput
            {
                Throttle = controller != null ? controller.LastThrottle : 0f,
                Brake = controller != null ? controller.LastBrake : 0f,
                Steer = controller != null ? controller.LastSteer : 0f,
                ForwardSpeedKph = controller != null ? controller.ForwardSpeedKph : 0f,
                LateralAcceleration = LateralAcceleration(),
                MassKg = controller != null ? controller.TotalMassKg : 0f,
                EngineOn = controller == null || controller.EngineOn,
                TimeSeconds = _time
            };

            if (controller != null)
            {
                var drivetrain = controller.Drivetrain;
                if (!_hasDrivetrain)
                {
                    _lastDrivetrain = drivetrain;
                    _hasDrivetrain = true;
                }
                else if (!drivetrain.Equals(_lastDrivetrain))
                {
                    State = VehicleVisualDynamicsRules.ApplyShift(State, _lastDrivetrain, drivetrain);
                    _lastDrivetrain = drivetrain;
                }
            }

            State = VehicleVisualDynamicsRules.Step(State, input, dt);
            float jitter = VehicleVisualDynamicsRules.IdleJitterOffsetDeg(input.EngineOn, input.ForwardSpeedKph, _time);
            // Pitch about the local X axis tips the nose; roll about the local Z leans the body. The jolt is a
            // pitch kick, so it rides with the pitch (never a second rotation that could fight it).
            var tilt = Quaternion.Euler(State.PitchDeg + State.ShiftJoltDeg + jitter, 0f, State.RollDeg);
            visualRoot.localRotation = _baseRotation * tilt;
        }

        /// <summary>
        /// Centripetal acceleration from the yaw rate: <c>a = v × ω</c>. Reading the rigidbody's angular velocity
        /// is what makes the roll appear in a slide (the body yaws faster than the velocity vector turns) without
        /// differentiating a noisy velocity signal every frame.
        /// </summary>
        float LateralAcceleration()
        {
            if (_body == null) return 0f;
            float forwardMs = Vector3.Dot(_body.linearVelocity, transform.forward);
            float yawRate = Vector3.Dot(_body.angularVelocity, transform.up);
            return forwardMs * yawRate;
        }

        /// <summary>Snapshot hook for captures: pins the springs at a known state.</summary>
        public void SetFrozenState(VehicleVisualState state)
        {
            State = state;
            freezeForCapture = true;
        }

        void OnDestroy()
        {
            if (visualRoot != null) visualRoot.localRotation = _baseRotation;
        }
    }
}

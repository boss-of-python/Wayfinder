using System;
using Wayfinder.Core;

namespace Wayfinder.Simulation
{
    /// <summary>Everything the visual chassis needs to know about how the rig is being driven this frame.</summary>
    public struct VehicleVisualInput
    {
        public float Throttle;
        public float Brake;
        public float Steer;
        /// <summary>Signed forward speed: negative when reversing.</summary>
        public float ForwardSpeedKph;
        /// <summary>Lateral acceleration in m/s² (positive to the right).</summary>
        public float LateralAcceleration;
        public float MassKg;
        public bool EngineOn;
        public float TimeSeconds;
    }

    /// <summary>
    /// The visual chassis' own spring state. Written only by <see cref="VehicleVisualDynamicsRules.Step"/>.
    /// </summary>
    public struct VehicleVisualState
    {
        public float PitchDeg;
        public float RollDeg;
        public float PitchVelocity;
        public float RollVelocity;
        /// <summary>Signed transient kick from the last drivetrain change; decays to zero.</summary>
        public float ShiftJoltDeg;

        public override string ToString() =>
            "pitch=" + PitchDeg.ToString("0.00") + "° roll=" + RollDeg.ToString("0.00") + "° jolt=" +
            ShiftJoltDeg.ToString("0.00") + "°";
    }

    /// <summary>
    /// Phase H2, part A: weight transfer for the visual chassis, engine-free (LEVEL 5+).
    ///
    /// The important word is **visual**. Nothing here touches a <c>Rigidbody</c>: the view that consumes this
    /// state rotates a mesh child and never the physics body, so the handling model, the gameplay fingerprint
    /// and every existing physics test are unchanged by construction. What the rules add is the thing physics
    /// does not provide — a body that lags the *commands* rather than the forces:
    /// <list type="bullet">
    /// <item><b>squat and dive</b> — throttle tips the nose up (<see cref="SquatDeg"/>), braking tips it down
    /// (<see cref="NoseDiveDeg"/>), both scaled by how soft the suspension is for the rig's mass;</item>
    /// <item><b>body roll</b> — cornering leans the chassis away from the turn, proportional to lateral
    /// acceleration and never at a standstill (a parked rig cannot roll by turning the wheel);</item>
    /// <item><b>idle tremor</b> — a high-frequency micro-jitter that only exists while the engine runs and the
    /// rig is under <see cref="IdleFadeSpeedKph"/>, fading smoothly to zero above it;</item>
    /// <item><b>shift jolt</b> — a one-off kick when 2H/4H/4L changes, bigger for low range, decaying at
    /// <see cref="ShiftJoltDecayPerSecond"/>.</item>
    /// </list>
    /// Both angles are springs, not lerps, so a step input produces an overshoot that settles — the "weight" the
    /// phase is named after. Everything is exactly zero below LEVEL 5 (the view stays identity), which keeps the
    /// baseline picture untouched.
    /// </summary>
    public static class VehicleVisualDynamicsRules
    {
        /// <summary>First visual level that articulates the chassis.</summary>
        public const int MinimumLevel = 5;

        /// <summary>Nose-down limit under full braking.</summary>
        public const float NoseDiveDeg = 4.5f;
        /// <summary>Nose-up limit under full throttle.</summary>
        public const float SquatDeg = 5.5f;
        /// <summary>Body-roll limit either way.</summary>
        public const float MaxRollDeg = 6.5f;

        /// <summary>Above this speed the idle tremor is gone completely.</summary>
        public const float IdleFadeSpeedKph = 10f;
        /// <summary>Peak idle tremor amplitude.</summary>
        public const float IdleJitterDeg = 0.16f;
        /// <summary>Tremor frequency (a four-cylinder at idle is roughly 23 Hz through the mounts).</summary>
        public const float IdleJitterHz = 23f;

        /// <summary>Full kick for a range change that also engages low gear.</summary>
        public const float ShiftJoltLowRangeDeg = 1.25f;
        /// <summary>Full kick for an all-wheel-drive change in the same range.</summary>
        public const float ShiftJoltAwdDeg = 0.55f;
        /// <summary>How fast the kick bleeds off, in degrees per second.</summary>
        public const float ShiftJoltDecayPerSecond = 3.2f;

        /// <summary>Natural frequency of the visual chassis spring, rad/s.</summary>
        public const float SpringOmega = 8.5f;
        /// <summary>The rig the spring constants were tuned against.</summary>
        public const float ReferenceMassKg = 1500f;
        /// <summary>Lateral acceleration that counts as "fully loaded" for roll.</summary>
        public const float FullRollLateralAcceleration = 6f;

        /// <summary>
        /// How soft the visual springs should be for a given mass: a heavier rig leans and settles more slowly,
        /// bounded to 0.6–1.6 so an extreme cargo load cannot turn the chassis into a rag doll.
        /// </summary>
        public static float SoftnessForMass(float massKg)
        {
            if (!(massKg > 0f) || float.IsNaN(massKg)) return 1f;
            float ratio = (float)Math.Sqrt(ReferenceMassKg / massKg);
            return Clamp(ratio, 0.6f, 1.6f);
        }

        /// <summary>Target pitch in degrees: positive is nose-up (squat), negative is nose-down (dive).</summary>
        public static float PitchTargetDeg(in VehicleVisualInput input)
        {
            float softness = SoftnessForMass(input.MassKg);
            float brake = Clamp01(input.Brake);
            float throttle = Clamp01(input.Throttle);
            // Braking wins over throttle (a driver can press both; the dive is what you see).
            if (brake > 0f) return -NoseDiveDeg * brake * softness;
            // Throttle squat only exists while the engine is actually turning the wheels.
            if (!input.EngineOn) return 0f;
            return SquatDeg * throttle * softness;
        }

        /// <summary>
        /// Target roll in degrees: turning right (positive steer) leans the chassis to the left, i.e. negative
        /// roll. Load comes from real lateral acceleration, so a stationary rig with the wheel turned never rolls.
        /// </summary>
        public static float RollTargetDeg(in VehicleVisualInput input)
        {
            float load = Clamp01(Math.Abs(input.LateralAcceleration) / FullRollLateralAcceleration);
            if (load <= 0f) return 0f;
            float direction = Math.Sign(input.LateralAcceleration);
            if (direction == 0f) direction = Math.Sign(input.Steer);
            if (direction == 0f) return 0f;
            // Turning right (lateral acceleration to the right, +) rolls the body's right side down: −roll.
            return -MaxRollDeg * load * direction * SoftnessForMass(input.MassKg);
        }

        /// <summary>
        /// High-frequency tremor, in degrees: full amplitude at a standstill, gone by
        /// <see cref="IdleFadeSpeedKph"/>, and never present with the engine off.
        /// </summary>
        public static float IdleJitterOffsetDeg(bool engineOn, float speedKph, float timeSeconds)
        {
            if (!engineOn) return 0f;
            float speed = Math.Abs(speedKph);
            if (speed >= IdleFadeSpeedKph) return 0f;
            float fade = 1f - speed / IdleFadeSpeedKph;
            fade *= fade;   // smooth to zero at the cut-off, not a cliff
            double phase = timeSeconds * IdleJitterHz * Math.PI * 2.0;
            // Two harmonics: the mount's fundamental plus a slightly detuned second, so it never looks like a
            // clean sine on screen (a clean sine reads as a renderer bug, not as an engine).
            double wave = Math.Sin(phase) * 0.72 + Math.Sin(phase * 2.31 + 0.7) * 0.28;
            return (float)wave * IdleJitterDeg * fade;
        }

        /// <summary>Signed one-off kick for a drivetrain change; zero when nothing changed.</summary>
        public static float ShiftImpulseDeg(DrivetrainState from, DrivetrainState to)
        {
            bool awdChanged = from.Awd != to.Awd;
            bool rangeChanged = from.LowGear != to.LowGear;
            bool lockChanged = from.DiffLock != to.DiffLock;
            if (!awdChanged && !rangeChanged && !lockChanged) return 0f;

            float kick = 0f;
            if (awdChanged) kick += ShiftJoltAwdDeg;
            // Engaging low range shoves the rig forward, disengaging lets it settle back: opposite signs.
            if (rangeChanged) kick += to.LowGear ? ShiftJoltLowRangeDeg : -ShiftJoltLowRangeDeg * 0.6f;
            if (lockChanged) kick += ShiftJoltAwdDeg * (to.DiffLock ? 0.8f : -0.5f);
            return kick;
        }

        /// <summary>Clamps a pitch to the documented dive/squat window.</summary>
        public static float ClampPitch(float degrees) => Clamp(degrees, -NoseDiveDeg, SquatDeg);

        /// <summary>Clamps a roll to the documented window.</summary>
        public static float ClampRoll(float degrees) => Clamp(degrees, -MaxRollDeg, MaxRollDeg);

        /// <summary>
        /// Advances the two springs and the jolt decay by <paramref name="deltaSeconds"/>. Pure: the input state is
        /// copied, never mutated, so a caller can snapshot it for a capture and step a copy.
        /// </summary>
        public static VehicleVisualState Step(VehicleVisualState state, in VehicleVisualInput input, float deltaSeconds)
        {
            float dt = Clamp(deltaSeconds, 0f, 0.1f);
            if (dt <= 0f) return state;

            float omega = SpringOmega;
            float nextPitch = SpringTo(state.PitchDeg, state.PitchVelocity, ClampPitch(PitchTargetDeg(input)), omega, dt,
                out float pitchVelocity);
            float nextRoll = SpringTo(state.RollDeg, state.RollVelocity, ClampRoll(RollTargetDeg(input)), omega, dt,
                out float rollVelocity);

            float jolt = state.ShiftJoltDeg;
            if (jolt > 0f) jolt = Math.Max(0f, jolt - ShiftJoltDecayPerSecond * dt);
            else if (jolt < 0f) jolt = Math.Min(0f, jolt + ShiftJoltDecayPerSecond * dt);

            return new VehicleVisualState
            {
                PitchDeg = ClampPitch(nextPitch),
                RollDeg = ClampRoll(nextRoll),
                PitchVelocity = pitchVelocity,
                RollVelocity = rollVelocity,
                ShiftJoltDeg = jolt
            };
        }

        /// <summary>Adds a drivetrain-change kick to a state (the view calls this the frame the mode changes).</summary>
        public static VehicleVisualState ApplyShift(VehicleVisualState state, DrivetrainState from, DrivetrainState to)
        {
            float kick = ShiftImpulseDeg(from, to);
            if (kick == 0f) return state;
            state.ShiftJoltDeg = ClampPitch(state.ShiftJoltDeg + kick);
            return state;
        }

        /// <summary>
        /// Semi-implicit critically-damped spring step, clamped so a long frame cannot overshoot into a spin.
        /// </summary>
        static float SpringTo(float current, float velocity, float target, float omega, float dt, out float outVelocity)
        {
            float accel = (target - current) * omega * omega - 2f * omega * velocity;
            float nextVelocity = velocity + accel * dt;
            float next = current + nextVelocity * dt;
            // Never overshoot the target by more than a fifth of the gap: keeps 5 Hz devices civil.
            float gap = target - current;
            if (Math.Abs(next - target) > Math.Abs(gap)) next = target + Math.Sign(gap) * Math.Abs(gap) * 0.2f;
            outVelocity = nextVelocity;
            return next;
        }

        static float Clamp(float value, float min, float max) =>
            float.IsNaN(value) ? 0f : (value < min ? min : (value > max ? max : value));

        static float Clamp01(float value) => Clamp(value, 0f, 1f);
    }
}

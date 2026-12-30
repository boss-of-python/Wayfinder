using System;

namespace Wayfinder.Simulation
{
    /// <summary>How the player steers (Phase F2, §3.1). Stored as the string in <c>SettingsFile.steeringMode</c>.</summary>
    public enum SteeringMode
    {
        Buttons = 0,
        Wheel = 1,
        Tilt = 2
    }

    /// <summary>
    /// Steering input maths (Phase F2). Engine-free so the awkward parts — dead zones, return-to-centre,
    /// a wheel that is dragged rather than tapped, and a phone held at an angle — are testable without a
    /// scene or a device.
    ///
    /// Every mode converges on the same contract: a steering value in [-1, 1] that reaches full lock
    /// smoothly and returns to centre on its own when the player lets go. The existing button ramps in
    /// <c>InputRouter</c> (0.30 s out, 0.18 s back) stay the default and are untouched.
    /// </summary>
    public static class SteeringInputRules
    {
        /// <summary>Tilt dead zone in degrees: a phone held level never steers (§F2 asks for ±4°).</summary>
        public const float TiltDeadzoneDegrees = 4f;
        /// <summary>Tilt that means full lock, in degrees.</summary>
        public const float TiltFullLockDegrees = 22f;
        /// <summary>Low-pass time constant for the accelerometer, seconds.</summary>
        public const float TiltSmoothingSeconds = 0.10f;

        /// <summary>How far the virtual wheel must be dragged, in canvas-normalised units, for full lock.</summary>
        public const float WheelFullLockDrag = 0.18f;
        /// <summary>A tap below this drag is not steering at all (it is probably a mis-tap).</summary>
        public const float WheelDeadzoneDrag = 0.01f;
        /// <summary>Time constant for the wheel's own visual/servo smoothing, seconds.</summary>
        public const float WheelSmoothingSeconds = 0.05f;
        /// <summary>Return-to-centre time constant when the thumb is lifted, seconds.</summary>
        public const float WheelReturnSeconds = 0.18f;

        /// <summary>Partial throttle a long climb gets from cruise (§F2).</summary>
        public const float CruiseThrottle = 0.55f;
        /// <summary>Cruise cancels below this speed after a stall, m/s.</summary>
        public const float CruiseMinSpeedMs = 0.4f;

        public static bool TryParse(string value, out SteeringMode mode)
        {
            mode = SteeringMode.Buttons;
            if (string.IsNullOrEmpty(value)) return false;
            switch (value.Trim().ToLowerInvariant())
            {
                case "buttons":
                case "button":
                    mode = SteeringMode.Buttons;
                    return true;
                case "wheel":
                    mode = SteeringMode.Wheel;
                    return true;
                case "tilt":
                    mode = SteeringMode.Tilt;
                    return true;
                default:
                    return false;
            }
        }

        /// <summary>The persisted spelling of a mode. Never returns null.</summary>
        public static string ToSetting(SteeringMode mode)
        {
            switch (mode)
            {
                case SteeringMode.Wheel: return "wheel";
                case SteeringMode.Tilt: return "tilt";
                default: return "buttons";
            }
        }

        /// <summary>Cycles Buttons → Wheel → Tilt → Buttons, the order the Settings row uses.</summary>
        public static SteeringMode Next(SteeringMode mode)
        {
            switch (mode)
            {
                case SteeringMode.Buttons: return SteeringMode.Wheel;
                case SteeringMode.Wheel: return SteeringMode.Tilt;
                default: return SteeringMode.Buttons;
            }
        }

        /// <summary>
        /// Tilt: device roll to steering. Returns 0 inside the dead zone, ramps to ±1 at full lock, and
        /// clamps beyond it (a phone held nearly sideways must not spin the rig).
        /// </summary>
        public static float TiltToSteer(float rollDegrees)
        {
            float magnitude = Math.Abs(rollDegrees);
            if (magnitude <= TiltDeadzoneDegrees) return 0f;
            float usable = (magnitude - TiltDeadzoneDegrees) / (TiltFullLockDegrees - TiltDeadzoneDegrees);
            float value = Clamp01(usable);
            return rollDegrees < 0f ? -value : value;
        }

        /// <summary>Low-pass filter used on both the accelerometer and the virtual wheel.</summary>
        public static float Smooth(float current, float target, float deltaSeconds, float timeConstant)
        {
            if (deltaSeconds <= 0f) return current;
            float t = timeConstant <= 0f ? 1f : 1f - (float)Math.Exp(-deltaSeconds / timeConstant);
            return current + (target - current) * Clamp01(t);
        }

        /// <summary>
        /// Virtual wheel: the thumb nudges the rim sideways. <paramref name="dragFromCentre01"/> is the
        /// pointer's offset from where the drag started, in normalised canvas units.
        /// </summary>
        public static float WheelDragToSteer(float dragFromCentre01, float deltaSeconds, float current)
        {
            float magnitude = Math.Abs(dragFromCentre01);
            float target = magnitude <= WheelDeadzoneDrag ? 0f : Clamp(dragFromCentre01 / WheelFullLockDrag, -1f, 1f);
            return Smooth(current, target, deltaSeconds, WheelSmoothingSeconds);
        }

        /// <summary>The wheel's return-to-centre once the thumb is lifted (§F2: smooth, never a snap).</summary>
        public static float WheelReturnToCentre(float current, float deltaSeconds) =>
            Smooth(current, 0f, deltaSeconds, WheelReturnSeconds);

        /// <summary>
        /// Cruise (§F2): a tap holds a steady partial throttle, so a long climb does not need a thumb
        /// clamped on the pedal. It must die the instant the player disagrees with it.
        /// </summary>
        public static bool CruiseShouldCancel(bool brakePressed, bool paused, bool stalledInWater, float speedMs)
        {
            if (brakePressed || paused || stalledInWater) return true;
            return speedMs < CruiseMinSpeedMs;
        }

        /// <summary>The throttle cruise asks for, or 0 when it is off.</summary>
        public static float CruiseThrottleFor(bool engaged) => engaged ? CruiseThrottle : 0f;

        static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;

        static float Clamp(float value, float min, float max) => value < min ? min : value > max ? max : value;
    }
}

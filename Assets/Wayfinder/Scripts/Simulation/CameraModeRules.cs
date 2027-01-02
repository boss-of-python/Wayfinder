using System;

namespace Wayfinder.Simulation
{
    /// <summary>The three curated driving cameras (Phase H2, part C).</summary>
    public enum CameraMode
    {
        /// <summary>Default: responsive speed-FOV with drift lag and a smooth pitch follow on hills.</summary>
        ChaseDynamic = 0,
        /// <summary>Low, close rear-quarter chase; amplifies terrain scale and wheel spray.</summary>
        CloseCinematic = 1,
        /// <summary>Mounted behind the windshield looking over the hood and fenders.</summary>
        HoodBonnet = 2
    }

    /// <summary>One mode's tuning. Plain numbers so the behaviour can adopt them without a scene.</summary>
    public readonly struct CameraModeProfile
    {
        public readonly CameraMode Mode;
        public readonly string LabelKey;
        public readonly float Distance;
        public readonly float Height;
        public readonly float LookAheadMin;
        public readonly float LookAheadMax;
        /// <summary>Field of view at rest, degrees.</summary>
        public readonly float FovIdle;
        /// <summary>Field of view at <see cref="CameraModeRules.FovTopSpeedKph"/>, degrees.</summary>
        public readonly float FovMax;
        /// <summary>Constant downward pitch bias, degrees (negative looks down).</summary>
        public readonly float PitchBiasDeg;
        public readonly float ObstructionRadius;
        /// <summary>True for the hood camera: it rides the rig instead of orbiting it.</summary>
        public readonly bool Mounted;
        /// <summary>For a mounted camera, how far forward of the rig's origin it sits, in metres.</summary>
        public readonly float MountForwardMeters;

        public CameraModeProfile(CameraMode mode, string labelKey, float distance, float height, float lookAheadMin,
            float lookAheadMax, float fovIdle, float fovMax, float pitchBiasDeg, float obstructionRadius, bool mounted,
            float mountForwardMeters)
        {
            Mode = mode;
            LabelKey = labelKey;
            Distance = distance;
            Height = height;
            LookAheadMin = lookAheadMin;
            LookAheadMax = lookAheadMax;
            FovIdle = fovIdle;
            FovMax = fovMax;
            PitchBiasDeg = pitchBiasDeg;
            ObstructionRadius = obstructionRadius;
            Mounted = mounted;
            MountForwardMeters = mountForwardMeters;
        }

        public override string ToString() =>
            Mode + " d=" + Distance.ToString("0.0") + "m h=" + Height.ToString("0.0") + "m fov=" +
            FovIdle.ToString("0") + "-" + FovMax.ToString("0") + "°";
    }

    /// <summary>
    /// Phase H2, part C: the multi-camera suite, engine-free.
    ///
    /// Three cameras, each with a reason. <see cref="CameraMode.ChaseDynamic"/> is what ships today (5.8 m back,
    /// 2.4 m up, 60° at rest); <see cref="CameraMode.CloseCinematic"/> drops the lens to 3.4 m and 1.35 m and
    /// biases it down, which is what makes a rut read as a rut and a wheel-spray burst read as a burst;
    /// <see cref="CameraMode.HoodBonnet"/> is mounted on the rig itself, so the hood and both front fenders stay
    /// in frame — the mode you want on a tight trail where the chase camera swings into trees.
    ///
    /// Three pieces of maths live here rather than in the behaviour so they can be asserted:
    /// <list type="bullet">
    /// <item>the <b>speed-FOV curve</b> — 60° at rest to <see cref="FovTopSpeedKph"/>'s 72°, smoothstepped,
    /// and exactly flat when the player asked for reduced motion or is in photo mode;</item>
    /// <item>the <b>spring-arm pull-in</b> — an obstacle shortens the arm immediately, never past
    /// <see cref="MinSpringArmMeters"/>, and never lengthens it;</item>
    /// <item>the <b>impact micro-shake</b> — an exponential decay that reduced motion zeroes.</item>
    /// </list>
    /// </summary>
    public static class CameraModeRules
    {
        /// <summary>How many modes the <c>C</c> key cycles through.</summary>
        public const int ModeCount = 3;
        /// <summary>Speed at which the FOV curve reaches its top value.</summary>
        public const float FovTopSpeedKph = 90f;
        /// <summary>The spring arm never comes closer than this to the target.</summary>
        public const float MinSpringArmMeters = 1.2f;
        /// <summary>Peak impact shake, degrees.</summary>
        public const float ImpactShakeDegrees = 1.1f;
        /// <summary>Time constant of the impact shake decay, seconds.</summary>
        public const float ImpactShakeDecaySeconds = 0.32f;

        /// <summary>
        /// How long a camera change takes to travel. The three modes sit in completely different places — 5.8 m
        /// behind the rig, 3.4 m behind it, and mounted on the hood — so switching between them is a 450 ms move,
        /// not a cut. Reduced motion and photo mode take the move instantly.
        /// </summary>
        public const float TransitionSeconds = 0.45f;

        public const string ChaseLabelKey = "hud.camera.chase";
        public const string CinematicLabelKey = "hud.camera.cinematic";
        public const string HoodLabelKey = "hud.camera.hood";

        static readonly CameraModeProfile Dynamic = new CameraModeProfile(
            CameraMode.ChaseDynamic, ChaseLabelKey, 5.8f, 2.4f, 2f, 6f, 60f, 72f, 0f, 0.25f, false, 0f);

        static readonly CameraModeProfile Cinematic = new CameraModeProfile(
            CameraMode.CloseCinematic, CinematicLabelKey, 3.4f, 1.35f, 1.5f, 4f, 62f, 74f, -3.5f, 0.20f, false, 0f);

        static readonly CameraModeProfile Hood = new CameraModeProfile(
            CameraMode.HoodBonnet, HoodLabelKey, 0.2f, 1.28f, 4f, 9f, 64f, 70f, 2.5f, 0.18f, true, 0.35f);

        public static CameraModeProfile For(CameraMode mode)
        {
            switch (mode)
            {
                case CameraMode.CloseCinematic: return Cinematic;
                case CameraMode.HoodBonnet: return Hood;
                default: return Dynamic;
            }
        }

        /// <summary>Cycles Chase → Cinematic → Hood → Chase.</summary>
        public static CameraMode Next(CameraMode mode) => (CameraMode)(((int)mode + 1) % ModeCount);

        /// <summary>
        /// How far through a mode change the camera is: 0 at the cut, 1 when the move is done, smoothstepped so the
        /// lens leaves and arrives without a knee. Reduced motion and photo mode return 1 on the first frame — a
        /// player who asked for less motion gets the new camera immediately rather than a 450 ms sweep.
        /// </summary>
        public static float TransitionWeight(float elapsedSeconds, bool reducedMotion, bool photoMode)
        {
            if (reducedMotion || photoMode) return 1f;
            if (elapsedSeconds <= 0f) return 0f;
            if (elapsedSeconds >= TransitionSeconds) return 1f;
            float t = elapsedSeconds / TransitionSeconds;
            return t * t * (3f - 2f * t);
        }

        /// <summary>True while a mode change is still travelling (used by the behaviour to decide whether to blend).</summary>
        public static bool InTransition(float elapsedSeconds, bool reducedMotion, bool photoMode) =>
            !reducedMotion && !photoMode && elapsedSeconds < TransitionSeconds;

        /// <summary>Blends one scalar of the lens between two modes; the weight is a <see cref="TransitionWeight"/>.</summary>
        public static float BlendValue(float from, float to, float weight)
        {
            if (weight <= 0f) return from;
            if (weight >= 1f) return to;
            return from + (to - from) * weight;
        }

        public static string LabelKey(CameraMode mode) => For(mode).LabelKey;

        /// <summary>
        /// Field of view for a speed. Smoothstepped so the widening has no knee, and flat (idle value) whenever the
        /// player asked for reduced motion or is composing a photo.
        /// </summary>
        public static float FovDegrees(CameraMode mode, float speedKph, bool reducedMotion, bool photoMode)
        {
            var profile = For(mode);
            if (reducedMotion || photoMode) return profile.FovIdle;
            float t = Clamp01(Math.Abs(speedKph) / FovTopSpeedKph);
            float eased = t * t * (3f - 2f * t);
            return profile.FovIdle + (profile.FovMax - profile.FovIdle) * eased;
        }

        /// <summary>
        /// Spring-arm distance after an obstacle cast: <paramref name="hitDistance"/> is the cast result in metres
        /// (0 or negative = nothing hit). The arm only ever shortens, and never below
        /// <see cref="MinSpringArmMeters"/>.
        /// </summary>
        public static float SpringArmDistance(float requested, float hitDistance, float obstructionRadius)
        {
            if (!(requested > 0f) || float.IsNaN(requested)) return MinSpringArmMeters;
            if (hitDistance <= 0f || float.IsNaN(hitDistance)) return requested;
            float pulled = hitDistance - Math.Max(0f, obstructionRadius);
            return Math.Max(MinSpringArmMeters, Math.Min(requested, pulled));
        }

        /// <summary>
        /// Micro-shake after an impact: <paramref name="impact01"/> is the hit's severity (0..1),
        /// <paramref name="secondsSince"/> how long ago it landed. Zero with reduced motion, always.
        /// </summary>
        public static float ImpactShake(float impact01, float secondsSince, bool reducedMotion)
        {
            if (reducedMotion) return 0f;
            float severity = Clamp01(impact01);
            if (severity <= 0f || secondsSince < 0f) return 0f;
            return ImpactShakeDegrees * severity * (float)Math.Exp(-secondsSince / ImpactShakeDecaySeconds);
        }

        static float Clamp01(float value) =>
            float.IsNaN(value) ? 0f : (value < 0f ? 0f : (value > 1f ? 1f : value));
    }
}

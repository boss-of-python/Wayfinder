using System;

namespace Wayfinder.Core
{
    /// <summary>The handful of moments worth a buzz on a phone (Phase F1, §3.5).</summary>
    public enum HapticCue
    {
        SuspensionImpact = 0,
        WinchTick = 1,
        HazardWarning = 2,
        LandmarkDiscovered = 3,
        RelayActivated = 4
    }

    /// <summary>
    /// Rate-limited haptic cues. Engine-free (Core carries no engine reference) so gating is testable
    /// without a robot phone: the rule is that no cue may repeat inside its cooldown, none is shorter
    /// than the platform minimum, and the motor is never driven for longer than a tap.
    ///
    /// The point is battery and dignity in equal measure — a phone that buzzes while you idle is worse
    /// than no haptics at all, and continuous vibration drains a Moto G45 quickly (§8).
    /// </summary>
    public static class HapticCueRules
    {
        /// <summary>Android's own floor for a distinguishable pulse (ms).</summary>
        public const long MinPulseMs = 12;

        /// <summary>No cue may repeat faster than this, whatever the source.</summary>
        public const float MinIntervalSeconds = 0.12f;
        /// <summary>A winch tick is a slow ratchet, not a machine gun.</summary>
        public const float WinchTickIntervalSeconds = 0.45f;
        /// <summary>A hazard warning repeats slowly while the danger persists.</summary>
        public const float HazardWarningIntervalSeconds = 3.5f;
        /// <summary>Discovery cues are one-shot in spirit; this only guards against double fires.</summary>
        public const float DiscoveryIntervalSeconds = 1f;

        public static long PulseMilliseconds(HapticCue cue)
        {
            switch (cue)
            {
                case HapticCue.SuspensionImpact: return 28;
                case HapticCue.WinchTick: return 14;
                case HapticCue.HazardWarning: return 40;
                case HapticCue.LandmarkDiscovered: return 30;
                case HapticCue.RelayActivated: return 45;
                default: return 20;
            }
        }

        /// <summary>Android amplitude, 0..255 (below 1 is "device default" and would ignore intensity).</summary>
        public static int Amplitude(HapticCue cue)
        {
            switch (cue)
            {
                case HapticCue.SuspensionImpact: return 140;
                case HapticCue.WinchTick: return 60;
                case HapticCue.HazardWarning: return 200;
                case HapticCue.LandmarkDiscovered: return 120;
                case HapticCue.RelayActivated: return 150;
                default: return 100;
            }
        }

        public static float CooldownSeconds(HapticCue cue)
        {
            switch (cue)
            {
                case HapticCue.WinchTick: return WinchTickIntervalSeconds;
                case HapticCue.HazardWarning: return HazardWarningIntervalSeconds;
                case HapticCue.LandmarkDiscovered:
                case HapticCue.RelayActivated:
                    return DiscoveryIntervalSeconds;
                default: return MinIntervalSeconds;
            }
        }

        /// <summary>
        /// True when the cue may fire at <paramref name="nowSeconds"/>; advances the cue's own clock
        /// (a single float per cue, so callers need no dictionary and no allocation).
        /// </summary>
        public static bool TryFire(HapticCue cue, float nowSeconds, ref float nextAllowedSeconds)
        {
            if (float.IsNaN(nowSeconds)) return false;
            if (nowSeconds < nextAllowedSeconds) return false;
            nextAllowedSeconds = nowSeconds + CooldownSeconds(cue);
            return true;
        }

        /// <summary>
        /// The whole decision for a frame: enabled, allowed by cooldown, and the pulse to play.
        /// <paramref name="suppressed"/> covers pause, overlays and photo mode — haptics follow the
        /// simulation, so a paused game never buzzes.
        /// </summary>
        public static bool TryResolve(
            HapticCue cue, bool enabled, bool suppressed, float nowSeconds,
            ref float nextAllowedSeconds, out int amplitude, out long durationMs)
        {
            amplitude = 0;
            durationMs = 0;
            if (!enabled || suppressed) return false;
            if (!TryFire(cue, nowSeconds, ref nextAllowedSeconds)) return false;
            amplitude = Amplitude(cue);
            durationMs = Math.Max(MinPulseMs, PulseMilliseconds(cue));
            return true;
        }

        /// <summary>Whether this platform can buzz at all (the adapter answers; headless says no).</summary>
        public static bool IsSupportedPlatform(bool isAndroid, bool isEditor) => isAndroid && !isEditor;
    }
}

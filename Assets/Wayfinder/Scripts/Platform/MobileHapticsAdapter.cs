using UnityEngine;
using Wayfinder.Core;

namespace Wayfinder.Platform
{
    /// <summary>
    /// The Android half of the haptics layer (Phase F1): it plays the pulses that
    /// <see cref="HapticCueRules"/> allows and does nothing anywhere else.
    ///
    /// This project ships to phones, but every test and the whole headless suite run without a
    /// vibration motor, so the platform call is compiled out on anything that is not an Android
    /// player build and wrapped in a try/catch on the ones that are. A phone that refuses to buzz
    /// must never take the frame down with it.
    ///
    /// Nobody has felt these pulses on a Moto G45 yet — the intensities are a starting point, not a
    /// tuned result (`Docs/DEVICE_CHECKLIST.md` §3f).
    /// </summary>
    public static class MobileHapticsAdapter
    {
        /// <summary>True when this build can vibrate at all (an Android player, never the editor).</summary>
        public static bool Supported
        {
            get
            {
#if UNITY_ANDROID && !UNITY_EDITOR
                return !_unavailable && SystemInfo.supportsVibration;
#else
                return false;
#endif
            }
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject _vibrator;
        static bool _unavailable;
        static int _apiLevel = -1;
#endif

        /// <summary>Plays one cue. Returns false when the platform could not (or must not) buzz.</summary>
        public static bool Pulse(HapticCue cue, int amplitude, long durationMs)
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            if (_unavailable || durationMs <= 0) return false;
            if (!SystemInfo.supportsVibration) return false;
            try
            {
                if (_vibrator == null) _vibrator = ResolveVibrator();
                if (_vibrator == null) return false;

                int intensity = Mathf.Clamp(amplitude, 1, 255); // 0 means "device default" on Android
                if (_apiLevel < 0) _apiLevel = ResolveApiLevel();
                if (_apiLevel >= 26)
                {
                    using (var effectClass = new AndroidJavaClass("android.os.VibrationEffect"))
                    using (var effect = effectClass.CallStatic<AndroidJavaObject>(
                               "createOneShot", durationMs, intensity))
                    {
                        if (effect == null) return false;
                        _vibrator.Call("vibrate", effect);
                    }
                }
                else
                {
                    // Pre-8.0 has no amplitude control; a short pulse is the best available answer.
                    _vibrator.Call("vibrate", durationMs);
                }
                return true;
            }
            catch (System.Exception exception)
            {
                // One failure is enough: stop asking this device for haptics for the rest of the session.
                _unavailable = true;
                Debug.LogWarning("[Wayfinder] Haptics disabled after a platform error: " + exception.Message);
                return false;
            }
#else
            return false;
#endif
        }

#if UNITY_ANDROID && !UNITY_EDITOR
        static AndroidJavaObject ResolveVibrator()
        {
            using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
            using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
            {
                if (activity == null) return null;
                return activity.Call<AndroidJavaObject>("getSystemService", "vibrator");
            }
        }

        static int ResolveApiLevel()
        {
            using (var version = new AndroidJavaClass("android.os.Build$VERSION"))
                return version.GetStatic<int>("SDK_INT");
        }
#endif
    }
}

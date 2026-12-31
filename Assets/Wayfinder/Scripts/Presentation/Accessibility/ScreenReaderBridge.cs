using System;
using UnityEngine;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase G3 (KI-064): the seam between Wayfinder and whatever the platform lets us speak through. Kept as an
    /// interface so the gate, the announcer and the tests never need a device: a null bridge and a recording
    /// bridge are the two implementations the headless suite uses.
    /// </summary>
    public interface IScreenReaderBridge
    {
        /// <summary>True when the OS screen reader is switched on right now.</summary>
        bool IsScreenReaderActive();

        /// <summary>Queues one announcement. Never throws: a failed bridge must not break the game.</summary>
        void Announce(string message);
    }

    /// <summary>A bridge that says nothing. The default off-device, and the fallback when a plugin is missing.</summary>
    public sealed class NullScreenReaderBridge : IScreenReaderBridge
    {
        public static readonly NullScreenReaderBridge Instance = new NullScreenReaderBridge();
        public bool IsScreenReaderActive() => false;
        public void Announce(string message) { }
    }

    /// <summary>
    /// The Android/iOS screen-reader bridge (KI-064).
    ///
    /// **What this can and cannot do.** TalkBack and VoiceOver only announce UI that a *native* accessibility
    /// node system knows about. Unity registers no such nodes, so this class does the one thing that is possible
    /// without writing a Java/Kotlin or Objective-C plugin: it posts a string announcement onto the current
    /// Activity's decor view, which TalkBack reads out. It does not make the controls navigable by swipe, and it
    /// never claims to. `Docs/KNOWN_ISSUES.md` KI-064 says exactly that.
    ///
    /// Everything is inside `try/catch`: a missing method on an old Android version, a null activity on a
    /// misconfigured build, or a reflection failure must degrade to silence, not to a crash.
    /// </summary>
    public sealed class ScreenReaderBridge : IScreenReaderBridge
    {
        /// <summary>The process-wide bridge. Assigned in tests; otherwise the platform implementation.</summary>
        public static IScreenReaderBridge Current { get; set; } = new ScreenReaderBridge();

        /// <summary>Announcements that reached a platform call (the debug overlay and the tests read this).</summary>
        public int PlatformCallCount { get; private set; }

        /// <summary>Announcements dropped because the platform call threw.</summary>
        public int FailureCount { get; private set; }

        public bool IsScreenReaderActive()
        {
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null) return false;
                    using (var manager = activity.Call<AndroidJavaObject>("getSystemService", "accessibility"))
                    {
                        return manager != null && manager.Call<bool>("isEnabled");
                    }
                }
            }
            catch (Exception)
            {
                FailureCount++;
                return false;
            }
#else
            // iOS: UIAccessibility queries live behind a native plugin that this build does not ship (KI-064).
            // Editor and other platforms: nothing to talk to.
            return false;
#endif
        }

        public void Announce(string message)
        {
            if (string.IsNullOrWhiteSpace(message)) return;
#if UNITY_ANDROID && !UNITY_EDITOR
            try
            {
                using (var player = new AndroidJavaClass("com.unity3d.player.UnityPlayer"))
                using (var activity = player.GetStatic<AndroidJavaObject>("currentActivity"))
                {
                    if (activity == null)
                    {
                        FailureCount++;
                        return;
                    }
                    // Announce on the UI thread, against the decor view TalkBack already watches.
                    string spoken = message;
                    activity.Call("runOnUiThread", new AndroidJavaRunnable(() =>
                    {
                        try
                        {
                            using (var window = activity.Call<AndroidJavaObject>("getWindow"))
                            using (var decor = window.Call<AndroidJavaObject>("getDecorView"))
                            {
                                decor.Call("announceForAccessibility", spoken);
                            }
                            PlatformCallCount++;
                        }
                        catch (Exception)
                        {
                            FailureCount++;
                        }
                    }));
                }
            }
            catch (Exception)
            {
                FailureCount++;
            }
#elif UNITY_IOS && !UNITY_EDITOR
            // iOS needs a native plugin: UIAccessibilityPostNotification(UIAccessibilityAnnouncementNotification,
            // message) compiled into the Xcode project. Adding a P/Invoke here would fail to LINK whenever the .mm
            // file is absent, which is exactly how an "accessibility stub" breaks an App Store build. So the iOS
            // path is deliberately silent until that plugin exists (KI-064), and the settings, labels and hit
            // areas still work.
            FailureCount++;
#else
            // Editor / desktop: recorded so the debug overlay can prove the pipeline ran.
            PlatformCallCount++;
#endif
            _ = PlatformCallCount;
        }

        /// <summary>Convenience for call sites: announce through whichever bridge is current.</summary>
        public static void Say(string message) => Current.Announce(message);
    }
}

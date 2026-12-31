using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Campaign;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Phase G3 (KI-064): turns the run into speech. The rules live in <see cref="ScreenReaderRules"/> (transition
    /// detection, hysteresis) and <see cref="AnnouncementGate"/> (dedupe, cooldown); this component only samples
    /// the session and hands the resulting localized text to the platform bridge.
    ///
    /// It polls at <see cref="PollSeconds"/> rather than per frame, reuses one list and one struct, and allocates
    /// nothing in the steady state, so a screen reader cannot cost a frame on a Moto G45.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class ScreenReaderAnnouncer : MonoBehaviour
    {
        public const float PollSeconds = 0.25f;

        /// <summary>Player-facing switch. Off means the game stays silent even with TalkBack on.</summary>
        public bool announcementsEnabled = true;

        /// <summary>Bridge used for this component; tests can replace it without touching the platform.</summary>
        public IScreenReaderBridge bridgeOverride;

        readonly AnnouncementGate _gate = new AnnouncementGate();
        readonly List<string> _pending = new List<string>(4);

        AccessibilitySnapshot _snapshot;
        bool _primed;
        float _pollTimer;
        CampaignSession _session;

        /// <summary>Announcements handed to the bridge (shown in the debug overlay).</summary>
        public int SpokenCount => _gate.SpokenCount;
        /// <summary>Announcements dropped as duplicates or too soon (shown in the debug overlay).</summary>
        public int SuppressedCount => _gate.SuppressedCount;
        /// <summary>True once a session is attached and the first snapshot has been taken.</summary>
        public bool Tracking => _session != null && _primed;

        IScreenReaderBridge ActiveBridge => bridgeOverride ?? ScreenReaderBridge.Current;

        /// <summary>Attaches a session. The first snapshot is silent: the state you loaded into is not news.</summary>
        public void Track(CampaignSession session)
        {
            _session = session;
            _primed = false;
            _snapshot = default;
            _pollTimer = 0f;
            _gate.Reset();
        }

        public void Detach()
        {
            _session = null;
            _primed = false;
            _pending.Clear();
        }

        void Update()
        {
            if (_session == null) return;
            _pollTimer += Time.unscaledDeltaTime;
            if (_pollTimer < PollSeconds) return;
            _pollTimer = 0f;
            // Time.unscaledTime is float seconds since startup: fine for a 0.4 s / 1.5 s window, and it is the
            // property every stub and every Unity version has.
            Poll(Time.unscaledTime);
        }

        /// <summary>
        /// Samples the session and announces whatever changed. Public so a capture/debug tool can force a poll;
        /// it is not on any hot path.
        /// </summary>
        public void Poll(double nowSeconds)
        {
            if (_session == null) return;
            var current = Sample(_session);
            if (!_primed)
            {
                // Loading a save at 12 % fuel must not shout; only changes after this point are announced.
                _snapshot = current;
                _primed = true;
                return;
            }

            _pending.Clear();
            ScreenReaderRules.Observe(ref _snapshot, current, _pending);
            if (_pending.Count == 0) return;
            if (!announcementsEnabled) return;

            for (int i = 0; i < _pending.Count; i++)
            {
                string text = ScreenReaderRules.Text(_pending[i]);
                if (!_gate.ShouldSpeak(text, nowSeconds)) continue;
                ActiveBridge.Announce(text);
            }
        }

        static AccessibilitySnapshot Sample(CampaignSession session)
        {
            float capacity = Mathf.Max(1f, session.FuelCapacityLiters);
            return new AccessibilitySnapshot(
                Mathf.Clamp01(session.FuelLiters / capacity),
                Mathf.Clamp01(session.Damage.EngineCondition),
                // CompletedCodeSet is the allocation-free view; the per-state code list would allocate on every poll.
                session.Missions.CompletedCodeSet.Count,
                RelaysRestored(session),
                session.CompletedWorldEventCount);
        }

        /// <summary>Relays whose infrastructure is up, counted without touching LINQ or the atlas model.</summary>
        static int RelaysRestored(CampaignSession session)
        {
            var relays = session.Content.Slice.Relays;
            if (relays == null) return 0;
            int restored = 0;
            for (int i = 0; i < relays.Count; i++)
            {
                var relay = relays[i];
                if (relay == null || string.IsNullOrEmpty(relay.Id)) continue;
                if (session.Garage.HasInfrastructure(relay.Id)) restored++;
            }
            return restored;
        }
    }
}

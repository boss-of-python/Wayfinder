using System;

namespace Wayfinder.Campaign
{
    /// <summary>What one tap did, so the title screen knows whether to repaint and whether to delete.</summary>
    public readonly struct SlotDeleteDecision
    {
        /// <summary>True only on the tap that confirms: the caller may now delete this slot.</summary>
        public readonly bool Delete;

        /// <summary>The slot the decision is about; -1 when nothing is armed.</summary>
        public readonly int Slot;

        /// <summary>True while a slot is armed for a second tap.</summary>
        public readonly bool Armed;

        /// <summary>True when the visible state changed and the cards should be rebuilt.</summary>
        public readonly bool Changed;

        public SlotDeleteDecision(bool delete, int slot, bool armed, bool changed)
        {
            Delete = delete;
            Slot = slot;
            Armed = armed;
            Changed = changed;
        }

        public static SlotDeleteDecision None => new SlotDeleteDecision(false, -1, false, false);
    }

    /// <summary>
    /// The title screen's two-tap delete guard. Deleting a slot throws away a whole campaign save, so one tap
    /// never deletes: the first tap arms the slot and shows a confirmation, the second tap on the same slot
    /// confirms, and anything else — a tap on another slot, a tap on empty space, Cancel, or simply waiting
    /// out <see cref="DefaultTimeoutSeconds"/> — disarms it. Pure and engine-free: the UI feeds it taps and
    /// unscaled time, and only acts when <see cref="SlotDeleteDecision.Delete"/> comes back true.
    /// </summary>
    public sealed class SlotDeleteGuard
    {
        /// <summary>How long an armed slot waits for its confirmation. Long enough to read, short enough to forget.</summary>
        public const float DefaultTimeoutSeconds = 4f;

        readonly float _timeoutSeconds;
        int _armedSlot = -1;
        float _remaining;

        public SlotDeleteGuard(float timeoutSeconds = DefaultTimeoutSeconds)
        {
            _timeoutSeconds = timeoutSeconds > 0f ? timeoutSeconds : DefaultTimeoutSeconds;
        }

        /// <summary>The armed slot index, or -1 when nothing is armed.</summary>
        public int PendingSlot => _armedSlot;

        public bool IsArmed => _armedSlot >= 0;

        public bool IsArmedFor(int slot) => slot >= 0 && slot == _armedSlot;

        /// <summary>Seconds left before the arm expires by itself; 0 when nothing is armed.</summary>
        public float SecondsRemaining => IsArmed ? _remaining : 0f;

        public float TimeoutSeconds => _timeoutSeconds;

        /// <summary>
        /// A tap on <paramref name="slot"/>. The first tap arms it; a second tap on the same slot confirms;
        /// a tap on a different slot moves the arm there instead of deleting anything.
        /// </summary>
        public SlotDeleteDecision Tap(int slot)
        {
            if (slot < 0) return Cancel();
            if (_armedSlot == slot)
            {
                int confirmed = slot;
                Reset();
                return new SlotDeleteDecision(true, confirmed, false, true);
            }
            bool changed = _armedSlot != slot;
            _armedSlot = slot;
            _remaining = _timeoutSeconds;
            return new SlotDeleteDecision(false, slot, true, changed);
        }

        /// <summary>A tap that landed outside any slot: disarm, and report whether the UI must repaint.</summary>
        public SlotDeleteDecision Cancel() => Disarm(false);

        /// <summary>Explicit cancel from a button press.</summary>
        public SlotDeleteDecision CancelExplicit() => Disarm(true);

        SlotDeleteDecision Disarm(bool forceRepaint)
        {
            if (!IsArmed) return SlotDeleteDecision.None;
            Reset();
            return new SlotDeleteDecision(false, -1, false, true || forceRepaint);
        }

        /// <summary>
        /// Advances the arm's clock with unscaled seconds. Returns <c>Changed</c> when the arm expired, so the
        /// caller can repaint the card that was showing the confirmation.
        /// </summary>
        public SlotDeleteDecision Tick(float unscaledDeltaSeconds)
        {
            if (!IsArmed) return SlotDeleteDecision.None;
            if (float.IsNaN(unscaledDeltaSeconds) || float.IsInfinity(unscaledDeltaSeconds) || unscaledDeltaSeconds <= 0f)
                return SlotDeleteDecision.None;
            _remaining -= unscaledDeltaSeconds;
            if (_remaining > 0f) return SlotDeleteDecision.None;
            Reset();
            return new SlotDeleteDecision(false, -1, false, true);
        }

        /// <summary>Forgets the arm without reporting a change (used when the screen closes).</summary>
        public void Reset()
        {
            _armedSlot = -1;
            _remaining = 0f;
        }
    }
}

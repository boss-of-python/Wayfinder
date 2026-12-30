using System;

namespace Wayfinder.World
{
    /// <summary>
    /// The arithmetic behind frame-budgeted chunk spawning (Phase F3). Engine-free so the pacing can be
    /// asserted without building a world: a chunk's props spread over ceil(count / perFrame) frames instead of
    /// arriving in one stall.
    /// </summary>
    public static class SpawnBudgetRules
    {
        /// <summary>Props built per frame by default (§F3).</summary>
        public const int DefaultPerFrame = 12;

        /// <summary>Work left after one frame, never negative.</summary>
        public static int RemainderAfterFrame(int remaining, int perFrame) =>
            Math.Max(0, remaining - Math.Max(0, perFrame));

        /// <summary>
        /// Frames <paramref name="props"/> need at this budget. Zero props need none; a zero budget would need
        /// infinitely many, reported as -1 rather than dividing by zero.
        /// </summary>
        public static int FramesFor(int props, int perFrame)
        {
            if (props <= 0) return 0;
            if (perFrame <= 0) return -1;
            return (props + perFrame - 1) / perFrame;
        }
    }
}

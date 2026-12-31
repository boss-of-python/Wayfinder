using System;
using System.Collections.Generic;

namespace Wayfinder.World
{
    /// <summary>
    /// A chunk address in the 24 × 24 streaming world: X and Z chunk indices, not world metres.
    /// Value type with equality so a queue can deduplicate without hashing a tuple.
    /// </summary>
    public readonly struct ChunkCoord : IEquatable<ChunkCoord>
    {
        public ChunkCoord(int x, int z)
        {
            X = x;
            Z = z;
        }

        public int X { get; }
        public int Z { get; }

        public bool Equals(ChunkCoord other) => X == other.X && Z == other.Z;
        public override bool Equals(object obj) => obj is ChunkCoord other && Equals(other);
        public override int GetHashCode() => (X * 397) ^ Z;
        public override string ToString() => "(" + X + "," + Z + ")";
        public static bool operator ==(ChunkCoord a, ChunkCoord b) => a.Equals(b);
        public static bool operator !=(ChunkCoord a, ChunkCoord b) => !a.Equals(b);
    }

    /// <summary>
    /// Frame-budgeted chunk build queue (KI-037). <see cref="ChunkStreamPlanner"/> decides *that* a chunk
    /// should be activated; this decides *when* — one chunk per frame instead of every newly requested
    /// chunk in the same frame, which is what made a number of chunk borders on a mid-range phone hitch.
    ///
    /// The rules, all of them deliberate:
    ///  * Deduplicated: a chunk can only be queued once. Asking twice is not an error, it is a no-op.
    ///  * Nearest first: the queue is ordered by the distance recorded at enqueue time, so the chunk under
    ///    or just ahead of the wheels is always the next one built, and a queued chunk is never starved by
    ///    a closer one arriving later.
    ///  * Budgeted: <see cref="MaxChunksPerFrame"/> builds per drain, except for the very first drain, where
    ///    <see cref="MaxChunksOnInitialWarmup"/> lets the starting 3 × 3 area populate in one or two frames
    ///    rather than nine. The warm-up ends as soon as one drain has handed out work.
    ///  * Cancellable: <see cref="Cancel"/> and <see cref="PruneNotIn"/> drop queued builds immediately, so a
    ///    chunk that leaves the streaming radius before it is built never wastes a frame.
    ///
    /// Engine-free on purpose: the ordering, the budget and the cancellation are asserted in EditMode
    /// instead of by watching a phone. The Unity host (<c>WorldStreamer</c>) supplies the coordinates and
    /// executes the builds; this class owns no Unity types and no per-frame allocation.
    /// </summary>
    public sealed class ChunkBuildScheduler
    {
        /// <summary>Chunks built per frame once the initial area is up (KI-037).</summary>
        public const int DefaultMaxChunksPerFrame = 1;

        /// <summary>Chunks built per frame while the starting neighbourhood is still empty (§18.3).</summary>
        public const int DefaultMaxChunksOnInitialWarmup = 4;

        /// <summary>How many pending builds fit before new requests are refused (a 6 × 6 retained ring is 36).</summary>
        public const int DefaultCapacity = 64;

        readonly ChunkCoord[] _coords;
        readonly float[] _distances;
        int _count;

        public ChunkBuildScheduler(int capacity = DefaultCapacity)
        {
            if (capacity <= 0) throw new ArgumentOutOfRangeException(nameof(capacity));
            _coords = new ChunkCoord[capacity];
            _distances = new float[capacity];
        }

        /// <summary>Builds allowed per drain once the world is up. 0 pauses building entirely.</summary>
        public int MaxChunksPerFrame { get; set; } = DefaultMaxChunksPerFrame;

        /// <summary>Builds allowed per drain until the queue first empties.</summary>
        public int MaxChunksOnInitialWarmup { get; set; } = DefaultMaxChunksOnInitialWarmup;

        /// <summary>Capacity the queue was created with.</summary>
        public int Capacity => _coords.Length;

        /// <summary>Chunk builds waiting for a frame.</summary>
        public int PendingCount => _count;

        /// <summary>True until the first drain hands out work (the starting area is still filling in).</summary>
        public bool WarmupActive { get; private set; } = true;

        /// <summary>Builds handed out by <see cref="Drain"/> so far; diagnostic only.</summary>
        public int BuiltCount { get; private set; }

        /// <summary>Requests dropped because they were cancelled, pruned or refused at capacity.</summary>
        public int DroppedCount { get; private set; }

        /// <summary>Builds allowed by the next <see cref="Drain"/>.</summary>
        public int CurrentBudget
        {
            get
            {
                int budget = WarmupActive ? MaxChunksOnInitialWarmup : MaxChunksPerFrame;
                return budget < 0 ? 0 : budget;
            }
        }

        /// <summary>
        /// Queues a chunk. <paramref name="distanceMeters"/> is the distance from the vehicle to the chunk's
        /// centre, measured once here rather than every frame. Returns false when the chunk is already
        /// queued (deduplicated) or the queue is full (counted in <see cref="DroppedCount"/>).
        /// </summary>
        public bool Enqueue(ChunkCoord coord, float distanceMeters)
        {
            if (IsPending(coord))
            {
                DroppedCount++;
                return false;
            }
            if (_count >= _coords.Length)
            {
                DroppedCount++;
                return false;
            }
            // Insert in priority order: nearest first, stable for equal distances (the older request wins),
            // so Drain never has to sort and never allocates.
            int index = _count;
            while (index > 0 && distanceMeters < _distances[index - 1])
            {
                _coords[index] = _coords[index - 1];
                _distances[index] = _distances[index - 1];
                index--;
            }
            _coords[index] = coord;
            _distances[index] = distanceMeters;
            _count++;
            return true;
        }

        /// <summary>True while this chunk is waiting to be built.</summary>
        public bool IsPending(ChunkCoord coord)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_coords[i] == coord) return true;
            }
            return false;
        }

        /// <summary>
        /// True when the chunk the player is standing in is still waiting for its build. This is the one
        /// question the HUD asks: while it is true the player is driving on ground that may not exist yet,
        /// so the badge is shown instead of leaving them with an unexplained freeze.
        /// </summary>
        public bool IsCurrentChunkPending(ChunkCoord current) => IsPending(current);

        /// <summary>Drops one queued chunk. Returns true when it was actually waiting.</summary>
        public bool Cancel(ChunkCoord coord)
        {
            for (int i = 0; i < _count; i++)
            {
                if (_coords[i] != coord) continue;
                RemoveAt(i);
                DroppedCount++;
                return true;
            }
            return false;
        }

        /// <summary>
        /// Drops every queued chunk that is not in <paramref name="keep"/>. Returns how many were dropped.
        /// The host calls this with the planner's requested set so a chunk that left the radius is never
        /// built a frame later.
        /// </summary>
        public int PruneNotIn(ICollection<ChunkCoord> keep)
        {
            if (keep == null || _count == 0) return 0;
            int dropped = 0;
            for (int i = _count - 1; i >= 0; i--)
            {
                if (keep.Contains(_coords[i])) continue;
                RemoveAt(i);
                dropped++;
            }
            DroppedCount += dropped;
            return dropped;
        }

        /// <summary>
        /// Hands out up to <see cref="CurrentBudget"/> builds, nearest first, appending them to
        /// <paramref name="into"/> (which is cleared first). The caller-provided list is the only buffer, so
        /// draining stays allocation-free; the returned count is what may actually be built this frame.
        /// </summary>
        public int Drain(List<ChunkCoord> into)
        {
            if (into == null) throw new ArgumentNullException(nameof(into));
            into.Clear();
            int budget = CurrentBudget;
            int taken = 0;
            while (taken < budget && _count > 0)
            {
                var coord = _coords[0];
                RemoveAt(0);
                into.Add(coord);
                taken++;
            }
            // One warm-up frame, not a warm-up mode: after this drain the world is live and every further
            // chunk costs a frame, so a long drive never builds four meshes in one frame.
            if (taken > 0 || _count == 0) WarmupActive = false;
            BuiltCount += taken;
            return taken;
        }

        /// <summary>Puts the warm-up budget back (a reload re-populates the starting neighbourhood).</summary>
        public void ResetWarmup() => WarmupActive = true;

        /// <summary>Empties the queue without building anything.</summary>
        public void Clear()
        {
            _count = 0;
            BuiltCount = 0;
            DroppedCount = 0;
            WarmupActive = true;
        }

        void RemoveAt(int index)
        {
            for (int i = index; i < _count - 1; i++)
            {
                _coords[i] = _coords[i + 1];
                _distances[i] = _distances[i + 1];
            }
            _count--;
        }
    }
}

using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// KI-037: the frame budget for chunk builds. <see cref="ChunkBuildScheduler"/> exists because every
    /// chunk the planner activated used to be built in the same frame it was requested, which hitched the
    /// frame on a mid-range phone when crossing a chunk border. These tests pin the four properties the
    /// streamer relies on: nearest-first ordering, a hard per-frame cap, deduplication, and immediate
    /// cancellation — plus the warm-up allowance that still lets the starting 3 × 3 area populate quickly.
    /// </summary>
    public class ChunkBuildSchedulerTests
    {
        static ChunkCoord C(int x, int z) => new ChunkCoord(x, z);

        static List<ChunkCoord> DrainInto(ChunkBuildScheduler scheduler, List<ChunkCoord> buffer = null) =>
            DrainIntoCount(scheduler, out _, buffer);

        static List<ChunkCoord> DrainIntoCount(ChunkBuildScheduler scheduler, out int built,
            List<ChunkCoord> buffer = null)
        {
            buffer = buffer ?? new List<ChunkCoord>(ChunkBuildScheduler.DefaultCapacity);
            built = scheduler.Drain(buffer);
            return new List<ChunkCoord>(buffer);
        }

        // ------------------------------------------------------------------ ordering

        [Test]
        public void TheNearestChunkIsBuiltFirstEvenWhenItWasQueuedLast()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 1 };
            scheduler.Enqueue(C(5, 5), 900f);
            scheduler.Enqueue(C(3, 4), 640f);
            scheduler.Enqueue(C(2, 2), 32f);        // the chunk under the wheels, queued last
            scheduler.Enqueue(C(4, 1), 120f);

            var first = DrainInto(scheduler);
            Assert.AreEqual(new List<ChunkCoord> { C(2, 2) }, first,
                "the chunk under the wheels must never wait behind a farther one");
            var second = DrainInto(scheduler);
            Assert.AreEqual(new List<ChunkCoord> { C(4, 1) }, second);
            Assert.AreEqual(2, scheduler.PendingCount);
        }

        [Test]
        public void DrainingWalksTheQueueFromNearestToFarthest()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 1, MaxChunksPerFrame = 1 };
            scheduler.Enqueue(C(0, 0), 400f);
            scheduler.Enqueue(C(1, 0), 10f);
            scheduler.Enqueue(C(2, 0), 250f);
            scheduler.Enqueue(C(3, 0), 100f);

            var order = new List<int>();
            for (int i = 0; i < 4; i++)
            {
                var batch = DrainInto(scheduler);
                Assert.AreEqual(1, batch.Count);
                order.Add(batch[0].X);
            }
            Assert.AreEqual(new List<int> { 1, 3, 2, 0 }, order);
            Assert.AreEqual(0, scheduler.PendingCount);
        }

        [Test]
        public void EqualDistancesKeepTheOrderTheyWereQueuedIn()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 1 };
            scheduler.Enqueue(C(1, 1), 128f);
            scheduler.Enqueue(C(2, 2), 128f);

            Assert.AreEqual(C(1, 1), DrainInto(scheduler)[0], "a tie keeps the older request first");
            Assert.AreEqual(C(2, 2), DrainInto(scheduler)[0]);
        }

        // ------------------------------------------------------------------ budget

        [Test]
        public void TheWorldBuildsOneChunkPerFrameAndNeverMore()
        {
            var scheduler = new ChunkBuildScheduler();      // defaults: 1 per frame, 4 on warm-up
            for (int i = 0; i < 9; i++) scheduler.Enqueue(C(i, 0), i);

            var warmup = DrainIntoCount(scheduler, out int firstCount);
            Assert.AreEqual(ChunkBuildScheduler.DefaultMaxChunksOnInitialWarmup, firstCount,
                "the starting area may fill in over a couple of frames, not nine");
            Assert.AreEqual(4, warmup.Count);

            var steady = DrainIntoCount(scheduler, out int steadyCount);
            Assert.AreEqual(ChunkBuildScheduler.DefaultMaxChunksPerFrame, steadyCount,
                "once the world is up, a chunk border costs exactly one build");
            Assert.AreEqual(1, steady.Count);
            Assert.AreEqual(4, scheduler.PendingCount);
        }

        [Test]
        public void TheWarmupBudgetEndsAfterTheFirstDrainThatBuilds()
        {
            var scheduler = new ChunkBuildScheduler();
            Assert.IsTrue(scheduler.WarmupActive);
            scheduler.Enqueue(C(0, 0), 1f);
            DrainInto(scheduler);
            Assert.IsFalse(scheduler.WarmupActive, "one drain that builds something ends the warm-up");
            Assert.AreEqual(ChunkBuildScheduler.DefaultMaxChunksPerFrame, scheduler.CurrentBudget);

            scheduler.Enqueue(C(1, 1), 1f);
            Assert.AreEqual(1, scheduler.CurrentBudget, "the warm-up must not come back on its own");
            scheduler.ResetWarmup();
            Assert.IsTrue(scheduler.WarmupActive);
            Assert.AreEqual(ChunkBuildScheduler.DefaultMaxChunksOnInitialWarmup, scheduler.CurrentBudget);
        }

        [Test]
        public void AZeroBudgetPausesBuildingWithoutLosingTheQueue()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksPerFrame = 0, MaxChunksOnInitialWarmup = 0 };
            scheduler.Enqueue(C(0, 0), 1f);
            Assert.AreEqual(0, DrainInto(scheduler).Count);
            Assert.AreEqual(1, scheduler.PendingCount);
        }

        [Test]
        public void DrainingAnEmptyQueueBuildsNothing()
        {
            var scheduler = new ChunkBuildScheduler();
            Assert.AreEqual(0, DrainInto(scheduler).Count);
            Assert.AreEqual(0, scheduler.BuiltCount);
        }

        // ------------------------------------------------------------------ dedup / cancel / prune

        [Test]
        public void ASingletonChunkIsQueuedOnceNoMatterHowOftenItIsRequested()
        {
            var scheduler = new ChunkBuildScheduler();
            Assert.IsTrue(scheduler.Enqueue(C(2, 3), 10f));
            Assert.IsFalse(scheduler.Enqueue(C(2, 3), 10f), "a duplicate request is a no-op");
            Assert.IsFalse(scheduler.Enqueue(C(2, 3), 5f), "not even a nearer duplicate");
            Assert.AreEqual(1, scheduler.PendingCount);
            Assert.AreEqual(2, scheduler.DroppedCount, "both duplicate requests are counted as dropped");
        }

        [Test]
        public void CancellingAQueuedChunkStopsItsBuild()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 1 };
            scheduler.Enqueue(C(0, 0), 10f);
            scheduler.Enqueue(C(1, 1), 20f);

            Assert.IsTrue(scheduler.Cancel(C(1, 1)));
            Assert.IsFalse(scheduler.Cancel(C(1, 1)), "cancelling twice is not a second cancellation");
            Assert.IsFalse(scheduler.IsPending(C(1, 1)));

            Assert.AreEqual(C(0, 0), DrainInto(scheduler)[0]);
            Assert.AreEqual(0, scheduler.PendingCount, "the cancelled chunk is never built");
        }

        [Test]
        public void PruningDropsEverythingOutsideTheStreamingRadius()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksPerFrame = 8, MaxChunksOnInitialWarmup = 8 };
            scheduler.Enqueue(C(0, 0), 1f);
            scheduler.Enqueue(C(1, 0), 2f);
            scheduler.Enqueue(C(9, 9), 3f);
            scheduler.Enqueue(C(-4, 2), 4f);

            var keep = new HashSet<ChunkCoord> { C(0, 0), C(1, 0) };
            Assert.AreEqual(2, scheduler.PruneNotIn(keep));
            Assert.AreEqual(2, scheduler.PendingCount);

            var built = DrainInto(scheduler);
            CollectionAssert.AreEquivalent(keep, built);
            Assert.AreEqual(2, scheduler.DroppedCount);
        }

        [Test]
        public void PruningWithNoKeepSetOrAnEmptyQueueIsHarmless()
        {
            var scheduler = new ChunkBuildScheduler();
            Assert.AreEqual(0, scheduler.PruneNotIn(null));
            Assert.AreEqual(0, scheduler.PruneNotIn(new HashSet<ChunkCoord>()));
            scheduler.Enqueue(C(0, 0), 1f);
            Assert.AreEqual(0, scheduler.PruneNotIn(null), "a null keep set prunes nothing rather than everything");
            Assert.AreEqual(1, scheduler.PendingCount);
        }

        // ------------------------------------------------------------------ the HUD question

        [Test]
        public void TheCurrentChunkPendingFlagFollowsTheQueueExactly()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 4 };
            scheduler.Enqueue(C(3, 3), 0f);          // the player's own chunk
            scheduler.Enqueue(C(4, 3), 256f);

            Assert.IsTrue(scheduler.IsCurrentChunkPending(C(3, 3)),
                "the badge is shown while the ground under the wheels is still being built");
            DrainInto(scheduler);
            Assert.IsFalse(scheduler.IsCurrentChunkPending(C(3, 3)));
            Assert.IsFalse(scheduler.IsCurrentChunkPending(C(7, 7)), "a chunk nobody asked for is not pending");
        }

        // ------------------------------------------------------------------ capacity and drain-to-empty

        [Test]
        public void AFullQueueRefusesNewWorkInsteadOfGrowingForever()
        {
            var scheduler = new ChunkBuildScheduler(capacity: 2);
            Assert.IsTrue(scheduler.Enqueue(C(0, 0), 1f));
            Assert.IsTrue(scheduler.Enqueue(C(1, 0), 2f));
            Assert.IsFalse(scheduler.Enqueue(C(2, 0), 3f), "the queue is bounded");
            Assert.AreEqual(2, scheduler.PendingCount);
            Assert.AreEqual(1, scheduler.DroppedCount);
        }

        [Test]
        public void DrainingToCompletionLeavesNothingBehindAndLosesNothing()
        {
            var scheduler = new ChunkBuildScheduler();
            var expected = new List<ChunkCoord>();
            for (int z = 0; z < 3; z++)
            {
                for (int x = 0; x < 3; x++)
                {
                    var coord = C(x, z);
                    expected.Add(coord);
                    scheduler.Enqueue(coord, x + z);
                }
            }

            var built = new List<ChunkCoord>();
            int guard = 0;
            while (scheduler.PendingCount > 0 && guard++ < 100)
                built.AddRange(DrainInto(scheduler));

            CollectionAssert.AreEquivalent(expected, built, "every queued chunk is built exactly once");
            Assert.AreEqual(expected.Count, built.Count);
            Assert.AreEqual(0, scheduler.PendingCount);
            Assert.AreEqual(expected.Count, scheduler.BuiltCount);
            Assert.AreEqual(6, guard,
                "nine chunks: four on the warm-up frame, then exactly one per frame");
        }

        [Test]
        public void AReusedDrainBufferIsClearedFirst()
        {
            var scheduler = new ChunkBuildScheduler { MaxChunksOnInitialWarmup = 1 };
            var buffer = new List<ChunkCoord> { C(9, 9) };
            scheduler.Enqueue(C(0, 0), 1f);
            scheduler.Drain(buffer);
            Assert.AreEqual(1, buffer.Count);
            Assert.AreEqual(C(0, 0), buffer[0]);

            scheduler.Drain(buffer);
            Assert.AreEqual(0, buffer.Count, "an empty drain leaves no stale coordinates behind");
        }

        [Test]
        public void ClearResetsTheWarmupAndTheCounters()
        {
            var scheduler = new ChunkBuildScheduler();
            scheduler.Enqueue(C(0, 0), 1f);
            DrainInto(scheduler);
            scheduler.Clear();
            Assert.AreEqual(0, scheduler.PendingCount);
            Assert.AreEqual(0, scheduler.BuiltCount);
            Assert.AreEqual(0, scheduler.DroppedCount);
            Assert.IsTrue(scheduler.WarmupActive);
        }
    }
}

using System.Collections.Generic;
using UnityEngine;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Platform
{
    /// <summary>
    /// One prop waiting to be built. Chunk roots sit at the chunk origin, so every position here is a world
    /// position captured at enqueue time — the chunk may finish loading over several frames, and a queued prop
    /// must not care.
    /// </summary>
    public struct PropSpawnRequest
    {
        public StreamingAssetDefinition Def;
        public Material Material;
        public Transform Parent;
        public bool AddCollider;
        public bool AddWinchAnchor;
        public string Name;
        public Vector3 Position;
        public Quaternion Rotation;
        public Vector3 Scale;
    }

    /// <summary>
    /// Builds chunk props at a fixed rate per frame (§F3) instead of in the single frame a chunk streams in.
    /// Requests whose chunk has already been destroyed are dropped, so a fast drive never leaves orphans behind.
    /// </summary>
    public sealed class PropSpawnQueue
    {
        /// <summary>Props built per frame by default. The number itself lives in the engine-free rules.</summary>
        public const int DefaultPerFrame = SpawnBudgetRules.DefaultPerFrame;

        readonly List<PropSpawnRequest> _pending = new List<PropSpawnRequest>(64);

        public int MaxPerFrame { get; set; } = DefaultPerFrame;
        public int Pending => _pending.Count;
        public int Spawned { get; private set; }
        public int Dropped { get; private set; }

        public static int RemainderAfterFrame(int remaining, int perFrame) =>
            SpawnBudgetRules.RemainderAfterFrame(remaining, perFrame);

        /// <summary>Frames a chunk's props need at a given budget.</summary>
        public static int FramesFor(int props, int perFrame) => SpawnBudgetRules.FramesFor(props, perFrame);

        public void Enqueue(in PropSpawnRequest request)
        {
            if (request.Def == null || request.Parent == null) { Dropped++; return; }
            _pending.Add(request);
        }

        public void Clear()
        {
            _pending.Clear();
            Spawned = 0;
            Dropped = 0;
        }

        /// <summary>
        /// Builds up to <see cref="MaxPerFrame"/> props, skipping any whose chunk died while it waited. Returns
        /// how many were actually built.
        /// </summary>
        public int Drain()
        {
            if (_pending.Count == 0) return 0;
            int budget = Mathf.Max(0, MaxPerFrame);
            if (budget == 0) return 0;

            int built = 0;
            int index = 0;
            while (index < _pending.Count && built < budget)
            {
                var request = _pending[index];
                _pending.RemoveAt(index);   // keep the order: cheapest at these sizes, and it never allocates

                if (request.Parent == null) { Dropped++; continue; }

                var go = StreamingMeshRuntime.InstantiateModel(request.Def, request.Material,
                    request.Parent, request.AddCollider);
                if (go == null) { Dropped++; continue; }

                go.name = request.Name ?? request.Def.Id;
                go.transform.position = request.Position;
                go.transform.rotation = request.Rotation;
                go.transform.localScale = request.Scale == Vector3.zero ? Vector3.one : request.Scale;
                if (request.AddWinchAnchor) go.AddComponent<WinchAnchor>();
                built++;
                Spawned++;
            }
            return built;
        }
    }
}

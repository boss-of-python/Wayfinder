using System;
using System.Collections.Generic;
using Wayfinder.World;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// §13.4 route knowledge: which authored roads the player has actually driven.
    /// The map may only draw a road as a *known* route (solid) once the vehicle has
    /// been on it; everything else is shown as an undriven road or as an off-road
    /// estimate. Engine-free and saved as a plain sorted list of edge ids, so a
    /// re-baked network simply stops matching instead of corrupting the save.
    /// </summary>
    public sealed class RouteKnowledge
    {
        /// <summary>How close the vehicle must come to an edge's alignment to learn it.</summary>
        public const float LearnRadiusMeters = 14f;
        /// <summary>Distance the vehicle must travel before the next look-up (cost control).</summary>
        public const float SampleStrideMeters = 10f;

        readonly HashSet<string> _driven = new HashSet<string>(StringComparer.Ordinal);
        float _lastSampleX = float.NaN, _lastSampleZ = float.NaN;

        /// <summary>Number of known edges.</summary>
        public int Count => _driven.Count;

        /// <summary>Known edge ids, in the order they were first driven (read-only view).</summary>
        public IReadOnlyCollection<string> DrivenEdgeIds => _driven;

        public bool Knows(string edgeId) =>
            !string.IsNullOrEmpty(edgeId) && _driven.Contains(edgeId);

        /// <summary>True when every edge of a planned route is known — the only case that is a "known route".</summary>
        public bool KnowsAll(IReadOnlyList<string> edgeIds)
        {
            if (edgeIds == null || edgeIds.Count == 0) return false;
            for (int i = 0; i < edgeIds.Count; i++)
                if (!Knows(edgeIds[i])) return false;
            return true;
        }

        /// <summary>
        /// Samples the vehicle position and learns every edge it is standing on. Returns
        /// the number of edges newly learned; the caller marks the save dirty when it is
        /// greater than zero. Sampling is stride-limited so this is not a per-frame cost.
        /// </summary>
        public int Observe(MainlandRouteGraph graph, float x, float z, bool force = false)
        {
            if (graph == null) return 0;
            if (!force && !float.IsNaN(_lastSampleX) &&
                (x - _lastSampleX) * (x - _lastSampleX) + (z - _lastSampleZ) * (z - _lastSampleZ) <
                SampleStrideMeters * SampleStrideMeters)
                return 0;
            _lastSampleX = x;
            _lastSampleZ = z;

            int learned = 0;
            foreach (var id in graph.EdgesWithin(x, z, LearnRadiusMeters))
                if (_driven.Add(id)) learned++;
            return learned;
        }

        /// <summary>Restores the known set from a save. Returns how many ids were accepted.</summary>
        public int Restore(IEnumerable<string> edgeIds)
        {
            _driven.Clear();
            _lastSampleX = _lastSampleZ = float.NaN;
            if (edgeIds == null) return 0;
            foreach (var id in edgeIds)
            {
                if (string.IsNullOrEmpty(id)) continue;
                _driven.Add(id);
            }
            return _driven.Count;
        }

        /// <summary>Drops ids the current network no longer contains (a re-bake). Returns how many went.</summary>
        public int PruneTo(MainlandRouteGraph graph)
        {
            if (graph == null) return 0;
            var known = new HashSet<string>(StringComparer.Ordinal);
            foreach (var poly in graph.Polylines) known.Add(poly.Id);
            var stale = new List<string>();
            foreach (var id in _driven)
                if (!known.Contains(id)) stale.Add(id);
            foreach (var id in stale) _driven.Remove(id);
            return stale.Count;
        }

        /// <summary>Deterministic, save-ready list.</summary>
        public List<string> Sorted()
        {
            var list = new List<string>(_driven);
            list.Sort(StringComparer.Ordinal);
            return list;
        }

        /// <summary>Test/debug helper: forget everything.</summary>
        public void Clear()
        {
            _driven.Clear();
            _lastSampleX = _lastSampleZ = float.NaN;
        }
    }
}

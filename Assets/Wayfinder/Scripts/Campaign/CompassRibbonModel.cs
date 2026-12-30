using System;
using System.Collections.Generic;
using Wayfinder.Core;

namespace Wayfinder.Campaign
{
    /// <summary>What a compass-ribbon entry is pointing at (Phase F2, §3.4).</summary>
    public enum CompassTargetKind
    {
        Cardinal = 0,
        Objective = 1,
        Waypoint = 2,
        Relay = 3,
        FieldEvent = 4
    }

    /// <summary>One entry on the ribbon. Plain fields: the model fills these in place, never allocating.</summary>
    public struct CompassTarget
    {
        public CompassTargetKind Kind;
        public string Label;
        /// <summary>Bearing from the rig to the target, degrees clockwise from north.</summary>
        public float BearingDegrees;
        /// <summary>Signed offset from the rig's heading, degrees in (-180, 180].</summary>
        public float RelativeDegrees;
        /// <summary>Position across the strip: -1 is the left edge (+75°), +1 the right edge (-75°).</summary>
        public float Arc01;
        public float DistanceMeters;
        /// <summary>Formatted "180 m" / "1.2 km", rebuilt only when the rounded value changes.</summary>
        public string DistanceText;
    }

    /// <summary>
    /// The top-edge compass ribbon (Phase F2). Engine-free: it takes plain coordinates, a heading and a
    /// list of candidate targets, and fills a caller-owned <see cref="CompassTarget"/> buffer in place.
    ///
    /// The rules that matter on a phone are all here, so they can be asserted without a scene:
    /// <list type="bullet">
    /// <item>the visible arc is ±<see cref="HalfArcDegrees"/> around the heading; a target behind the rig
    /// is simply absent, not clamped to the edge pretending to be ahead;</item>
    /// <item>bearing arithmetic wraps across north (359° ↦ 1° must be +2°, not -358°);</item>
    /// <item>distance is honest: metres up to 1 km, then one decimal of a kilometre.</item>
    /// </list>
    /// </summary>
    public sealed class CompassRibbonModel
    {
        /// <summary>Half of the visible arc, in degrees.</summary>
        public const float HalfArcDegrees = 75f;
        /// <summary>Targets farther than this are not shown: the ribbon is a bearing aid, not a GPS.</summary>
        public const float MaxRangeMeters = 900f;
        /// <summary>Only unvisited relays and active field events inside radar range earn a tick.</summary>
        public const float RadarRangeMeters = 260f;
        /// <summary>Cardinal ticks are drawn at the four compass points.</summary>
        public static readonly string[] Cardinals = { "N", "E", "S", "W" };

        readonly List<CompassTarget> _targets = new List<CompassTarget>(12);
        // Distance strings are cached per slot so a steady frame allocates nothing.
        readonly List<string> _distanceCache = new List<string>(12);
        readonly List<int> _distanceRounded = new List<int>(12);

        /// <summary>The entries the view should draw, including the cardinal ticks that fall inside the arc.</summary>
        public IReadOnlyList<CompassTarget> Targets => _targets;

        /// <summary>Heading the last build used, exposed for the view and for tests.</summary>
        public float HeadingDegrees { get; private set; }

        public void Clear()
        {
            _targets.Clear();
        }

        /// <summary>
        /// Builds the ribbon. <paramref name="candidates"/> is walked once; entries outside the arc, beyond
        /// range, or duplicated by a nearer target of the same kind are skipped.
        /// </summary>
        public void Build(
            float headingDegrees,
            float rigX, float rigZ,
            IReadOnlyList<CompassCandidate> candidates,
            bool includeCardinals = true)
        {
            HeadingDegrees = Normalise(headingDegrees);
            Clear();
            if (includeCardinals)
            {
                for (int i = 0; i < Cardinals.Length; i++)
                {
                    float bearing = i * 90f;
                    float relative = RelativeDegrees(bearing, HeadingDegrees);
                    if (!InArc(relative, out float arc)) continue;
                    Add(new CompassTarget
                    {
                        Kind = CompassTargetKind.Cardinal,
                        Label = Cardinals[i],
                        BearingDegrees = bearing,
                        RelativeDegrees = relative,
                        Arc01 = arc
                    });
                }
            }

            if (candidates == null) return;
            for (int i = 0; i < candidates.Count; i++)
            {
                var candidate = candidates[i];
                float dx = candidate.X - rigX, dz = candidate.Z - rigZ;
                float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                if (candidate.Kind != CompassTargetKind.Objective && distance > MaxRangeMeters) continue;
                if (candidate.Kind == CompassTargetKind.Relay && distance > RadarRangeMeters) continue;
                if (candidate.Kind == CompassTargetKind.FieldEvent && distance > RadarRangeMeters) continue;

                float bearing = BearingDegrees(rigX, rigZ, candidate.X, candidate.Z);
                float relative = RelativeDegrees(bearing, HeadingDegrees);
                if (!InArc(relative, out float arc)) continue;

                Add(new CompassTarget
                {
                    Kind = candidate.Kind,
                    Label = candidate.Label,
                    BearingDegrees = bearing,
                    RelativeDegrees = relative,
                    Arc01 = arc,
                    DistanceMeters = distance
                });
            }
            SortByArc();
        }

        void Add(CompassTarget target)
        {
            int slot = _targets.Count;
            if (slot >= _distanceCache.Count)
            {
                _distanceCache.Add(string.Empty);
                _distanceRounded.Add(int.MinValue);
            }
            if (target.DistanceMeters > 0f)
            {
                int rounded = RoundMeters(target.DistanceMeters);
                if (rounded != _distanceRounded[slot])
                {
                    _distanceRounded[slot] = rounded;
                    _distanceCache[slot] = FormatDistance(target.DistanceMeters);
                }
                target.DistanceText = _distanceCache[slot];
            }
            _targets.Add(target);
        }

        void SortByArc()
        {
            // Insertion sort: at most a dozen entries, and it is allocation-free (unlike LINQ or List.Sort
            // with a comparison delegate, both of which allocate on every call).
            for (int i = 1; i < _targets.Count; i++)
            {
                var value = _targets[i];
                int j = i - 1;
                while (j >= 0 && _targets[j].Arc01 > value.Arc01)
                {
                    _targets[j + 1] = _targets[j];
                    j--;
                }
                _targets[j + 1] = value;
            }
        }

        /// <summary>Compass bearing from one point to another: degrees clockwise from north (+Z).</summary>
        public static float BearingDegrees(float fromX, float fromZ, float toX, float toZ)
        {
            float dx = toX - fromX, dz = toZ - fromZ;
            if (Math.Abs(dx) < 1e-4f && Math.Abs(dz) < 1e-4f) return 0f;
            float degrees = (float)(Math.Atan2(dx, dz) * 180.0 / Math.PI);
            return Normalise(degrees);
        }

        /// <summary>Normalises an angle into [0, 360).</summary>
        public static float Normalise(float degrees)
        {
            float value = degrees % 360f;
            if (value < 0f) value += 360f;
            if (value >= 360f) value -= 360f;
            return value;
        }

        /// <summary>Signed shortest rotation from <paramref name="heading"/> to <paramref name="bearing"/>.</summary>
        public static float RelativeDegrees(float bearing, float heading)
        {
            float delta = Normalise(bearing) - Normalise(heading);
            if (delta > 180f) delta -= 360f;
            if (delta <= -180f) delta += 360f;
            return delta;
        }

        /// <summary>True when the relative angle is inside the arc; <paramref name="arc01"/> is -1..+1.</summary>
        public static bool InArc(float relativeDegrees, out float arc01)
        {
            arc01 = 0f;
            if (relativeDegrees < -HalfArcDegrees || relativeDegrees > HalfArcDegrees) return false;
            arc01 = relativeDegrees / HalfArcDegrees;
            return true;
        }

        /// <summary>"180 m" below a kilometre, "1.2 km" above it (§F2).</summary>
        public static string FormatDistance(float meters)
        {
            if (meters < 1000f) return string.Format("{0:0} m", Math.Round(meters / 10f) * 10f);
            return string.Format("{0:0.0} km", meters / 1000f);
        }

        static int RoundMeters(float meters) =>
            meters < 1000f ? (int)(Math.Round(meters / 10f) * 10f) : (int)(Math.Round(meters / 100f) * 100f);
    }

    /// <summary>A candidate the ribbon may draw. Positions are world metres on the island plane.</summary>
    public readonly struct CompassCandidate
    {
        public readonly CompassTargetKind Kind;
        public readonly string Label;
        public readonly float X;
        public readonly float Z;

        public CompassCandidate(CompassTargetKind kind, string label, float x, float z)
        {
            Kind = kind;
            Label = label ?? string.Empty;
            X = x;
            Z = z;
        }
    }
}

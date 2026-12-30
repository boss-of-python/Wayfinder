using System;

namespace Wayfinder.Simulation
{
    /// <summary>A cable vertex. Engine-free so the geometry can be tested without a scene.</summary>
    public struct CablePoint
    {
        public float X;
        public float Y;
        public float Z;

        public CablePoint(float x, float y, float z)
        {
            X = x;
            Y = y;
            Z = z;
        }
    }

    /// <summary>
    /// Cable geometry for the visible winch line (Phase F1). Engine-free: it fills a caller-owned
    /// <see cref="CablePoint"/> buffer and allocates nothing, so a per-frame line-renderer update
    /// costs zero garbage. <c>WinchCableView</c> converts the points to <c>Vector3</c>.
    ///
    /// The shape is a parabola whose sag is scaled by the *slack* that is left: a cable at zero
    /// tension hangs in a loop, and as tension approaches 1 it straightens into the load line. That is
    /// what a real winch cable does between "spooled loosely" and "pulling".
    /// </summary>
    public static class WinchCableMath
    {
        /// <summary>Points used by default: 12 segments = 13 points (§F1 asks for 10–14).</summary>
        public const int DefaultSegments = 12;
        /// <summary>Points a buffer needs for <c>segments</c> segments.</summary>
        public static int PointsFor(int segments) => Math.Max(2, segments) + 1;

        /// <summary>Sag at full slack, as a fraction of the span.</summary>
        public const float MaxSagFraction = 0.14f;
        /// <summary>Sag never exceeds this, however long the cable is (metres).</summary>
        public const float MaxSagMeters = 1.2f;
        /// <summary>A slack cable may reach this far above the ground, never lower (metres).</summary>
        public const float GroundClearanceMeters = 0.05f;
        /// <summary>Tension above which the cable reads as a warning (amber).</summary>
        public const float WarningTension01 = 0.8f;
        /// <summary>Line width at zero and full tension (metres).</summary>
        public const float SlackWidthMeters = 0.035f;
        public const float TautWidthMeters = 0.06f;

        /// <summary>
        /// Writes <see cref="PointsFor"/> points from the fairlead to the anchor into
        /// <paramref name="buffer"/> and returns how many were written (0 when the buffer is too
        /// small — the caller keeps its last frame rather than throwing mid-update).
        /// </summary>
        public static int ComputePoints(
            CablePoint fairlead, CablePoint anchor, float tension01, CablePoint[] buffer,
            int segments = DefaultSegments)
        {
            if (buffer == null) return 0;
            int count = PointsFor(segments);
            if (buffer.Length < count) return 0;

            float t = Clamp01(tension01);
            float dx = anchor.X - fairlead.X, dy = anchor.Y - fairlead.Y, dz = anchor.Z - fairlead.Z;
            float length = (float)Math.Sqrt(dx * dx + dy * dy + dz * dz);
            float sag = Math.Min(MaxSagMeters, length * MaxSagFraction) * (1f - t);

            for (int i = 0; i < count; i++)
            {
                float u = i / (float)(count - 1);
                float y = fairlead.Y + dy * u;
                // Parabolic droop: zero at both ends, deepest in the middle.
                y -= 4f * u * (1f - u) * sag;
                if (y < GroundClearanceMeters) y = GroundClearanceMeters;
                buffer[i] = new CablePoint(fairlead.X + dx * u, y, fairlead.Z + dz * u);
            }
            return count;
        }

        /// <summary>Line width at a given tension: a slack cable reads thinner than a loaded one.</summary>
        public static float WidthFor(float tension01) =>
            SlackWidthMeters + (TautWidthMeters - SlackWidthMeters) * Clamp01(tension01);

        static float Clamp01(float value) => value < 0f ? 0f : value > 1f ? 1f : value;
    }
}

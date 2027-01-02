using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>One laid-down tyre mark, in world space.</summary>
    public struct TireMark
    {
        public float X;
        public float Y;
        public float Z;
        public float YawDegrees;
        public float Width;
        public float Length;
        /// <summary>Which material batch this print is drawn in (mud, sand, snow or soil).</summary>
        public TrackClass Class;
        /// <summary>When the print was laid, in the caller's own clock (Unity's <c>Time.time</c>).</summary>
        public float Stamp;
        /// <summary>How long it lasts, in seconds; see <see cref="TireTrackRules.LifetimeSecondsFor"/>.</summary>
        public float Lifetime;
    }

    /// <summary>
    /// Fixed-size ring buffer of tyre marks (§F3). It never grows: once full, the oldest mark is simply
    /// overwritten, which is exactly what a fading trail should do. <see cref="CopyTo"/> fills a caller-owned
    /// array, so a frame's work allocates nothing.
    /// </summary>
    public sealed class TireTrackBuffer
    {
        TireMark[] _marks = Array.Empty<TireMark>();
        int _head;
        int _count;

        public int Capacity => _marks.Length;
        public int Count => _count;
        /// <summary>Total marks emitted since the last <see cref="Clear"/>.</summary>
        public int Written { get; private set; }
        /// <summary>Emissions the rules refused (wrong surface, too slow, too close).</summary>
        public int Rejected { get; private set; }

        /// <summary>Resizes and empties the buffer. Zero disables it entirely (LEVEL 0, battery-low).</summary>
        public void Resize(int capacity)
        {
            capacity = Math.Max(0, capacity);
            if (capacity == _marks.Length) return;
            _marks = capacity == 0 ? Array.Empty<TireMark>() : new TireMark[capacity];
            _head = 0;
            _count = 0;
        }

        public void Clear()
        {
            _head = 0;
            _count = 0;
            Written = 0;
            Rejected = 0;
            Array.Clear(_marks, 0, _marks.Length);
        }

        /// <summary>
        /// Emits a mark if the rules allow it. <paramref name="groundY"/> is the terrain height under the wheel;
        /// the buffer adds the surface offset itself so no caller can forget it.
        /// </summary>
        public bool TryEmit(float x, float groundY, float z, float yawDegrees, SurfaceType surface, float speed,
            float travelledMeters) =>
            TryEmit(x, groundY, z, yawDegrees, surface, speed, travelledMeters, nowSeconds: 0f);

        /// <summary>
        /// The same emission with the caller's clock, so the print can age. The view passes <c>Time.time</c>; a test
        /// passes whatever it likes, which is how the taper is proved without a running game.
        /// </summary>
        public bool TryEmit(float x, float groundY, float z, float yawDegrees, SurfaceType surface, float speed,
            float travelledMeters, float nowSeconds)
        {
            if (_marks.Length == 0 || !TireTrackRules.ShouldEmit(travelledMeters, surface, speed))
            {
                Rejected++;
                return false;
            }

            _marks[_head] = new TireMark
            {
                X = x,
                Y = groundY + TireTrackRules.SurfaceOffsetMeters,
                Z = z,
                YawDegrees = yawDegrees,
                // The ground decides the print: sand spreads widest, snow is long and sharp, grass barely marks.
                Width = TireTrackRules.WidthFor(surface),
                Length = TireTrackRules.LengthFor(surface),
                Class = TireTrackRules.ClassFor(surface),
                Stamp = nowSeconds,
                Lifetime = TireTrackRules.LifetimeFor(surface)
            };
            _head = (_head + 1) % _marks.Length;
            if (_count < _marks.Length) _count++;
            Written++;
            return true;
        }

        /// <summary>
        /// Copies the live marks oldest-first with their width already tapered for age at <paramref name="nowSeconds"/>,
        /// and drops the ones that have expired. A frame therefore draws a trail that fades out behind the rig instead
        /// of a ribbon that ends at the buffer's oldest slot.
        /// </summary>
        public int CopyTo(TireMark[] destination, float nowSeconds)
        {
            if (destination == null || _marks.Length == 0 || _count == 0) return 0;
            int count = Math.Min(_count, destination.Length);
            int start = (_head - _count + _marks.Length) % _marks.Length;
            int written = 0;
            for (int i = 0; i < count; i++)
            {
                var mark = _marks[(start + i) % _marks.Length];
                float scale = TireTrackRules.AgeScaleForLifetime(nowSeconds - mark.Stamp, mark.Lifetime);
                if (scale <= 0.02f) continue;        // expired: not drawn, not counted
                mark.Width *= scale;
                mark.Length *= scale;
                destination[written++] = mark;
            }
            return written;
        }

        /// <summary>Copies the live marks oldest-first. Returns how many were written into the destination.</summary>
        public int CopyTo(TireMark[] destination)
        {
            if (destination == null || _marks.Length == 0 || _count == 0) return 0;
            int count = Math.Min(_count, destination.Length);
            int start = (_head - _count + _marks.Length) % _marks.Length;
            for (int i = 0; i < count; i++)
                destination[i] = _marks[(start + i) % _marks.Length];
            return count;
        }
    }
}

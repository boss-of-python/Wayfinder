using System;

namespace Wayfinder.Core
{
    /// <summary>
    /// Tilt steering from a gravity vector (hotfix, Bug 6). Extracted so the one thing that went wrong cannot
    /// go wrong again: <see cref="AngleDegrees"/> expects an <b>acceleration</b> (m/s²), never an angular
    /// velocity. Feeding a gyroscope's rad/s into an Atan2 gives arbitrary steering the moment the phone turns.
    /// </summary>
    public static class TiltSteerMath
    {
        /// <summary>Device roll in degrees; positive rolls right. <paramref name="gravityY"/> points down (-9.81).</summary>
        public static float AngleDegrees(float gravityX, float gravityY) =>
            (float)(Math.Atan2(gravityX, Math.Max(0.01d, -gravityY)) * 57.2957795);

        /// <summary>2° dead zone, ±22° full lock (§3.1). Returns -1..1.</summary>
        public static float SteerFromGravity(float gravityX, float gravityY)
        {
            float raw = AngleDegrees(gravityX, gravityY);
            float deadzoned = Math.Abs(raw) < 2f ? 0f : raw;
            return (float)Math.Clamp(deadzoned / 22.0, -1.0, 1.0);
        }
    }
}

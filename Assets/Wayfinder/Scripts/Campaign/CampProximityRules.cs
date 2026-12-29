using System;

namespace Wayfinder.Campaign
{
    /// <summary>
    /// §12.2 / ISS-028 (KI-028): how close a vehicle must be for a camp deposit to
    /// commit. Engine-free so the rule is testable without a scene, and shared by the
    /// session validation and the field prompt that offers the action.
    ///
    /// The radius is the camp socket's own content radius (§ vertical_slice.json,
    /// 8 m) plus a small allowance for the vehicle's length, so a rig that is
    /// physically touching the camp ring is not rejected by a metre. Camps authored
    /// without a socket radius (the mainland camps.json entries) use
    /// <see cref="DefaultRadiusMeters"/>.
    /// </summary>
    public static class CampProximityRules
    {
        /// <summary>Radius used when the content declares none.</summary>
        public const float DefaultRadiusMeters = 12f;
        /// <summary>Allowance for the vehicle's own length/width overhanging the ring.</summary>
        public const float VehicleSlackMeters = 2f;

        /// <summary>Deposit radius for a camp, given its content radius (0 = unspecified).</summary>
        public static float RadiusFor(float contentRadiusMeters) =>
            contentRadiusMeters > 0f ? contentRadiusMeters + VehicleSlackMeters : DefaultRadiusMeters;

        public static bool IsWithin(float dx, float dz, float radiusMeters) =>
            dx * dx + dz * dz <= radiusMeters * radiusMeters;

        public static float Distance(float ax, float az, float bx, float bz)
        {
            float dx = bx - ax, dz = bz - az;
            return (float)Math.Sqrt(dx * dx + dz * dz);
        }

        /// <summary>The refusal text a player sees; never mentions coordinates.</summary>
        public static string OutOfRangeDetail(string campId, float distanceMeters, float radiusMeters) =>
            $"camp '{campId}' is {distanceMeters:0} m away — drive within {radiusMeters:0} m to deposit";
    }
}

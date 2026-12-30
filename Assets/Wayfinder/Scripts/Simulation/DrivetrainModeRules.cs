using System;
using Wayfinder.Core;

namespace Wayfinder.Simulation
{
    /// <summary>
    /// The three switches an off-road rig actually has: all-wheel drive (4H), low gear (4L) and a
    /// locked differential. Engine-free on purpose — the HUD, the powertrain, the fuel model and
    /// the tests all read the numbers from here instead of each carrying their own copy (§4.3).
    /// </summary>
    public struct DrivetrainState
    {
        public bool Awd;
        public bool LowGear;
        public bool DiffLock;

        public DrivetrainState(bool awd, bool lowGear, bool diffLock)
        {
            Awd = awd;
            LowGear = lowGear;
            DiffLock = diffLock;
        }

        /// <summary>The shipped baseline: two-wheel drive, high range, open diffs.</summary>
        public static DrivetrainState TwoWheelDrive => default;

        public bool Any => Awd || LowGear || DiffLock;

        public override string ToString() =>
            $"{(Awd ? "4H" : "2H")}{(LowGear ? " 4L" : string.Empty)}{(DiffLock ? " LOCK" : string.Empty)}";
    }

    /// <summary>
    /// Drivetrain maths (Phase F1). Everything here is deterministic and engine-free so the
    /// behaviour can be asserted in EditMode without a scene, a Rigidbody or a wheel collider.
    ///
    /// Two honest modelling notes:
    /// <list type="bullet">
    /// <item>The shipped rig is already modelled with torque reaching every grounded wheel (see
    /// <see cref="Powertrain.SplitAwdTorque"/>), which is what the physics always did. So <b>4H does
    /// not add drive wheels</b> — it locks the centre split and buys low-grip torque that an open
    /// differential would waste on the spinning wheel, at an 8% fuel cost. Anything else would
    /// have silently changed the default (2H) handling of every existing save and test.</item>
    /// <item>Low gear multiplies the wheel torque by <see cref="LowGearTorqueMultiplier"/> and caps
    /// the rig at <see cref="LowGearTopSpeedKph"/>. The old <c>Powertrain.LowRangeRatio</c> of 1.8
    /// was dead code — nothing ever called <c>SetLowRange</c> — so replacing it changes no shipped
    /// behaviour.</item>
    /// </list>
    /// </summary>
    public static class DrivetrainModeRules
    {
        /// <summary>Fuel burn of 4H relative to 2H (§F1).</summary>
        public const float AwdFuelMultiplier = 1.08f;
        /// <summary>Extra fuel burn of a locked differential (§F1).</summary>
        public const float DiffLockFuelMultiplier = 1.06f;
        /// <summary>Low-range wheel-torque multiplier (§F1).</summary>
        public const float LowGearTorqueMultiplier = 1.45f;
        /// <summary>Low-range top speed; the powertrain cuts torque above it (§F1).</summary>
        public const float LowGearTopSpeedKph = 24f;
        /// <summary>A locked diff costs steering lock: the tyres scrub instead of turning (§F1).</summary>
        public const float DiffLockSteerScale = 0.85f;
        /// <summary>4H torque bonus on loose ground (mud, sand, gravel, snow, grass).</summary>
        public const float AwdLooseGroundTorqueScale = 1.12f;
        /// <summary>Low gear on a descent: engine braking is this much stronger (§F1).</summary>
        public const float LowGearDescentBrakeScale = 1.6f;
        /// <summary>Descents steeper than this (positive degrees, downhill) count as a descent.</summary>
        public const float DescentSlopeDegrees = 5f;
        /// <summary>Below this speed the rig counts as bogged for the casual auto-assist.</summary>
        public const float BoggedSpeedKph = 4f;
        /// <summary>How long the rig must stay bogged before auto-assist engages 4H/4L.</summary>
        public const float AutoEngageSeconds = 1.2f;
        /// <summary>Slip severity (0..1, see <see cref="FuelModel.SlipSeverity"/>) that counts as bogged.</summary>
        public const float BoggedSlipSeverity = 0.35f;

        /// <summary>Ground the 4H bonus applies to: anything that is not sealed road or ice.</summary>
        public static bool IsLooseGround(SurfaceType surface)
        {
            switch (surface)
            {
                case SurfaceType.Grass:
                case SurfaceType.PackedDirt:
                case SurfaceType.Gravel:
                case SurfaceType.Sand:
                case SurfaceType.Rock:
                case SurfaceType.ShallowMud:
                case SurfaceType.DeepMud:
                case SurfaceType.PackedSnow:
                    return true;
                default:
                    return false; // asphalt and ice: the diff that matters there is the driver's foot
            }
        }

        /// <summary>Low gear is a researched part (tier 07 engine work), not something the stock rig has.</summary>
        public static bool CanEngageLowGear(EffectiveVehicleStats stats) => stats != null && stats.LowRangeAvailable;

        /// <summary>A locked diff needs the tier 13 part — or, for casual players, the assist.</summary>
        public static bool CanEngageDiffLock(EffectiveVehicleStats stats, bool autoAssist) =>
            autoAssist || (stats != null && stats.DiffLockAvailable);

        /// <summary>
        /// Drops anything the rig cannot actually do: low gear without the part, a locked diff without
        /// the part or without 4H/4L (locking a diff with the front axle disengaged does nothing).
        /// </summary>
        public static DrivetrainState Sanitize(DrivetrainState requested, EffectiveVehicleStats stats, bool autoAssist)
        {
            var state = requested;
            if (state.LowGear && !CanEngageLowGear(stats)) state.LowGear = false;
            bool lockPossible = CanEngageDiffLock(stats, autoAssist) && (state.Awd || state.LowGear);
            if (state.DiffLock && !lockPossible) state.DiffLock = false;
            return state;
        }

        public static DrivetrainState ToggleAwd(DrivetrainState state, EffectiveVehicleStats stats, bool autoAssist)
        {
            state.Awd = !state.Awd;
            // Disengaging the front axle must not leave a locked diff behind.
            if (!state.Awd && !state.LowGear) state.DiffLock = false;
            return Sanitize(state, stats, autoAssist);
        }

        public static DrivetrainState ToggleLowGear(DrivetrainState state, EffectiveVehicleStats stats, bool autoAssist)
        {
            state.LowGear = !state.LowGear;
            if (!state.Awd && !state.LowGear) state.DiffLock = false;
            return Sanitize(state, stats, autoAssist);
        }

        public static DrivetrainState ToggleDiffLock(DrivetrainState state, EffectiveVehicleStats stats, bool autoAssist)
        {
            state.DiffLock = !state.DiffLock;
            if (state.DiffLock && !state.Awd && !state.LowGear) state.Awd = true; // lock implies a driven front axle
            return Sanitize(state, stats, autoAssist);
        }

        /// <summary>Everything the drivetrain costs and gives, in one place.</summary>
        public static float FuelMultiplier(in DrivetrainState state)
        {
            float multiplier = 1f;
            if (state.Awd) multiplier *= AwdFuelMultiplier;
            if (state.DiffLock) multiplier *= DiffLockFuelMultiplier;
            return multiplier;
        }

        /// <summary>Torque multiplier the powertrain applies (low range). 2H/4H in high range is exactly 1.</summary>
        public static float TorqueMultiplier(in DrivetrainState state) =>
            state.LowGear ? LowGearTorqueMultiplier : 1f;

        /// <summary>Extra drive torque on loose ground when the centre split is locked (4H).</summary>
        public static float LooseGroundTorqueScale(in DrivetrainState state, SurfaceType surface) =>
            state.Awd && IsLooseGround(surface) ? AwdLooseGroundTorqueScale : 1f;

        /// <summary>Top speed cap in km/h, or 0 when no cap applies.</summary>
        public static float SpeedCapKph(in DrivetrainState state) => state.LowGear ? LowGearTopSpeedKph : 0f;

        /// <summary>Steering authority left after the drivetrain takes its share.</summary>
        public static float SteerScale(in DrivetrainState state) => state.DiffLock ? DiffLockSteerScale : 1f;

        /// <summary>Engine braking on a descent: low gear makes it bite harder, which is the point of 4L.</summary>
        public static float DescentBrakeScale(in DrivetrainState state, float downhillSlopeDegrees) =>
            state.LowGear && downhillSlopeDegrees >= DescentSlopeDegrees ? LowGearDescentBrakeScale : 1f;

        /// <summary>
        /// The casual safety net (§F1): a player who is not interested in drivetrain switches should not
        /// be stuck in a bog. Returns true once the rig has been slow and slipping long enough.
        /// </summary>
        public static bool ShouldAutoEngage(
            bool autoAssist, float speedKph, float slipSeverity, float boggedSeconds) =>
            autoAssist && boggedSeconds >= AutoEngageSeconds &&
            Math.Abs(speedKph) <= BoggedSpeedKph && slipSeverity >= BoggedSlipSeverity;

        /// <summary>The state auto-assist asks for when it fires: 4H in high range (4L caps the speed).</summary>
        public static DrivetrainState AutoAssistState(DrivetrainState current, EffectiveVehicleStats stats, bool autoAssist)
        {
            if (!autoAssist) return current; // the assist is opt-in: with it off, nothing engages by itself
            var wanted = current;
            wanted.Awd = true;
            return Sanitize(wanted, stats, autoAssist);
        }

        /// <summary>Human-readable switch state for the HUD and the journal; localized by the caller.</summary>
        public static string Describe(in DrivetrainState state)
        {
            if (!state.Any) return "2H";
            string text = state.Awd ? "4H" : "2H";
            if (state.LowGear) text += " · 4L";
            if (state.DiffLock) text += " · LOCK";
            return text;
        }
    }
}

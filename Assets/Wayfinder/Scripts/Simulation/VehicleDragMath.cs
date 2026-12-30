using System;
using Wayfinder.Core;

namespace Wayfinder.Simulation
{
    /// <summary>
    /// Every force that slows a coasting rig (hotfix, Bug 1/2/3). Engine-free, allocation-free and pure, so the
    /// calibration is unit-tested instead of being guessed at on a phone.
    ///
    /// Before this existed the truck had <b>no</b> opposing force at all: releasing Gas left motor torque at
    /// zero, brake torque at zero and linear damping at zero, and <see cref="SurfaceTable.RollingResistance"/>
    /// was never read anywhere. A 1,650 kg truck therefore glided until the player held Brake — the exact
    /// complaint from the Moto G45 playtest.
    /// </summary>
    public static class VehicleDragMath
    {
        /// <summary>Air density at sea level, kg/m³.</summary>
        public const float AirDensityKgM3 = 1.225f;
        /// <summary>Drag coefficient × frontal area, m². A boxy expedition 4×4.</summary>
        public const float DragCdA = 1.35f;
        /// <summary>Rigidbody damping floor; the aero model does the rest of the work.</summary>
        public const float BaselineLinearDamping = 0.04f;
        public const float BaselineAngularDamping = 0.15f;
        public const float GravityMs2 = 9.81f;

        /// <summary>Below this speed rolling resistance ramps to zero, so it can never reverse the truck.</summary>
        public const float RollingRampSpeedMs = 0.25f;
        /// <summary>No engine braking below this speed — the creep stopper takes over instead.</summary>
        public const float CoastMinSpeedMs = 0.25f;
        /// <summary>Speed under which the creep stopper holds the rig still.</summary>
        public const float CreepStopSpeedMs = 0.20f;
        /// <summary>Throttle/brake command under which the driver counts as coasting.</summary>
        public const float DemandDeadZone = 0.02f;
        public const float CreepDemandDeadZone = 0.01f;

        /// <summary>
        /// Coasting driveline drag per wheel, N·m, in high range. Calibrated so releasing the throttle at
        /// 40 km/h on flat packed dirt stops the rig in about eight seconds, with a longer glide on asphalt and
        /// a shorter one in mud.
        /// </summary>
        public const float CoastBrakeNmPerWheel = 170f;
        /// <summary>Low range multiplies the coasting brake — that is what low range is for.</summary>
        public const float LowGearCoastBrakeScale = 1.6f;
        /// <summary>Extra coasting brake at a 25° descent (linear from 1.0 to 1.5).</summary>
        public const float DescentCoastBrakeBonus = 0.5f;
        public const float DescentFullBonusDegrees = 25f;
        /// <summary>Coast braking tapers below this speed so the stop is smooth rather than a lurch.</summary>
        public const float CoastBrakeFullSpeedMs = 2f;
        public const float CoastBrakeMinTaper = 0.85f;
        /// <summary>Brake torque applied per wheel under 0.2 m/s to finish the stop crisply.</summary>
        public const float CreepStopBrakeTorqueNm = 60f;
        /// <summary>
        /// Static friction: below this the rig is stopped, not crawling. Without it the drag model leaves the
        /// truck inching forward at 0.1 m/s for seconds, which reads on a phone as "it never stops".
        /// </summary>
        public const float CoastStopSnapSpeedMs = 0.15f;

        /// <summary>Mud viscosity in N per (m/s) at full sink.</summary>
        public const float MudDragNsPerM = 220f;
        /// <summary>Water drag in N per (m/s² × metre of depth).</summary>
        public const float WaterDragCoefficient = 5.5f;
        /// <summary>Below this depth there is no meaningful hydrodynamic drag.</summary>
        public const float MinimumWaterDragDepthM = 0.05f;

        /// <summary>F_aero = ½ ρ CdA v². Quadratic in speed, as the real thing is.</summary>
        public static float AerodynamicDragNewtons(float speedMs)
        {
            float v = Math.Abs(speedMs);
            return 0.5f * AirDensityKgM3 * DragCdA * v * v;
        }

        /// <summary>F_roll = Crr · m · g, ramped to zero below <see cref="RollingRampSpeedMs"/>.</summary>
        public static float RollingResistanceNewtons(float rollingResistance, float massKg, float speedMs)
        {
            float crr = Math.Max(0f, rollingResistance);
            float mass = Math.Max(0f, massKg);
            return crr * mass * GravityMs2 * RollingRampFactor(speedMs);
        }

        /// <summary>0 at standstill, 1 at <see cref="RollingRampSpeedMs"/> and above.</summary>
        public static float RollingRampFactor(float speedMs) =>
            MathUtil.Clamp01(Math.Abs(speedMs) / RollingRampSpeedMs);

        /// <summary>Average Crr over the grounded wheels; falls back to packed dirt when nothing is grounded.</summary>
        public static float AverageRollingResistance(ReadOnlySpan<SurfaceType> surfaces, ReadOnlySpan<bool> grounded)
        {
            float sum = 0f;
            int n = 0;
            for (int i = 0; i < surfaces.Length && i < grounded.Length; i++)
            {
                if (!grounded[i]) continue;
                sum += SurfaceTable.Get(surfaces[i]).RollingResistance;
                n++;
            }
            return n > 0 ? sum / n : SurfaceTable.Get(SurfaceType.PackedDirt).RollingResistance;
        }

        /// <summary>Viscous mud drag: grows with how deep the rig has sunk and with speed.</summary>
        public static float MudDragNewtons(float speedMs, float mudSinkFraction)
        {
            float sink = MathUtil.Clamp01(mudSinkFraction);
            if (sink <= 0f) return 0f;
            return sink * MudDragNsPerM * Math.Abs(speedMs);
        }

        /// <summary>Hydrodynamic drag once the water is deep enough to matter; quadratic in speed.</summary>
        public static float WaterDragNewtons(float speedMs, float waterDepthMeters)
        {
            float depth = Math.Max(0f, waterDepthMeters);
            if (depth <= MinimumWaterDragDepthM) return 0f;
            float v = Math.Abs(speedMs);
            return WaterDragCoefficient * depth * v * v;
        }

        /// <summary>Everything that pushes back on a rolling rig, in newtons.</summary>
        public static float TotalDragNewtons(float speedMs, float massKg, float rollingResistance,
            float mudSinkFraction, float waterDepthMeters) =>
            AerodynamicDragNewtons(speedMs) +
            RollingResistanceNewtons(rollingResistance, massKg, speedMs) +
            MudDragNewtons(speedMs, mudSinkFraction) +
            WaterDragNewtons(speedMs, waterDepthMeters);

        /// <summary>
        /// Coasting engine braking per driven wheel, in N·m: zero while the driver is on the throttle or the
        /// brake, zero at a standstill, gentle when rolling slowly, and harder in low range or on a descent.
        /// </summary>
        public static float CoastEngineBrakeNmPerWheel(float speedMs, float driveDemand, float brakeCommand,
            bool lowGear, float downhillDegrees)
        {
            float speed = Math.Abs(speedMs);
            if (speed <= CoastMinSpeedMs) return 0f;
            if (driveDemand > DemandDeadZone || brakeCommand > DemandDeadZone) return 0f;

            float gearScale = lowGear ? LowGearCoastBrakeScale : 1f;
            float descentScale = 1f + MathUtil.Clamp01(Math.Max(0f, downhillDegrees) / DescentFullBonusDegrees)
                                       * DescentCoastBrakeBonus;
            float taper = MathUtil.Clamp(speed / CoastBrakeFullSpeedMs, CoastBrakeMinTaper, 1f);
            return CoastBrakeNmPerWheel * gearScale * descentScale * taper;
        }

        /// <summary>The last few centimetres of a stop: a firm, brief brake so the rig does not creep forever.</summary>
        public static float CreepStopBrakeNmPerWheel(float speedMs, float driveDemand, float brakeCommand)
        {
            if (Math.Abs(speedMs) > CreepStopSpeedMs) return 0f;
            if (driveDemand > CreepDemandDeadZone || brakeCommand > DemandDeadZone) return 0f;
            return CreepStopBrakeTorqueNm;
        }

        /// <summary>
        /// Signed forward pitch: positive when the nose points downhill, negative when climbing, and exactly
        /// zero on a pure side-slope. This is the value 4L descent braking must use — the old code measured
        /// side-roll, so the low range bit on a camber and never on a real hill (Bug 2).
        /// </summary>
        public static float ForwardDownhillDegrees(float forwardY)
        {
            float y = MathUtil.Clamp(forwardY, -1f, 1f);
            return (float)(Math.Asin(-y) * 57.2957795);
        }

        /// <summary>
        /// One integration step of a coasting rig, in m/s. Pure: used by the calibration test, and it is the
        /// same arithmetic the controller hands to the rigidbody. It can never return a negative speed, so a
        /// coasting truck cannot reverse.
        /// </summary>
        public static float CoastSpeedAfterStep(float speedMs, float massKg, float rollingResistance,
            float mudSinkFraction, float waterDepthMeters, float engineBrakeTotalNm, float wheelRadiusM,
            float deltaSeconds)
        {
            if (speedMs <= 0f || massKg <= 0f || deltaSeconds <= 0f) return 0f;
            float drag = TotalDragNewtons(speedMs, massKg, rollingResistance, mudSinkFraction, waterDepthMeters);
            float brakeForce = engineBrakeTotalNm / Math.Max(0.05f, wheelRadiusM);
            float deceleration = (drag + brakeForce) / massKg;
            float next = Math.Max(0f, speedMs - deceleration * deltaSeconds);
            // Static friction finishes the job: a coasting rig stops, it does not creep.
            return next < CoastStopSnapSpeedMs ? 0f : next;
        }
    }
}

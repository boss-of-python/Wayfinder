using System;
using Wayfinder.Core;

namespace Wayfinder.World
{
    /// <summary>The four gaits a land animal can be in, chosen from its ground speed.</summary>
    public enum WildlifeGait
    {
        Idle = 0,
        Walk = 1,
        Trot = 2,
        Gallop = 3
    }

    /// <summary>
    /// The pose an animal should take this frame, in degrees and metres. Pure data: the view turns it into a
    /// transform, and the tests pin its shape without needing an engine.
    /// </summary>
    public struct LandPosture
    {
        /// <summary>Head pitch: negative is head down (grazing), positive is head up (alert).</summary>
        public float HeadPitchDeg;
        /// <summary>Head yaw: side-to-side nibbling while grazing, and the look-around while alert.</summary>
        public float HeadYawDeg;
        /// <summary>Body pitch, driven by the gait phase (nose dips on each footfall when trotting or galloping).</summary>
        public float BodyPitchDeg;
        /// <summary>Vertical body bob from the gait, 0 at the lowest point of the stride.</summary>
        public float BodyBobMeters;
        /// <summary>Tail swing in degrees; small idle flick, larger in flight.</summary>
        public float TailAngleDeg;
        /// <summary>Breathing scale around 1.0; the chest rises and falls slowly when idle.</summary>
        public float BreathScale;
    }

    /// <summary>
    /// Phase J: the lifelike-motion rules shared by land animals, birds and fish. Everything here is a pure function of
    /// its inputs (no engine, no allocation), so the gait, posture, flight and schooling maths can be tested directly.
    /// </summary>
    public static class WildlifeLifelikeRules
    {
        /// <summary>Walk below this ground speed (m/s); trot below <see cref="TrotMaxMps"/>; gallop above.</summary>
        public const float WalkMaxMps = 1.6f;
        public const float TrotMaxMps = 4.5f;
        /// <summary>Below this the animal is standing still.</summary>
        public const float IdleMps = 0.05f;

        /// <summary>Dawn and dusk are the two activity peaks, at 06:00 and 18:00 of the 24-hour day.</summary>
        public const float DawnPeak01 = 0.25f;
        public const float DuskPeak01 = 0.75f;
        public const float PeakWidth01 = 0.06f;

        /// <summary>Activity below this makes a herd rest.</summary>
        public const float RestActivityThreshold = 0.35f;
        /// <summary>Shelter above this makes a herd lie up rather than graze.</summary>
        public const float ShelterRestThreshold = 0.6f;

        /// <summary>Rain intensity (0..1) at which animals start seeking cover, and where they are fully sheltered.</summary>
        public const float ShelterRainStart01 = 0.55f;
        public const float ShelterRainFull01 = 0.85f;
        /// <summary>Wind above this (m/s) adds to the urge to shelter.</summary>
        public const float ShelterWindStartMps = 12f;
        public const float ShelterWindFullMps = 20f;

        /// <summary>A lit, moving vehicle startles land animals inside this radius, as a honk does.</summary>
        public const float HeadlightStartleMeters = 30f;

        /// <summary>Stamina: a flight costs exertion; at <see cref="MaxExertionSeconds"/> the animal is exhausted.</summary>
        public const float MaxExertionSeconds = 6f;
        public const float ExertionRecoveryPerSecond = 0.5f;
        /// <summary>After exhaustion the animal cannot bolt again until this cooldown runs out.</summary>
        public const float ExhaustionCooldownSeconds = 5f;

        public const float ThirstPerSecond = 1f / 150f;
        public const float ThirstDrinkAt01 = 0.6f;
        public const float DrinkSeconds = 5f;
        public const float DrinkReachMeters = 1.5f;

        /// <summary>Boids: separation inside this radius, alignment and cohesion across <see cref="BoidNeighbourMeters"/>.</summary>
        public const float BoidSeparationMeters = 1.6f;
        public const float BoidNeighbourMeters = 6f;
        public const float BoidSeparationWeight = 1.6f;
        public const float BoidAlignmentWeight = 0.8f;
        public const float BoidCohesionWeight = 0.6f;

        /// <summary>Bird flap duty: the beat fraction of a cycle, from gliding (low) to climbing hard (high).</summary>
        public const float GlideDuty01 = 0.35f;
        public const float ClimbDuty01 = 0.9f;
        public const float FlapAmplitudeDeg = 38f;
        public const float GlideWingDihedralDeg = 6f;
        public const float MaxBankDeg = 40f;
        public const float Gravity = 9.81f;

        /// <summary>Fish body wave: amplitude at the head (in body lengths) and growth toward the tail.</summary>
        public const float FishWaveHeadAmplitude = 0.02f;
        public const float FishWaveTailAmplitude = 0.2f;

        /// <summary>Smooth 0..1 ramp between <paramref name="edge0"/> and <paramref name="edge1"/>.</summary>
        public static float Smooth(float edge0, float edge1, float x)
        {
            if (edge1 <= edge0) return x >= edge1 ? 1f : 0f;
            float t = MathUtil.Clamp01((x - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static float Gauss(float x, float centre, float width)
        {
            float d = (x - centre) / width;
            return (float)Math.Exp(-0.5 * d * d);
        }

        /// <summary>
        /// How active the wildlife is at a given time of day, 0..1. Dawn and dusk are the peaks; midday is a middling
        /// plateau; night is the floor. <paramref name="dayFraction"/> is the 24-hour day as 0..1 (0 = midnight).
        /// </summary>
        public static float ActivityFor(float dayFraction)
        {
            if (float.IsNaN(dayFraction) || float.IsInfinity(dayFraction)) dayFraction = 0.5f;
            float f = dayFraction - (float)Math.Floor(dayFraction);
            float daylight = Smooth(0.2f, 0.3f, f) * (1f - Smooth(0.7f, 0.8f, f));
            float baseline = 0.18f + 0.22f * daylight;
            float peak = Math.Max(Gauss(f, DawnPeak01, PeakWidth01), Gauss(f, DuskPeak01, PeakWidth01));
            return MathUtil.Clamp01(baseline + 0.6f * peak);
        }

        /// <summary>
        /// How strongly the herd wants cover, 0..1. Heavy rain is the main driver; strong wind adds a little.
        /// </summary>
        public static float ShelterFor(float precipitation01, float windMps)
        {
            if (float.IsNaN(precipitation01) || float.IsNaN(windMps)) return 0f;
            float rain = Smooth(ShelterRainStart01, ShelterRainFull01, MathUtil.Clamp01(precipitation01));
            float wind = 0.3f * Smooth(ShelterWindStartMps, ShelterWindFullMps, Math.Abs(windMps));
            return MathUtil.Clamp01(rain + wind);
        }

        /// <summary>Gait from ground speed. Standing, walking, trotting, galloping.</summary>
        public static WildlifeGait GaitFor(float speedMps)
        {
            float s = Math.Abs(speedMps);
            if (s < IdleMps) return WildlifeGait.Idle;
            if (s < WalkMaxMps) return WildlifeGait.Walk;
            if (s < TrotMaxMps) return WildlifeGait.Trot;
            return WildlifeGait.Gallop;
        }

        /// <summary>Footfall cadence (strides per second) rising with speed, so the legs turn over faster when faster.</summary>
        public static float CadenceHzFor(float speedMps)
        {
            float s = Math.Abs(speedMps);
            return MathUtil.Clamp(0.5f + 0.38f * s, 0.5f, 3.2f);
        }

        /// <summary>Vertical bob amplitude for a gait, metres. Bigger strides bounce harder.</summary>
        public static float BobAmplitudeFor(WildlifeGait gait)
        {
            switch (gait)
            {
                case WildlifeGait.Walk: return 0.012f;
                case WildlifeGait.Trot: return 0.03f;
                case WildlifeGait.Gallop: return 0.06f;
                default: return 0f;
            }
        }

        /// <summary>
        /// Bob from the gait phase. Two footfalls per stride, so it is a 0..amplitude rise and fall at twice the stride
        /// rate, and it is exactly zero at the phase where the body is lowest.
        /// </summary>
        public static float GaitBobMeters(WildlifeGait gait, float stridePhase01)
        {
            float amp = BobAmplitudeFor(gait);
            float c = (float)Math.Cos(stridePhase01 * Math.PI * 4.0);
            return amp * 0.5f * (1f - c);
        }

        /// <summary>Body pitch from the gait phase: the nose dips on each footfall while trotting or galloping.</summary>
        public static float GaitPitchDeg(WildlifeGait gait, float stridePhase01)
        {
            float amp;
            switch (gait)
            {
                case WildlifeGait.Walk: amp = 0.8f; break;
                case WildlifeGait.Trot: amp = 2.5f; break;
                case WildlifeGait.Gallop: amp = 5f; break;
                default: return 0f;
            }
            return amp * (float)Math.Sin(stridePhase01 * Math.PI * 4.0);
        }

        /// <summary>
        /// Full posture for a land animal. Grazing nibbles the head side to side, alert lifts it and looks around,
        /// resting lowers the whole body, and breathing and the tail idle on the animal's own phase so a herd never
        /// moves in lockstep.
        /// </summary>
        public static LandPosture PostureFor(in LandAnimal animal, float timeSeconds, float activity01)
        {
            var gait = GaitFor(animal.SpeedMps);
            float alert = MathUtil.Clamp01(animal.Alert01);
            float rest = MathUtil.Clamp01(animal.Rest01);
            float grazing = animal.Behaviour == LandAnimalBehaviour.Grazing ? 1f : 0f;
            float phase = animal.GrazingPhase;

            var p = new LandPosture();
            // Head down to the grass, with a slow dip and a quicker side-to-side nibble.
            float dip = -(34f + 10f * (float)Math.Sin(timeSeconds * 0.9f + phase));
            float nibble = 7f * (float)Math.Sin(timeSeconds * 2.6f + phase);
            p.HeadPitchDeg = dip * grazing * (1f - alert) + 14f * alert - 18f * rest;
            p.HeadYawDeg = nibble * grazing * (1f - alert) + 14f * (float)Math.Sin(timeSeconds * 0.8f + phase) * alert;

            p.BodyPitchDeg = GaitPitchDeg(gait, animal.StridePhase) - 6f * rest;
            p.BodyBobMeters = GaitBobMeters(gait, animal.StridePhase);

            float flight = MathUtil.Clamp01(animal.Flee01);
            p.TailAngleDeg = 8f * (float)Math.Sin(timeSeconds * 1.7f + phase) + 32f * flight;

            // Lying up breathes slower and calmer than standing; activity deepens the breath a little.
            float breathRate = 2.2f - 0.9f * rest;
            float breathDepth = 0.012f + 0.01f * activity01;
            p.BreathScale = 1f + breathDepth * (float)Math.Sin(timeSeconds * breathRate + phase);
            return p;
        }

        /// <summary>
        /// Flap duty for a bird: the fraction of each wing cycle spent beating. A bird gliding on a thermal beats little;
        /// one climbing hard, or one startled off a perch, beats most of the cycle.
        /// </summary>
        public static float FlapDutyFor(float climb01, float startle01)
        {
            float c = MathUtil.Clamp01(Math.Max(climb01, startle01));
            return GlideDuty01 + (ClimbDuty01 - GlideDuty01) * c;
        }

        /// <summary>
        /// Wing roll in degrees at a given point of the wing cycle. While beating, the wing sweeps through one full
        /// down-and-up stroke; while gliding it holds a shallow dihedral. Continuous at the handover.
        /// </summary>
        public static float WingAngleDeg(float cyclePhase01, float duty01)
        {
            float phase = cyclePhase01 - (float)Math.Floor(cyclePhase01);
            float duty = MathUtil.Clamp(duty01, 0.01f, 1f);
            if (phase >= duty) return GlideWingDihedralDeg;
            // The beat swings around the glide dihedral, so the wing leaves and rejoins the glide without a snap.
            return GlideWingDihedralDeg + FlapAmplitudeDeg * (float)Math.Sin(phase / duty * Math.PI * 2.0);
        }

        /// <summary>
        /// Banked turn from the turn rate, using the coordinated-turn relation tan(bank) = v·ω / g. A bird that is not
        /// turning stays level, and the sign follows the direction of the turn. Clamped to <see cref="MaxBankDeg"/>.
        /// </summary>
        public static float BankDegFor(float turnRateRadPerSec, float speedMps)
        {
            float bank = (float)Math.Atan(speedMps * turnRateRadPerSec / Gravity) * RadToDeg;
            return MathUtil.Clamp(bank, -MaxBankDeg, MaxBankDeg);
        }

        const float RadToDeg = 180f / (float)Math.PI;

        /// <summary>
        /// Lateral offset of one point on a swimming fish, in body lengths. A travelling wave runs head to tail, and
        /// its amplitude grows toward the tail, which is what makes a fish read as sinuous rather than rolling.
        /// <paramref name="bodyT01"/> is 0 at the snout and 1 at the tail tip.
        /// </summary>
        public static float FishBodyWave(float swimPhase01, float bodyT01)
        {
            float t = MathUtil.Clamp01(bodyT01);
            float amp = FishWaveHeadAmplitude + (FishWaveTailAmplitude - FishWaveHeadAmplitude) * t * t;
            float phase = swimPhase01 - (float)Math.Floor(swimPhase01);
            return amp * (float)Math.Sin((phase - t) * Math.PI * 2.0);
        }

        /// <summary>
        /// Boids steering for one member of a flock. Separation pushes away from crowding neighbours, alignment
        /// matches their heading, and cohesion drifts toward their centre. Inputs are parallel arrays (positions and
        /// unit heading vectors) supplied by the caller, so nothing is allocated. Output is unnormalised; the caller
        /// turns it into a heading.
        /// </summary>
        public static void BoidSteer(float[] xs, float[] zs, float[] hx, float[] hz, int count, int self,
            out float steerX, out float steerZ)
        {
            steerX = 0f;
            steerZ = 0f;
            if (count <= 1 || self < 0 || self >= count) return;

            float sepX = 0f, sepZ = 0f;
            float alignX = 0f, alignZ = 0f;
            float centreX = 0f, centreZ = 0f;
            int neighbours = 0;
            float px = xs[self], pz = zs[self];
            for (int j = 0; j < count; j++)
            {
                if (j == self) continue;
                float dx = px - xs[j], dz = pz - zs[j];
                float d2 = dx * dx + dz * dz;
                if (d2 > BoidNeighbourMeters * BoidNeighbourMeters) continue;
                neighbours++;
                alignX += hx[j];
                alignZ += hz[j];
                centreX += xs[j];
                centreZ += zs[j];
                if (d2 < BoidSeparationMeters * BoidSeparationMeters && d2 > 1e-6f)
                {
                    // Nearer neighbours push harder.
                    float d = (float)Math.Sqrt(d2);
                    float push = (BoidSeparationMeters - d) / d;
                    sepX += dx * push;
                    sepZ += dz * push;
                }
            }
            if (neighbours == 0) return;

            float inv = 1f / neighbours;
            // Alignment: steer toward the mean heading of the neighbours.
            float aX = alignX * inv - hx[self];
            float aZ = alignZ * inv - hz[self];
            // Cohesion: steer toward the neighbours' centre, with a pull that is gentle near the centre.
            float cX = centreX * inv - px;
            float cZ = centreZ * inv - pz;
            float cDist = (float)Math.Sqrt(cX * cX + cZ * cZ);
            float cohesion = cDist > 0.01f ? MathUtil.Clamp01(cDist / BoidNeighbourMeters) / cDist : 0f;

            steerX = sepX * BoidSeparationWeight + aX * BoidAlignmentWeight + cX * cohesion * BoidCohesionWeight;
            steerZ = sepZ * BoidSeparationWeight + aZ * BoidAlignmentWeight + cZ * cohesion * BoidCohesionWeight;
        }

        /// <summary>Fish body segments in the rendered chain (the body-wave mesh is built from this many rigid pieces).</summary>
        public const int FishSegmentCount = 4;
        /// <summary>Largest bend between two adjacent fish segments, radians.</summary>
        public const float FishSegmentMaxBendRad = 0.7f;

        /// <summary>
        /// Bend of one fish segment relative to the one in front of it, radians. Segment 0 is the head and does not bend.
        /// The bend is the slope of the travelling body wave between the two joints, so the chain follows the same
        /// sinuous curve <see cref="FishBodyWave"/> describes.
        /// </summary>
        public static float FishSegmentBendRad(float swimPhase01, int segment, int segments)
        {
            if (segments <= 1 || segment <= 0 || segment >= segments) return 0f;
            float t0 = (segment - 1) / (float)segments;
            float t1 = segment / (float)segments;
            float dw = FishBodyWave(swimPhase01, t1) - FishBodyWave(swimPhase01, t0);
            float bend = (float)Math.Atan(dw * segments);
            return MathUtil.Clamp(bend, -FishSegmentMaxBendRad, FishSegmentMaxBendRad);
        }

        /// <summary>Peak leg swing by gait, degrees. Standing still the legs do not swing.</summary>
        public static float LegSwingAmplitudeDeg(WildlifeGait gait)
        {
            switch (gait)
            {
                case WildlifeGait.Walk: return 12f;
                case WildlifeGait.Trot: return 24f;
                case WildlifeGait.Gallop: return 38f;
                default: return 0f;
            }
        }

        /// <summary>
        /// Swing of one leg, degrees, on the stride phase. Legs move in diagonal pairs: legs 0 and 3 (front-left and
        /// back-right) swing together, legs 1 and 2 (front-right and back-left) swing half a stride out of step.
        /// </summary>
        public static float LegSwingDeg(WildlifeGait gait, float stridePhase01, int leg)
        {
            float amp = LegSwingAmplitudeDeg(gait);
            if (amp <= 0f) return 0f;
            float offset = (leg == 1 || leg == 2) ? 0.5f : 0f;
            float phase = stridePhase01 + offset;
            return amp * (float)Math.Sin((phase - Math.Floor(phase)) * Math.PI * 2.0);
        }

        /// <summary>
        /// Slope magnitude of a height field from its two gradients: the steepness a body or a contact shadow must tilt
        /// to match the ground.
        /// </summary>
        public static float SlopeMagnitude(float dhdx, float dhdz) =>
            (float)Math.Sqrt(dhdx * dhdx + dhdz * dhdz);

        /// <summary>
        /// Unit surface normal of a height field y = h(x, z), from its gradients. Flat ground gives (0, 1, 0).
        /// </summary>
        public static void SurfaceNormal(float dhdx, float dhdz, out float nx, out float ny, out float nz)
        {
            float x = -dhdx, z = -dhdz, y = 1f;
            float length = (float)Math.Sqrt(x * x + y * y + z * z);
            nx = x / length;
            ny = y / length;
            nz = z / length;
        }

        /// <summary>
        /// How far a body must be lifted so its downhill feet do not sink into a slope. A foot that sits
        /// <paramref name="footOffsetMeters"/> from the centre sinks by about that distance times the slope; the lift is
        /// bounded by the foot offset, so steep ground never floats the animal.
        /// </summary>
        public static float ContactRiseMeters(float slopeMagnitude, float footOffsetMeters)
        {
            float g = Math.Abs(slopeMagnitude);
            return footOffsetMeters * g / (float)Math.Sqrt(1f + g * g);
        }

        /// <summary>Turns <paramref name="heading"/> toward <paramref name="target"/> by at most <paramref name="radiansPerSecond"/>·dt.</summary>
        public static float TurnToward(float heading, float target, float dt, float radiansPerSecond)
        {
            float delta = target - heading;
            while (delta > Math.PI) delta -= (float)(Math.PI * 2.0);
            while (delta < -Math.PI) delta += (float)(Math.PI * 2.0);
            float maxTurn = radiansPerSecond * dt;
            return heading + MathUtil.Clamp(delta, -maxTurn, maxTurn);
        }
    }
}

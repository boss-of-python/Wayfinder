using System;
using System.IO;
using NUnit.Framework;
using Wayfinder.Core;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase J: lifelike wildlife. Gait scaling, postures, flap/glide and banking, the fish body wave, herd grazing,
    /// the alert-freeze-then-flee chain (vehicle, headlights, horn), stamina and cooldown, resting, water-edge drinking,
    /// boids, dawn/dusk activity and heavy-rain sheltering. All pure C#, so every behaviour is checked without an engine.
    /// </summary>
    public class WildlifeLifelikeTests
    {
        const ulong Seed = 20261227UL;
        const float FordX = 985f;
        const float FordZ = 2350f;
        const float StepSeconds = 1f / 30f;

        static LandAnimalPool Herd(float cx = FordX, float cz = FordZ, int capacity = WildlifeEcosystemRules.LandAnimalsDesktop)
        {
            var pool = new LandAnimalPool { CapacityLimit = capacity };
            pool.Reset(Seed, WorldBiome.Forest, WetlandWaterState.LowWater, cx, cz);
            return pool;
        }

        /// <summary>The phase at which a fish's body-wave crest sits at a given body position (0 snout, 1 tail).</summary>
        static float PeakPhaseAt(float bodyT)
        {
            float best = float.MinValue, at = 0f;
            for (float p = 0f; p < 1f; p += 0.005f)
            {
                float v = WildlifeLifelikeRules.FishBodyWave(p, bodyT);
                if (v > best) { best = v; at = p; }
            }
            return at;
        }

        static float Wrap(float phase) => phase - (float)Math.Floor(phase);

        /// <summary>How many times the breath waveform crosses its mean over a window: a slower breath crosses less.</summary>
        static int BreathCrossings(LandAnimal animal)
        {
            int crossings = 0;
            float previous = WildlifeLifelikeRules.PostureFor(animal, 0f, 1f).BreathScale - 1f;
            for (float t = 0.05f; t <= 20f; t += 0.05f)
            {
                float now = WildlifeLifelikeRules.PostureFor(animal, t, 1f).BreathScale - 1f;
                if (previous < 0f && now >= 0f || previous >= 0f && now < 0f) crossings++;
                previous = now;
            }
            return crossings;
        }

        static void Run(LandAnimalPool pool, float seconds, float rigX, float rigZ, float kph = 0f, bool horn = false)
        {
            int steps = (int)Math.Round(seconds / StepSeconds);
            for (int i = 0; i < steps; i++) pool.Step(StepSeconds, rigX, rigZ, kph, horn);
        }

        static LandAnimal Get(LandAnimalPool pool, int index)
        {
            Assert.IsTrue(pool.TryGet(index, out var animal), "animal " + index + " should exist");
            return animal;
        }

        static string RepoRoot()
        {
            foreach (string start in new[] { Directory.GetCurrentDirectory(), AppContext.BaseDirectory })
            {
                var dir = new DirectoryInfo(start);
                while (dir != null)
                {
                    if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder"))) return dir.FullName;
                    dir = dir.Parent;
                }
            }
            throw new DirectoryNotFoundException("repository root not found");
        }

        static string Source(string relative) => File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", relative));

        // ------------------------------------------------------------------ gait and posture

        [Test]
        public void GaitIsChosenFromSpeedAndCadenceRisesWithIt()
        {
            Assert.AreEqual(WildlifeGait.Idle, WildlifeLifelikeRules.GaitFor(0f));
            Assert.AreEqual(WildlifeGait.Walk, WildlifeLifelikeRules.GaitFor(1f));
            Assert.AreEqual(WildlifeGait.Trot, WildlifeLifelikeRules.GaitFor(3f));
            Assert.AreEqual(WildlifeGait.Gallop, WildlifeLifelikeRules.GaitFor(8f));

            // The cadence rises with speed until it reaches its ceiling, then holds there.
            float previous = 0f;
            for (float speed = 0.5f; speed <= 6f; speed += 0.5f)
            {
                float cadence = WildlifeLifelikeRules.CadenceHzFor(speed);
                Assert.Greater(cadence, previous, "cadence must rise with speed at " + speed);
                previous = cadence;
            }
            Assert.That(WildlifeLifelikeRules.CadenceHzFor(20f), Is.LessThanOrEqualTo(3.2f + 1e-5f), "the cadence is capped");
        }

        [Test]
        public void GaitBobScalesWithGaitAndIsZeroAtTheLowPoint()
        {
            Assert.Less(WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Walk),
                WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Trot));
            Assert.Less(WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Trot),
                WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Gallop));
            Assert.AreEqual(0f, WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Idle));

            Assert.AreEqual(0f, WildlifeLifelikeRules.GaitBobMeters(WildlifeGait.Gallop, 0f), 1e-6f);
            Assert.AreEqual(WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Gallop),
                WildlifeLifelikeRules.GaitBobMeters(WildlifeGait.Gallop, 0.25f), 1e-5f);
            for (float p = 0f; p <= 1f; p += 0.02f)
            {
                float bob = WildlifeLifelikeRules.GaitBobMeters(WildlifeGait.Trot, p);
                Assert.That(bob, Is.InRange(0f, WildlifeLifelikeRules.BobAmplitudeFor(WildlifeGait.Trot) + 1e-6f));
            }
        }

        [Test]
        public void PostureChangesWithSpeedThroughTheGaitNotAHop()
        {
            var idle = new LandAnimal { Behaviour = LandAnimalBehaviour.Grazing, SpeedMps = 0f, StridePhase = 0.25f };
            var gallop = idle;
            gallop.SpeedMps = 8f;
            gallop.Flee01 = 0f;
            var pIdle = WildlifeLifelikeRules.PostureFor(idle, 1f, 1f);
            var pGallop = WildlifeLifelikeRules.PostureFor(gallop, 1f, 1f);
            Assert.AreEqual(0f, pIdle.BodyBobMeters, 1e-6f, "standing still has no gait bob");
            Assert.Greater(pGallop.BodyBobMeters, 0.05f, "a gallop bobs the body on the stride");
            Assert.Greater(Math.Abs(pGallop.BodyPitchDeg), Math.Abs(pIdle.BodyPitchDeg));
        }

        [Test]
        public void GrazingHeadDipsAlertHeadLiftsAndIdleBreathesSlowly()
        {
            var grazing = new LandAnimal { Behaviour = LandAnimalBehaviour.Grazing, GrazingPhase = 0.3f };
            var alert = new LandAnimal { Behaviour = LandAnimalBehaviour.Alert, Alert01 = 1f, GrazingPhase = 0.3f };
            var pGraze = WildlifeLifelikeRules.PostureFor(grazing, 2f, 1f);
            var pAlert = WildlifeLifelikeRules.PostureFor(alert, 2f, 1f);
            Assert.Less(pGraze.HeadPitchDeg, -20f, "a grazing animal has its head down");
            Assert.Greater(pAlert.HeadPitchDeg, 5f, "an alert animal lifts its head");
            Assert.AreNotEqual(pGraze.HeadYawDeg, 0f, "grazing nibbles side to side");
            Assert.AreNotEqual(pAlert.HeadYawDeg, 0f, "alert looks around");

            var idle = new LandAnimal { Behaviour = LandAnimalBehaviour.Alert, GrazingPhase = 0.3f };
            var pIdle = WildlifeLifelikeRules.PostureFor(idle, 2f, 1f);
            Assert.That(pIdle.BreathScale, Is.InRange(0.97f, 1.03f), "idle breathing is a small scale change");
            Assert.AreNotEqual(1f, pIdle.BreathScale);
        }

        [Test]
        public void RestingLowersTheBodyAndCalmsBreathing()
        {
            var resting = new LandAnimal { Behaviour = LandAnimalBehaviour.Resting, Rest01 = 1f, GrazingPhase = 0.1f };
            var grazing = new LandAnimal { Behaviour = LandAnimalBehaviour.Grazing, GrazingPhase = 0.1f };
            var pRest = WildlifeLifelikeRules.PostureFor(resting, 3f, 0.1f);
            Assert.Less(pRest.HeadPitchDeg, -15f, "lying up holds the head low");
            Assert.Less(pRest.BodyPitchDeg, 0f, "the body settles down");
            Assert.Less(BreathCrossings(resting), BreathCrossings(grazing), "lying up breathes slower and calmer");
        }

        [Test]
        public void TailStirsMoreInFlightThanAtRest()
        {
            var calm = new LandAnimal { Behaviour = LandAnimalBehaviour.Grazing, GrazingPhase = 0.6f };
            var running = new LandAnimal { Behaviour = LandAnimalBehaviour.Fleeing, Flee01 = 1f, GrazingPhase = 0.6f };
            float calmTail = Math.Abs(WildlifeLifelikeRules.PostureFor(calm, 1f, 1f).TailAngleDeg);
            float runTail = WildlifeLifelikeRules.PostureFor(running, 1f, 1f).TailAngleDeg;
            Assert.Greater(runTail, calmTail + 10f);
        }

        // ------------------------------------------------------------------ birds

        [Test]
        public void ClimbingBirdsBeatMoreOfTheCycleThanGlidingOnes()
        {
            float glide = WildlifeLifelikeRules.FlapDutyFor(0f, 0f);
            float climb = WildlifeLifelikeRules.FlapDutyFor(1f, 1f);
            Assert.AreEqual(WildlifeLifelikeRules.GlideDuty01, glide, 1e-6f);
            Assert.AreEqual(WildlifeLifelikeRules.ClimbDuty01, climb, 1e-6f);
            Assert.Greater(climb, glide);
            float previous = glide;
            for (float c = 0.1f; c <= 1f + 1e-6f; c += 0.1f)
            {
                float duty = WildlifeLifelikeRules.FlapDutyFor(c, 0f);
                Assert.GreaterOrEqual(duty, previous - 1e-6f);
                previous = duty;
            }
        }

        [Test]
        public void WingsSweepWhileBeatingAndHoldWhileGliding()
        {
            const float duty = 0.5f;
            float beatMax = float.MinValue, beatMin = float.MaxValue;
            for (float p = 0f; p < duty; p += 0.01f)
            {
                float a = WildlifeLifelikeRules.WingAngleDeg(p, duty);
                beatMax = Math.Max(beatMax, a);
                beatMin = Math.Min(beatMin, a);
            }
            Assert.Greater(beatMax, 30f, "the downstroke reaches the full amplitude");
            Assert.Less(beatMin, -30f, "the upstroke reaches the opposite amplitude");

            float g1 = WildlifeLifelikeRules.WingAngleDeg(0.6f, duty);
            float g2 = WildlifeLifelikeRules.WingAngleDeg(0.9f, duty);
            Assert.AreEqual(WildlifeLifelikeRules.GlideWingDihedralDeg, g1, 1e-5f, "gliding holds the dihedral");
            Assert.AreEqual(g1, g2, 1e-5f, "gliding is steady, with no flap");
        }

        [Test]
        public void WingCycleIsContinuousAtTheBeatHandover()
        {
            const float duty = 0.4f;
            float before = WildlifeLifelikeRules.WingAngleDeg(duty - 1e-4f, duty);
            float after = WildlifeLifelikeRules.WingAngleDeg(duty + 1e-4f, duty);
            Assert.That(Math.Abs(before - after), Is.LessThan(2f), "no snap when the beat ends");
        }

        [Test]
        public void BankFollowsTurnRateWithTheRightSignAndAClamp()
        {
            Assert.AreEqual(0f, WildlifeLifelikeRules.BankDegFor(0f, 8f), 1e-6f, "flying straight stays level");
            float gentle = WildlifeLifelikeRules.BankDegFor(0.2f, 8f);
            float tight = WildlifeLifelikeRules.BankDegFor(0.6f, 8f);
            Assert.Greater(gentle, 0f);
            Assert.Greater(tight, gentle, "a tighter turn banks harder");
            Assert.Less(WildlifeLifelikeRules.BankDegFor(-0.6f, 8f), 0f, "the bank follows the turn direction");
            Assert.AreEqual(WildlifeLifelikeRules.MaxBankDeg, WildlifeLifelikeRules.BankDegFor(50f, 20f), 1e-4f);
        }

        // ------------------------------------------------------------------ fish

        [Test]
        public void FishBodyWaveTravelsHeadToTailAndGrowsTowardTheTail()
        {
            float headPeak = 0f, tailPeak = 0f;
            for (float p = 0f; p < 1f; p += 0.01f)
            {
                headPeak = Math.Max(headPeak, Math.Abs(WildlifeLifelikeRules.FishBodyWave(p, 0f)));
                tailPeak = Math.Max(tailPeak, Math.Abs(WildlifeLifelikeRules.FishBodyWave(p, 1f)));
            }
            Assert.Greater(tailPeak, headPeak * 5f, "the tail swings far more than the snout");

            // A travelling wave: the crest sits further toward the tail as the phase advances, so the peak of the
            // wave along the body moves from the snout toward the tail.
            float crestAtSnout = PeakPhaseAt(0.2f);
            float crestMidBody = PeakPhaseAt(0.5f);
            float crestAtTail = PeakPhaseAt(0.8f);
            // Phase wraps at 1, so the lag is taken modulo one cycle.
            float lagToMid = Wrap(crestMidBody - crestAtSnout);
            float lagToTail = Wrap(crestAtTail - crestMidBody);
            Assert.That(Math.Abs(lagToMid - 0.3f), Is.LessThan(0.03f), "the crest lags down the body");
            Assert.That(Math.Abs(lagToTail - 0.3f), Is.LessThan(0.03f), "and keeps lagging toward the tail");
            Assert.AreNotEqual(WildlifeLifelikeRules.FishBodyWave(0.3f, 0f), WildlifeLifelikeRules.FishBodyWave(0.3f, 0.5f),
                "different points on the body are at different points of the wave");
        }

        [Test]
        public void BoidsSeparateAlignAndCohereAsDesigned()
        {
            var xs = new float[3];
            var zs = new float[3];
            var hx = new float[3];
            var hz = new float[3];

            // Separation: two fish almost on top of each other are pushed apart.
            xs[0] = 0f; zs[0] = 0f; hx[0] = 1f; hz[0] = 0f;
            xs[1] = 0.5f; zs[1] = 0f; hx[1] = 1f; hz[1] = 0f;
            WildlifeLifelikeRules.BoidSteer(xs, zs, hx, hz, 2, 0, out float sx, out float sz);
            Assert.Less(sx, 0f, "the fish on the left is pushed away from its neighbour");
            Assert.AreEqual(0f, sz, 1e-5f);

            // Alignment: a fish heading the wrong way turns toward its neighbours' heading.
            xs[0] = 0f; zs[0] = 0f; hx[0] = -1f; hz[0] = 0f;
            xs[1] = 4f; zs[1] = 0f; hx[1] = 1f; hz[1] = 0f;
            xs[2] = 4f; zs[2] = 0.5f; hx[2] = 1f; hz[2] = 0f;
            WildlifeLifelikeRules.BoidSteer(xs, zs, hx, hz, 3, 0, out float ax, out float az);
            Assert.Greater(ax, 0f, "alignment turns a reversed fish to match its school");

            // Cohesion: a lone fish far from the school drifts toward its centre.
            xs[0] = 0f; zs[0] = 0f; hx[0] = 0f; hz[0] = 1f;
            xs[1] = 5f; zs[1] = 0f; hx[1] = 0f; hz[1] = 1f;
            WildlifeLifelikeRules.BoidSteer(xs, zs, hx, hz, 2, 0, out float cx, out float cz);
            Assert.Greater(cx, 0f, "cohesion draws the fish toward its neighbour");

            // A fish with no neighbours in range steers nowhere.
            xs[1] = 200f;
            WildlifeLifelikeRules.BoidSteer(xs, zs, hx, hz, 2, 0, out float nx, out float nz);
            Assert.AreEqual(0f, nx);
            Assert.AreEqual(0f, nz);
        }

        // ------------------------------------------------------------------ herd grazing

        [Test]
        public void HerdGrazesTogetherWithoutDispersingOrStanding()
        {
            var pool = Herd();
            int live = pool.Count;
            Assert.Greater(live, 1, "the herd needs more than one animal for cohesion to mean anything");
            Run(pool, 60f, FordX + 5000f, FordZ);   // a rig far off: nothing is startled.

            float cx = 0f, cz = 0f;
            int n = 0;
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool.TryGet(i, out var a) || !a.Alive) continue;
                cx += a.X; cz += a.Z; n++;
            }
            cx /= n; cz /= n;
            float farthest = 0f, moved = 0f;
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool.TryGet(i, out var a) || !a.Alive) continue;
                float dx = a.X - cx, dz = a.Z - cz;
                farthest = Math.Max(farthest, (float)Math.Sqrt(dx * dx + dz * dz));
                if (a.SpeedMps > 0f) moved++;
                Assert.AreEqual(LandAnimalBehaviour.Grazing, a.Behaviour, "undisturbed animals keep grazing");
            }
            Assert.Less(farthest, 90f, "the herd stays cohesive");
            Assert.Greater(moved, 0f, "grazing animals wander and forage rather than standing still");
        }

        // ------------------------------------------------------------------ alert, flee and stimuli

        [Test]
        public void VehicleInViewFreezesTheAnimalInAlertBeforeItFlees()
        {
            var pool = Herd();
            var first = Get(pool, 0);
            // 25 m away: inside the awareness radius, outside the flee radius.
            Run(pool, 2f, first.X - 25f, first.Z, kph: 0f);
            var after = Get(pool, 0);
            Assert.AreEqual(LandAnimalBehaviour.Alert, after.Behaviour, "the animal freezes and watches");
            Assert.AreEqual(0f, after.SpeedMps, 1e-6f, "an alert animal does not move");
        }

        [Test]
        public void LitMovingHeadlightsStartleTheHerdWhileParkedOnesDoNot()
        {
            var lit = Herd();
            var a = Get(lit, 0);
            lit.HeadlightsOn = true;
            Run(lit, 2f, a.X - 25f, a.Z, kph: 30f);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, Get(lit, 0).Behaviour, "lit headlights at 25 m send it running");

            var parked = Herd();
            var b = Get(parked, 0);
            parked.HeadlightsOn = true;
            Run(parked, 2f, b.X - 25f, b.Z, kph: 0f);
            Assert.AreNotEqual(LandAnimalBehaviour.Fleeing, Get(parked, 0).Behaviour,
                "headlights from a stopped vehicle are not a startle");

            var dark = Herd();
            var c = Get(dark, 0);
            Run(dark, 2f, c.X - 25f, c.Z, kph: 30f);
            Assert.AreNotEqual(LandAnimalBehaviour.Fleeing, Get(dark, 0).Behaviour, "unlit, moving, at 25 m is only alert");
        }

        [Test]
        public void HornSendsTheHerdRunningAfterItsStaggeredReaction()
        {
            var pool = Herd();
            var a = Get(pool, 0);
            Run(pool, 0.05f, a.X - 12f, a.Z, kph: 20f, horn: true);
            Run(pool, 2f, a.X - 12f, a.Z, kph: 20f);
            Assert.AreEqual(LandAnimalBehaviour.Fleeing, Get(pool, 0).Behaviour, "the horn starts a flight");
            Assert.Greater(pool.FleeingCount, 0);
        }

        [Test]
        public void StaminaRunsOutThenCooldownStopsANewBoltUntilItPasses()
        {
            var pool = Herd();
            var a = Get(pool, 0);
            // On top of the animal: it bolts, and keeps running until its stamina is spent.
            bool exhausted = false;
            for (int i = 0; i < 9 * 30 && !exhausted; i++)
            {
                pool.Step(StepSeconds, a.X, a.Z, 0f, false);
                var now = Get(pool, 0);
                if (now.CooldownSeconds > 0f) exhausted = true;
            }
            Assert.IsTrue(exhausted, "a long flight exhausts the animal and starts a cooldown");

            // Cooldown running: a fresh honk right beside it does not send it off again.
            var tired = Get(pool, 0);
            Run(pool, 0.5f, tired.X + 4f, tired.Z, kph: 20f, horn: true);
            Assert.AreNotEqual(LandAnimalBehaviour.Fleeing, Get(pool, 0).Behaviour, "an exhausted animal cannot bolt");
        }

        // ------------------------------------------------------------------ rest, drinking, activity

        [Test]
        public void LowActivityMakesTheHerdRest()
        {
            var pool = Herd();
            pool.Activity01 = 0.05f;
            Run(pool, 10f, FordX + 5000f, FordZ);
            Assert.Greater(pool.RestingCount, 0, "a quiet hour sends animals to lie up");
            for (int i = 0; i < pool.Count; i++)
            {
                if (!pool.TryGet(i, out var a) || a.Behaviour != LandAnimalBehaviour.Resting) continue;
                Assert.AreEqual(0f, a.SpeedMps, 1e-6f, "resting animals do not walk");
            }
        }

        [Test]
        public void HeavyRainSendsTheHerdIntoCover()
        {
            var pool = Herd();
            pool.Activity01 = 1f;
            pool.Shelter01 = WildlifeLifelikeRules.ShelterFor(0.95f, 5f);
            Run(pool, 10f, FordX + 5000f, FordZ);
            Assert.Greater(pool.RestingCount, 0, "heavy rain shelters the herd");
            Assert.AreEqual(0, pool.DrinkingCount, "sheltering animals do not go down to drink in the storm");
        }

        [Test]
        public void ShelterRisesWithRainAndWind()
        {
            Assert.AreEqual(0f, WildlifeLifelikeRules.ShelterFor(0f, 0f), 1e-6f);
            Assert.GreaterOrEqual(WildlifeLifelikeRules.ShelterFor(0.95f, 0f), 0.99f);
            Assert.Greater(WildlifeLifelikeRules.ShelterFor(0.3f, 25f), WildlifeLifelikeRules.ShelterFor(0.3f, 0f),
                "strong wind adds to the urge to shelter");
            Assert.That(WildlifeLifelikeRules.ShelterFor(float.NaN, 0f), Is.InRange(0f, 1f));
        }

        [Test]
        public void WaterEdgeIsFoundOnceAndThirstyAnimalsGatherThere()
        {
            LandAnimalPool pool = null;
            for (float cx = FordX; cx <= 2000f && (pool == null || !pool.HasWaterEdge); cx += 70f)
            {
                pool = Herd(cx, FordZ);
            }
            if (pool == null || !pool.HasWaterEdge)
            {
                for (float cz = 300f; cz <= 2000f && (pool == null || !pool.HasWaterEdge); cz += 70f)
                {
                    pool = Herd(FordX, cz);
                }
            }
            Assert.IsNotNull(pool);
            Assert.IsTrue(pool.HasWaterEdge, "some reachable clearing borders the water");

            // Thirst builds over a few minutes while the herd grazes in peace, then the herd goes down to drink.
            // Track the drinkers while they drink: by the end of the run they have finished and gone back to grazing.
            int drinkers = 0;
            float closest = float.MaxValue;
            int steps = 200 * 30;
            for (int i = 0; i < steps; i++)
            {
                pool.Step(StepSeconds, pool.WaterEdgeX + 5000f, pool.WaterEdgeZ, 0f, false);
                if (pool.DrinkingCount > drinkers) drinkers = pool.DrinkingCount;
                for (int k = 0; k < pool.Count; k++)
                {
                    if (!pool.TryGet(k, out var a) || a.Behaviour != LandAnimalBehaviour.Drinking) continue;
                    float dx = a.X - pool.WaterEdgeX, dz = a.Z - pool.WaterEdgeZ;
                    closest = Math.Min(closest, (float)Math.Sqrt(dx * dx + dz * dz));
                }
            }
            Assert.Greater(drinkers, 0, "thirsty animals go down to drink");
            Assert.Less(closest, 20f, "the drinkers gather at the shared water edge");
        }

        [Test]
        public void DawnAndDuskAreTheActivityPeaks()
        {
            float midnight = WildlifeLifelikeRules.ActivityFor(0f);
            float noon = WildlifeLifelikeRules.ActivityFor(0.5f);
            float dawn = WildlifeLifelikeRules.ActivityFor(WildlifeLifelikeRules.DawnPeak01);
            float dusk = WildlifeLifelikeRules.ActivityFor(WildlifeLifelikeRules.DuskPeak01);
            Assert.Greater(dawn, noon, "dawn is busier than midday");
            Assert.Greater(dusk, noon, "dusk is busier than midday");
            Assert.Greater(noon, midnight, "midday is busier than midnight");
            Assert.That(dawn, Is.InRange(0f, 1f));
            Assert.That(dusk, Is.InRange(0f, 1f));
            Assert.That(WildlifeLifelikeRules.ActivityFor(float.NaN), Is.InRange(0f, 1f));
        }

        [Test]
        public void ActivityCurveIsContinuousAroundTheDay()
        {
            float previous = WildlifeLifelikeRules.ActivityFor(0f);
            for (float t = 0.005f; t <= 1f; t += 0.005f)
            {
                float a = WildlifeLifelikeRules.ActivityFor(t);
                Assert.That(Math.Abs(a - previous), Is.LessThan(0.08f), "no jump in activity at " + t);
                previous = a;
            }
        }

        // ------------------------------------------------------------------ articulated rig and slope

        [Test]
        public void FishSegmentsBendOnlyBehindTheHeadAndStayBounded()
        {
            for (float p = 0f; p < 1f; p += 0.05f)
            {
                Assert.AreEqual(0f, WildlifeLifelikeRules.FishSegmentBendRad(p, 0, 4), 1e-6f, "the head does not bend");
                for (int seg = 1; seg < 4; seg++)
                {
                    float bend = WildlifeLifelikeRules.FishSegmentBendRad(p, seg, 4);
                    Assert.LessOrEqual(Math.Abs(bend), WildlifeLifelikeRules.FishSegmentMaxBendRad + 1e-5f,
                        "a segment bend never exceeds the limit");
                }
            }
            // The chain is not rigid: over a cycle some segment bends in each direction.
            float most = 0f, least = 0f;
            for (float p = 0f; p < 1f; p += 0.02f)
            {
                float b = WildlifeLifelikeRules.FishSegmentBendRad(p, 2, 4);
                if (b > most) most = b;
                if (b < least) least = b;
            }
            Assert.Greater(most, 0.05f, "the body bends one way");
            Assert.Less(least, -0.05f, "the body bends the other way");
        }

        [Test]
        public void LegSwingFollowsGaitAndIsZeroWhenStanding()
        {
            Assert.AreEqual(0f, WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Idle, 0.3f, 0), 1e-6f, "idle legs hold still");
            Assert.Less(WildlifeLifelikeRules.LegSwingAmplitudeDeg(WildlifeGait.Walk),
                WildlifeLifelikeRules.LegSwingAmplitudeDeg(WildlifeGait.Trot), "a trot swings wider than a walk");
            Assert.Less(WildlifeLifelikeRules.LegSwingAmplitudeDeg(WildlifeGait.Trot),
                WildlifeLifelikeRules.LegSwingAmplitudeDeg(WildlifeGait.Gallop), "a gallop swings widest");
        }

        [Test]
        public void DiagonalLegPairsSwingTogetherAndTheOtherPairHalfAStrideOut()
        {
            for (float p = 0f; p < 1f; p += 0.07f)
            {
                float a0 = WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Trot, p, 0);
                float a3 = WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Trot, p, 3);
                Assert.AreEqual(a0, a3, 1e-4f, "legs 0 and 3 are a diagonal pair");
                float b1 = WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Trot, p, 1);
                float b2 = WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Trot, p, 2);
                Assert.AreEqual(b1, b2, 1e-4f, "legs 1 and 2 are the other diagonal pair");
                float opposite = WildlifeLifelikeRules.LegSwingDeg(WildlifeGait.Trot, p + 0.5f, 0);
                Assert.AreEqual(-opposite, a0, 1e-3f, "the two pairs are half a stride out of step");
            }
        }

        [Test]
        public void SurfaceNormalIsUpOnFlatGroundAndUnitOnAnySlope()
        {
            WildlifeLifelikeRules.SurfaceNormal(0f, 0f, out float fx, out float fy, out float fz);
            Assert.AreEqual(0f, fx, 1e-6f);
            Assert.AreEqual(1f, fy, 1e-6f);
            Assert.AreEqual(0f, fz, 1e-6f);
            WildlifeLifelikeRules.SurfaceNormal(0.6f, -0.9f, out float nx, out float ny, out float nz);
            float length = (float)Math.Sqrt(nx * nx + ny * ny + nz * nz);
            Assert.AreEqual(1f, length, 1e-5f, "the normal is unit length");
            Assert.Less(nx, 0f, "a rise in +x tilts the normal toward -x");
            Assert.Greater(nz, 0f, "a fall in +z tilts the normal toward +z");
        }

        [Test]
        public void SlopeMagnitudeIsTheGradientLengthAndContactRiseIsBounded()
        {
            Assert.AreEqual(5f, WildlifeLifelikeRules.SlopeMagnitude(3f, -4f), 1e-5f);
            Assert.AreEqual(0f, WildlifeLifelikeRules.ContactRiseMeters(0f, 0.4f), 1e-6f, "flat ground lifts nothing");
            float steep = WildlifeLifelikeRules.ContactRiseMeters(50f, 0.4f);
            Assert.LessOrEqual(steep, 0.4f + 1e-5f, "steep ground never lifts a body by more than one foot offset");
            Assert.Greater(steep, 0.39f, "a very steep slope lifts close to the full foot offset");
            float gentle = WildlifeLifelikeRules.ContactRiseMeters(0.1f, 0.4f);
            Assert.Less(gentle, steep, "a gentle slope lifts less than a steep one");
        }

        [Test]
        public void GroundContactCodeReusesTheCachedProbeAndDerivesSlopeFromTheHeightField()
        {
            string eco = Source("Scripts/Presentation/VisualFidelity/WildlifeEcosystemView.cs");
            Assert.IsTrue(eco.Contains("_noise.BaseHeight(animal.X + SlopeStepMeters"), "slope comes from the analytic field");
            Assert.IsTrue(eco.Contains("WildlifeLifelikeRules.ContactRiseMeters"), "a downhill foot lifts the body");
            Assert.IsTrue(eco.Contains("ContactShadowLiftMeters") && eco.Contains("align"),
                "the contact shadow lies on the slope");
            int draw = eco.IndexOf("public void Draw(Camera camera)", StringComparison.Ordinal);
            int drawEnd = eco.IndexOf("void OnDestroy()", StringComparison.Ordinal);
            Assert.GreaterOrEqual(draw, 0, "Draw exists");
            Assert.IsFalse(eco.Substring(draw, drawEnd - draw).Contains("Physics."),
                "Draw issues no per-frame physics query: slope comes from the height field");
        }

        [Test]
        public void EveryNewWildlifeMeshAndMaterialIsDestroyedInOnDestroy()
        {
            string eco = Source("Scripts/Presentation/VisualFidelity/WildlifeEcosystemView.cs");
            int destroy = eco.IndexOf("void OnDestroy()", StringComparison.Ordinal);
            Assert.GreaterOrEqual(destroy, 0, "OnDestroy exists");
            string tail = eco.Substring(destroy);
            foreach (string field in new[] { "_landMeshes", "_headMeshes", "_tailMeshes", "_legMeshes", "_fishSegMeshes",
                         "_landMaterials", "_fishMaterials" })
                Assert.IsTrue(tail.Contains("DestroyAll(" + field + ")"), field + " is torn down");
        }

        [Test]
        public void TheFishChainAndLimbsAreAllocatedOnceNotPerFrame()
        {
            string eco = Source("Scripts/Presentation/VisualFidelity/WildlifeEcosystemView.cs");
            int draw = eco.IndexOf("public void Draw(Camera camera)", StringComparison.Ordinal);
            int onDestroy = eco.IndexOf("void OnDestroy()", StringComparison.Ordinal);
            string body = eco.Substring(draw, onDestroy - draw);
            Assert.IsFalse(body.Contains("new Matrix4x4[") || body.Contains("new Mesh") || body.Contains("new Vector3["),
                "Draw allocates no arrays or meshes");
            Assert.IsFalse(body.Contains("new LandPosture") || body.Contains("new LandAnimal"),
                "Draw creates no rule structs on the heap");
        }

        [Test]
        public void BirdsFlapOnTheirMeasuredClimbAndBankByTheCoordinatedTurnRule()
        {
            string birds = Source("Scripts/Presentation/VisualFidelity/WildlifeView.cs");
            Assert.IsTrue(birds.Contains("ClimbFraction(i, instance.Y)"),
                "the flap duty reads the measured climb rate, not the startle value twice");
            Assert.IsFalse(birds.Contains("FlapDutyFor(instance.Startle, instance.Startle)"),
                "the old startle-for-both placeholder is gone");
            Assert.IsTrue(birds.Contains("WildlifeLifelikeRules.BankDegFor("), "the bank comes from the turn rate");
            // Behaviour: a bird climbing at the lift speed beats more of the cycle than one gliding level.
            Assert.Greater(WildlifeLifelikeRules.FlapDutyFor(1f, 0f), WildlifeLifelikeRules.FlapDutyFor(0f, 0f));
            Assert.AreEqual(0f, WildlifeLifelikeRules.BankDegFor(0f, 10f), 1e-6f, "a bird not turning stays level");
        }

        // ------------------------------------------------------------------ presentation wiring

        [Test]
        public void ViewsDriveTheLifelikeRulesAndStayOutOfLinq()
        {
            string eco = Source("Scripts/Presentation/VisualFidelity/WildlifeEcosystemView.cs");
            string birds = Source("Scripts/Presentation/VisualFidelity/WildlifeView.cs");
            string rules = Source("Scripts/World/WildlifeLifelikeRules.cs");
            Assert.IsTrue(eco.Contains("WildlifeLifelikeRules.PostureFor"), "the herd is posed by the gait posture");
            Assert.IsTrue(eco.Contains("HeadlightsLit()"), "the headlights feed the herd each frame");
            Assert.IsTrue(eco.Contains("SkyTimeOfDay01"), "the activity curve reads the sky clock");
            Assert.IsTrue(birds.Contains("WildlifeLifelikeRules.FlapDutyFor"), "birds flap on the duty cycle");
            foreach (string src in new[] { eco, birds, rules })
                Assert.IsFalse(src.Contains("System.Linq") || src.Contains(".Select(") || src.Contains(".Where("),
                    "no LINQ on the wildlife path");
        }
    }
}

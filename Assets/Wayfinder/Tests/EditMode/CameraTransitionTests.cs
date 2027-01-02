using NUnit.Framework;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I6: a camera change is a 450 ms move, not a cut. The three modes sit 5.8 m behind the rig, 3.4 m behind
    /// it and mounted on the hood, so switching between them has to travel — and a player who asked for reduced
    /// motion has to get the new camera instantly instead.
    /// </summary>
    public class CameraTransitionTests
    {
        [Test]
        public void AMoveIsUnderHalfASecondAndNotACut()
        {
            Assert.AreEqual(0.45f, CameraModeRules.TransitionSeconds, 0.0001f);
            Assert.Greater(CameraModeRules.TransitionSeconds, 0.25f, "shorter than this reads as a cut");
            Assert.Less(CameraModeRules.TransitionSeconds, 0.8f, "longer than this is a drift, not a move");
        }

        [Test]
        public void TheWeightStartsAtZeroEndsAtOneAndNeverOvershoots()
        {
            Assert.AreEqual(0f, CameraModeRules.TransitionWeight(0f, false, false), 0.0001f);
            Assert.AreEqual(0.5f, CameraModeRules.TransitionWeight(0.225f, false, false), 0.0001f,
                "smoothstep is symmetric about its midpoint");
            Assert.AreEqual(1f, CameraModeRules.TransitionWeight(0.45f, false, false), 0.0001f);
            Assert.AreEqual(1f, CameraModeRules.TransitionWeight(9f, false, false), 0.0001f, "a long frame cannot overshoot");

            float previous = -1f;
            for (int step = 0; step <= 45; step++)
            {
                float weight = CameraModeRules.TransitionWeight(step / 100f, false, false);
                Assert.GreaterOrEqual(weight, previous, "the move never reverses");
                Assert.LessOrEqual(weight, 1f);
                previous = weight;
            }
        }

        [Test]
        public void TheMoveEasesInAndOutRatherThanLinearly()
        {
            // A quarter of the way through the time is less than a quarter of the way through the move.
            Assert.Less(CameraModeRules.TransitionWeight(0.1125f, false, false), 0.25f);
            // And three quarters is further than three quarters: it arrives gently.
            Assert.Greater(CameraModeRules.TransitionWeight(0.3375f, false, false), 0.75f);
        }

        [Test]
        public void ReducedMotionAndPhotoModeSwitchInstantly()
        {
            Assert.AreEqual(1f, CameraModeRules.TransitionWeight(0f, reducedMotion: true, photoMode: false), 0.0001f);
            Assert.AreEqual(1f, CameraModeRules.TransitionWeight(0f, reducedMotion: false, photoMode: true), 0.0001f);
            Assert.IsFalse(CameraModeRules.InTransition(0f, reducedMotion: true, photoMode: false));
            Assert.IsFalse(CameraModeRules.InTransition(0.1f, reducedMotion: false, photoMode: true));
        }

        [Test]
        public void InTransitionIsTrueOnlyInsideTheMove()
        {
            Assert.IsTrue(CameraModeRules.InTransition(0f, false, false));
            Assert.IsTrue(CameraModeRules.InTransition(0.44f, false, false));
            Assert.IsFalse(CameraModeRules.InTransition(0.45f, false, false));
            Assert.IsFalse(CameraModeRules.InTransition(2f, false, false));
        }

        [Test]
        public void BlendingLensValuesPassesThroughTheModesOwnNumbers()
        {
            var chase = CameraModeRules.For(CameraMode.ChaseDynamic);
            var hood = CameraModeRules.For(CameraMode.HoodBonnet);
            Assert.AreEqual(chase.Distance, CameraModeRules.BlendValue(chase.Distance, hood.Distance, 0f), 0.0001f);
            Assert.AreEqual(hood.Distance, CameraModeRules.BlendValue(chase.Distance, hood.Distance, 1f), 0.0001f);
            float half = CameraModeRules.BlendValue(chase.Distance, hood.Distance, 0.5f);
            Assert.Less(half, chase.Distance);
            Assert.Greater(half, hood.Distance, "the hood is closer than the chase");
            float weight = CameraModeRules.TransitionWeight(0.225f, false, false);
            Assert.AreEqual((chase.Distance + hood.Distance) * 0.5f,
                CameraModeRules.BlendValue(chase.Distance, hood.Distance, weight), 0.0001f);
        }

        [Test]
        public void CyclingStillVisitsEveryModeOnceAndIsUnaffectedByTheMove()
        {
            var mode = CameraMode.ChaseDynamic;
            var seen = new System.Collections.Generic.HashSet<CameraMode>();
            for (int i = 0; i < CameraModeRules.ModeCount; i++)
            {
                seen.Add(mode);
                mode = CameraModeRules.Next(mode);
            }
            Assert.AreEqual(CameraModeRules.ModeCount, seen.Count);
            Assert.AreEqual(CameraMode.ChaseDynamic, mode, "the cycle closes");
            Assert.AreEqual(3, CameraModeRules.ModeCount);
        }
    }
}

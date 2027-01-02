using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase I2, part B: what the expedition truck is made of. The binder
    /// (<c>Presentation/VisualFidelity/VehicleMaterialBinder</c>) writes whatever these rules return, so if a
    /// band drifts — paint that stops dulling under mud, a tyre that goes glossy when wet, glass that loses its
    /// tint, a LEVEL 2 rig that quietly gains a material pass — the drift is caught here instead of on a phone.
    /// </summary>
    public class VehicleMaterialRulesTests
    {
        // ------------------------------------------------------------------------------------------ classification

        [Test]
        public void TheFourFamiliesAreRecognisedByName()
        {
            Assert.AreEqual(VehicleSurfaceClass.Rubber, VehicleMaterialRules.Classify("tyre_fl"));
            Assert.AreEqual(VehicleSurfaceClass.Rubber, VehicleMaterialRules.Classify("Tire_Rear"));
            Assert.AreEqual(VehicleSurfaceClass.Rubber, VehicleMaterialRules.Classify("mudflap_r"));
            Assert.AreEqual(VehicleSurfaceClass.Glass, VehicleMaterialRules.Classify("glass_windscreen"));
            Assert.AreEqual(VehicleSurfaceClass.Glass, VehicleMaterialRules.Classify("Window_Cab"));
            Assert.AreEqual(VehicleSurfaceClass.Metal, VehicleMaterialRules.Classify("front_bumper"));
            Assert.AreEqual(VehicleSurfaceClass.Metal, VehicleMaterialRules.Classify("roof_rack"));
            Assert.AreEqual(VehicleSurfaceClass.Metal, VehicleMaterialRules.Classify("exhaust_tip"));
        }

        [Test]
        public void UnnamedAndUnknownMeshesAreBodyPaint()
        {
            // The common case: a rig whose meshes are called "body" and "body.001" must both be paint.
            Assert.AreEqual(VehicleSurfaceClass.BodyPaint, VehicleMaterialRules.Classify("body"));
            Assert.AreEqual(VehicleSurfaceClass.BodyPaint, VehicleMaterialRules.Classify("body.001"));
            Assert.AreEqual(VehicleSurfaceClass.BodyPaint, VehicleMaterialRules.Classify(null));
            Assert.AreEqual(VehicleSurfaceClass.BodyPaint, VehicleMaterialRules.Classify(string.Empty));
        }

        [Test]
        public void LightsDecalsAndTheWinchCableAreLeftAlone()
        {
            foreach (string name in new[] { "head_lamp", "tail_light", "door_decal", "winch_cable", "badge_front" })
            {
                Assert.AreEqual(VehicleSurfaceClass.Untouched, VehicleMaterialRules.Classify(name), name);
                var sample = VehicleMaterialRules.Sample(VehicleSurfaceClass.Untouched, 0.5f, 0.5f);
                Assert.Less(sample.Metallic, 0f, name + ": an untouched surface must not carry a metallic value");
                Assert.Less(sample.Smoothness, 0f, name + ": an untouched surface must not carry a smoothness");
            }
        }

        // --------------------------------------------------------------------------------------------- paint bands

        [Test]
        public void CleanPaintSitsInsideTheAuthoredBand()
        {
            var clean = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, 0f, 0f);
            Assert.GreaterOrEqual(clean.Metallic, VehicleMaterialRules.PaintMetallicMin);
            Assert.LessOrEqual(clean.Metallic, VehicleMaterialRules.PaintMetallicMax);
            Assert.GreaterOrEqual(clean.Smoothness, VehicleMaterialRules.PaintSmoothnessMin);
            Assert.LessOrEqual(clean.Smoothness, VehicleMaterialRules.PaintSmoothnessMax);
        }

        [Test]
        public void MudDullsPaintToMatteAndRecoversWhenRinsed()
        {
            var clean = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, 0f, 0f);
            var muddy = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, 1f, 0f);
            Assert.AreEqual(VehicleMaterialRules.PaintSmoothnessMuddy, muddy.Smoothness, 0.001f,
                "full dirt must reach the authored matte floor, not approach it");
            Assert.Less(muddy.Metallic, clean.Metallic, "mud is a dielectric: it kills the metallic flake");
            Assert.AreEqual(VehicleMaterialRules.PaintMetallicMuddy, muddy.Metallic, 0.001f);

            // Monotone in between, so there is no visible snap as the mud builds.
            float previous = clean.Smoothness + 0.0001f;
            for (float dirt = 0f; dirt <= 1.0001f; dirt += 0.1f)
            {
                float smoothness = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, dirt, 0f).Smoothness;
                Assert.LessOrEqual(smoothness, previous, "paint must only ever get duller as dirt rises");
                previous = smoothness;
            }

            // Rinsing is the dirt going back to zero: the authored gloss returns exactly.
            var rinsed = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, 0f, 0f);
            Assert.AreEqual(clean.Smoothness, rinsed.Smoothness, 0.0001f);
        }

        [Test]
        public void PaintNeverLeavesItsOwnBounds()
        {
            for (float dirt = 0f; dirt <= 1f; dirt += 0.05f)
            {
                for (float wet = 0f; wet <= 1f; wet += 0.05f)
                {
                    var sample = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, dirt, wet);
                    Assert.GreaterOrEqual(sample.Metallic, 0f);
                    Assert.LessOrEqual(sample.Metallic, 1f);
                    Assert.GreaterOrEqual(sample.Smoothness, VehicleMaterialRules.PaintSmoothnessMuddy);
                    Assert.LessOrEqual(sample.Smoothness, VehicleMaterialRules.PaintSmoothnessMax);
                }
            }
        }

        // -------------------------------------------------------------------------------------------- rubber + glass

        [Test]
        public void TyresAreMatteDielectricsThatDarkenWhenWet()
        {
            var dry = VehicleMaterialRules.Sample(VehicleSurfaceClass.Rubber, 0f, 0f);
            Assert.AreEqual(0f, dry.Metallic, "rubber is never metallic");
            Assert.GreaterOrEqual(dry.Smoothness, VehicleMaterialRules.RubberSmoothnessMin);
            Assert.LessOrEqual(dry.Smoothness, VehicleMaterialRules.RubberSmoothnessMax);

            var wet = VehicleMaterialRules.Sample(VehicleSurfaceClass.Rubber, 0f, 1f);
            Assert.Greater(wet.Smoothness, dry.Smoothness, "a film of water adds a little gloss");
            Assert.LessOrEqual(wet.Smoothness, VehicleMaterialRules.RubberSmoothnessMax,
                "and never turns a tyre into a mirror");
            Assert.Less(VehicleMaterialRules.AlbedoMultiplier(wet), VehicleMaterialRules.AlbedoMultiplier(dry),
                "wet rubber reads darker");
        }

        [Test]
        public void GlassIsNearMirrorUntilItIsFilthy()
        {
            var clean = VehicleMaterialRules.Sample(VehicleSurfaceClass.Glass, 0f, 0f);
            Assert.AreEqual(VehicleMaterialRules.GlassSmoothness, clean.Smoothness, 0.001f);
            Assert.Greater(clean.Metallic, 0f, "the tinted cab glass carries a little metallic tint");
            Assert.Less(clean.Metallic, 0.3f, "…but it is glass, not chrome");

            var filthy = VehicleMaterialRules.Sample(VehicleSurfaceClass.Glass, 1f, 0f);
            Assert.Less(filthy.Smoothness, clean.Smoothness, "dust and mud scatter the reflection");
            Assert.LessOrEqual(filthy.Smoothness, VehicleMaterialRules.GlassSmoothness - 0.20f);
        }

        [Test]
        public void MetalTrimKeepsItsBrushedLookAndWetMetalIsGlossier()
        {
            var dry = VehicleMaterialRules.Sample(VehicleSurfaceClass.Metal, 0f, 0f);
            Assert.AreEqual(VehicleMaterialRules.MetalMetallic, dry.Metallic, 0.001f);
            Assert.AreEqual(VehicleMaterialRules.MetalSmoothness, dry.Smoothness, 0.001f);
            var wet = VehicleMaterialRules.Sample(VehicleSurfaceClass.Metal, 0f, 1f);
            Assert.Greater(wet.Smoothness, dry.Smoothness);
            Assert.GreaterOrEqual(wet.Smoothness, 0.18f);
            Assert.LessOrEqual(wet.Smoothness, 0.60f);
        }

        // ------------------------------------------------------------------------------------------------ wetness

        [Test]
        public void RainSoaksTheRigInSecondsAndItDriesOverHalfAMinute()
        {
            float wet = 0f;
            for (int i = 0; i < 12; i++) wet = VehicleMaterialRules.WetnessStep(wet, 1f, 0f, 0.5f);
            Assert.Greater(wet, 0.85f, "six seconds of real rain soaks the truck");

            float afterDrying = wet;
            for (int i = 0; i < 60; i++) afterDrying = VehicleMaterialRules.WetnessStep(afterDrying, 0f, 0f, 0.5f);
            Assert.AreEqual(0f, afterDrying, 0.02f, "thirty dry seconds and the paint is dry again");
        }

        [Test]
        public void DrivingThroughAFordSoaksItAtOnce()
        {
            float soaked = VehicleMaterialRules.WetnessStep(0f, 0f,
                VehicleWeatheringRules.WashingDepthMeters + 0.05f, 0.016f);
            Assert.AreEqual(1f, soaked, 0.001f, "a ford does not need six seconds");
            Assert.AreEqual(0f, VehicleMaterialRules.WetnessStep(0f, 0f, 0f, 0f), 0.001f,
                "and a zero-length frame changes nothing");
        }

        [Test]
        public void DirtComesFromTheWeatheringRuleNotFromThisOne()
        {
            Assert.AreEqual(0f, VehicleMaterialRules.Dirt01(default(VehicleWeathering)), 0.001f);
            var sample = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint,
                VehicleMaterialRules.Dirt01(default(VehicleWeathering)), 0f);
            Assert.GreaterOrEqual(sample.Smoothness, VehicleMaterialRules.PaintSmoothnessMin);
        }

        // ------------------------------------------------------------------------------------- level parity + text

        [Test]
        public void OnlyLevelThreeAndAboveTouchesMaterials()
        {
            for (int level = 0; level < VehicleMaterialRules.MinimumLevel; level++)
                Assert.IsFalse(VehicleMaterialRules.BindAtLevel(level), "LEVEL " + level + " must stay untouched");
            for (int level = VehicleMaterialRules.MinimumLevel; level <= 9; level++)
                Assert.IsTrue(VehicleMaterialRules.BindAtLevel(level), "LEVEL " + level + " must be bound");
            Assert.AreEqual(3, VehicleMaterialRules.MinimumLevel);
        }

        [Test]
        public void DescribeIsAOneLineDiagnostic()
        {
            var sample = VehicleMaterialRules.Sample(VehicleSurfaceClass.BodyPaint, 0.5f, 0.25f);
            string text = VehicleMaterialRules.Describe(VehicleSurfaceClass.BodyPaint, sample);
            StringAssert.Contains("BodyPaint", text);
            StringAssert.Contains("metallic", text);
            Assert.AreEqual("Untouched (authored)",
                VehicleMaterialRules.Describe(VehicleSurfaceClass.Untouched,
                    VehicleMaterialRules.Sample(VehicleSurfaceClass.Untouched, 0f, 0f)));
        }
    }
}

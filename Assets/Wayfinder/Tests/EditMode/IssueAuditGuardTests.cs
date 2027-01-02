using System;
using System.IO;
using NUnit.Framework;
using Wayfinder.Presentation;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Regression guards for the master-spec audit (ISS-010 tileability, ISS-019 emissive gating, ISS-011 shake
    /// ordering and reduced-motion wiring). Each rule is pinned by a number or by the exact wiring it depends on,
    /// so a later refactor cannot silently reintroduce the bug the spec describes.
    /// </summary>
    public sealed class IssueAuditGuardTests
    {
        // ------------------------------------------------------------------ ISS-010: seamless tiles

        /// <summary>
        /// Every catalogue surface must tile: the wrap seam (last column to first, last row to first) may differ no
        /// more than the ordinary neighbouring-pixel step of the same map. A clamped blur or a non-periodic sine
        /// fails this with a visible line at the tile border.
        /// </summary>
        [Test]
        public void EveryCataloguedHeightfieldTilesWithoutAVisibleSeam()
        {
            const int pixels = 64;
            foreach (var def in PbrCatalog.All)
            {
                float[] h = PbrSetGenerator.BuildHeightfield(def, pixels, 481516UL);
                double interior = 0d;
                int interiorCount = 0;
                for (int y = 0; y < pixels; y++)
                for (int x = 0; x < pixels - 1; x++)
                {
                    interior += Math.Abs(h[y * pixels + x + 1] - h[y * pixels + x]);
                    interiorCount++;
                }
                for (int y = 0; y < pixels - 1; y++)
                for (int x = 0; x < pixels; x++)
                {
                    interior += Math.Abs(h[(y + 1) * pixels + x] - h[y * pixels + x]);
                    interiorCount++;
                }
                double typicalStep = interior / interiorCount;

                double seam = 0d;
                for (int y = 0; y < pixels; y++)
                    seam += Math.Abs(h[y * pixels + (pixels - 1)] - h[y * pixels]);
                for (int x = 0; x < pixels; x++)
                    seam += Math.Abs(h[(pixels - 1) * pixels + x] - h[x]);
                seam /= 2d * pixels;

                // A seam is allowed the same step size as the texture's own detail, with a small absolute floor for
                // flat materials whose typical step is near zero.
                double allowance = 2.5 * typicalStep + 1e-5;
                Assert.LessOrEqual(seam, allowance,
                    def.Id + " has a visible tile seam (wrap step " + seam.ToString("G4") +
                    " vs interior step " + typicalStep.ToString("G4") + ")");
            }
        }

        [Test]
        public void TheBlurWrapsToroidallyAndTheSandRippleIsAnExactIntegerCycle()
        {
            string builder = ReadScript("Presentation/VisualFidelity/PbrMaterialSet.cs");
            StringAssert.Contains("Wrap(x + dx, width)", builder, "blur must wrap neighbours, not clamp them");
            StringAssert.Contains("Wrap(y + dy, rows)", builder, "blur must wrap neighbours, not clamp them");
            StringAssert.Contains("Math.Sin(u * Math.PI * 2.0 * 36.0)", builder,
                "the sand ripple must complete a whole number of cycles across the tile");
            Assert.IsFalse(builder.Contains("Math.Min(width - 1"), "no clamped neighbour indexing may remain");
        }

        // ------------------------------------------------------------------ ISS-019: emissive gate

        [Test]
        public void HdrEmissivesAreGatedToLevelSixAndAbove()
        {
            Assert.AreEqual(6, VisualFidelityProfile.EmissiveMinimumLevel);
            for (int level = 0; level <= 5; level++)
                Assert.IsFalse(VisualFidelityProfile.EmissivesEnabledAt(level), "LEVEL " + level + " must stay dark");
            for (int level = 6; level <= 9; level++)
                Assert.IsTrue(VisualFidelityProfile.EmissivesEnabledAt(level), "LEVEL " + level + " must light windows");
        }

        [Test]
        public void TheScatterViewDefaultsDarkAndRebuildsOnlyOnChange()
        {
            string view = ReadScript("Presentation/VisualFidelity/InstancedScatterView.cs");
            StringAssert.Contains("bool _emissivesEnabled;", view, "emissives must default off");
            StringAssert.Contains("p.EmissiveLit && emissiveMaterial != null && _emissivesEnabled", view,
                "a placement is lit only when the gate is open");
            StringAssert.Contains("if (_emissivesEnabled == enabled) return;", view,
                "the setter must not rebuild batches every frame");
        }

        [Test]
        public void TheDriverOpensTheEmissiveGateFromItsEffectiveProfile()
        {
            string driver = ReadScript("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("_scatterView.SetEmissivesEnabled(VisualFidelityProfile.EmissivesEnabledAt(profile.Level));",
                driver);
        }

        // ------------------------------------------------------------------ ISS-011: shake order + reduced motion

        [Test]
        public void TheShakeDriverRunsAfterTheChaseCameraAndReadsReducedMotion()
        {
            string driver = ReadScript("Presentation/VisualFidelity/VisualFidelityDriver.cs");
            StringAssert.Contains("[DefaultExecutionOrder(200)]", driver,
                "the shake offset must be applied after ChaseCameraBehaviour's smoothing");
            StringAssert.Contains("WeatherMotionRules.CameraShakeAmplitude(speed, profile.CameraShakeAtHighSpeed, reducedCameraMotion)",
                driver, "reduced camera motion must zero the shake amplitude");
            string slice = ReadScript("Presentation/VerticalSliceDriver.cs");
            StringAssert.Contains("_visualFidelity.reducedCameraMotion = _session.Settings.reducedCameraMotion;", slice,
                "the slice must push the setting into the fidelity driver");
        }

        // ------------------------------------------------------------------ helpers

        static string ReadScript(string relative) =>
            File.ReadAllText(Path.Combine(RepoRoot(), "Assets", "Wayfinder", "Scripts",
                relative.Replace('/', Path.DirectorySeparatorChar)));

        static string RepoRoot()
        {
            var dir = new DirectoryInfo(TestContext.CurrentContext.TestDirectory);
            while (dir != null)
            {
                if (Directory.Exists(Path.Combine(dir.FullName, "Assets", "Wayfinder", "Scripts")))
                    return dir.FullName;
                dir = dir.Parent;
            }
            return Directory.GetCurrentDirectory();
        }
    }
}

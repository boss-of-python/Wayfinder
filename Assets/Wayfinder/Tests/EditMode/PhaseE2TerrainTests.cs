using System;
using System.IO;
using System.Linq;
using NUnit.Framework;
using Wayfinder.World;

namespace Wayfinder.Tests
{
    /// <summary>
    /// Phase E2 terrain verification: biome relief shape, road-corridor grading, LEVEL 0 slice parity,
    /// and the cross-language height parity that was silently broken before this phase (KI-068).
    /// </summary>
    public class PhaseE2TerrainTests
    {
        static string ContentDir
        {
            get
            {
                var d = new DirectoryInfo(Directory.GetCurrentDirectory());
                while (d != null && !Directory.Exists(Path.Combine(d.FullName, "Assets", "Wayfinder", "Content")))
                    d = d.Parent;
                return Path.Combine(d.FullName, "Assets", "Wayfinder", "Content");
            }
        }

        static MainlandRouteGraph AuthoredRoutes() =>
            MainlandRouteGraph.FromFile(Path.Combine(ContentDir, "routes.json"));

        [TearDown]
        public void TearDown() => TerrainCorridors.Reset();

        [Test]
        public void ReliefNeverMovesTheLevelZeroVerticalSlice_PHASE_E2()
        {
            var nf = new NoiseField();
            for (float x = NoiseField.SliceMinX; x <= NoiseField.SliceMaxX; x += 16f)
            for (float z = NoiseField.SliceMinZ; z <= NoiseField.SliceMaxZ; z += 16f)
            {
                Assert.AreEqual(0f, nf.ReliefContribution(x, z), 1e-6f,
                    $"relief leaked into the LEVEL 0 slice at ({x},{z})");
                Assert.AreEqual(nf.MacroHeight(x, z), nf.BaseHeight(x, z), 1e-5f,
                    $"slice height changed at ({x},{z})");
            }
        }

        [Test]
        public void ReliefNeverMovesTheGroundUnderAnAuthoredRoad_PHASE_E2()
        {
            var routes = AuthoredRoutes();
            TerrainCorridors.Bind(routes);
            var nf = new NoiseField();

            Assert.IsTrue(TerrainCorridors.IsBound);
            Assert.Greater(TerrainCorridors.BoundEdgeCount, 0);

            int waypoints = 0;
            foreach (var edge in routes.Polylines)
            foreach (var wp in edge.Waypoints)
            {
                waypoints++;
                Assert.AreEqual(0f, TerrainCorridors.DistanceToRoadEdgeMeters(wp.x, wp.z), 1e-3f,
                    $"{edge.Id}: waypoint ({wp.x},{wp.z}) is not on its own road");
                Assert.AreEqual(nf.MacroHeight(wp.x, wp.z), nf.BaseHeight(wp.x, wp.z), 1e-4f,
                    $"{edge.Id}: relief moved the road surface at ({wp.x},{wp.z})");
            }

            Assert.AreEqual(403, waypoints, "the authored network has 403 waypoints; relief must not move any of them");

            // The grading is a corridor, not a global mute: on a waypoint the fade is exactly zero, and
            // 212 m off the network in the highlands the relief is back in force.
            var onRoad = routes.Polylines[0].Waypoints[0];
            Assert.AreEqual(0f, TerrainCorridors.ReliefFade(onRoad.x, onRoad.z), 1e-6f);
            Assert.AreEqual(1f, TerrainCorridors.ReliefFade(1500f, 4700f), 1e-6f,
                "212 m from any authored road the relief should be at full strength");
            Assert.Greater(Math.Abs(nf.ReliefContribution(1500f, 4700f)), 5f,
                "relief must actually exist away from the roads");
        }

        [Test]
        public void ReliefIsDramaticInTheMountainsAndFlatInTheWetlands_PHASE_E2()
        {
            var nf = new NoiseField();

            (float min, float max) ReliefSpread(float cx, float cz, float half)
            {
                float min = float.MaxValue, max = float.MinValue;
                for (float x = cx - half; x <= cx + half; x += 40f)
                for (float z = cz - half; z <= cz + half; z += 40f)
                {
                    float r = nf.ReliefContribution(x, z);
                    min = Math.Min(min, r);
                    max = Math.Max(max, r);
                }
                return (min, max);
            }

            var highlands = ReliefSpread(1680f, 5300f, 700f);
            var canyon = ReliefSpread(4700f, 4500f, 700f);
            var forest = ReliefSpread(1100f, 2400f, 600f);
            var wetlands = ReliefSpread(3328f, 768f, 500f);

            float highlandsSpread = highlands.max - highlands.min;
            float canyonSpread = canyon.max - canyon.min;
            float forestSpread = forest.max - forest.min;
            float wetlandsSpread = wetlands.max - wetlands.min;

            Assert.Greater(highlandsSpread, 40f, $"Highlands relief spread {highlandsSpread:F1} m is not alpine");
            Assert.Greater(canyonSpread, 30f, $"Canyon relief spread {canyonSpread:F1} m is not mesa-like");
            Assert.Greater(forestSpread, 15f, $"Forest relief spread {forestSpread:F1} m is not rolling");
            Assert.Less(wetlandsSpread, 18f,
                $"Wetlands relief spread {wetlandsSpread:F1} m should stay braided, not mountainous");

            Assert.Greater(highlandsSpread, wetlandsSpread * 3f,
                "the highlands must read as far more dramatic than the tidal plain");
            Assert.Greater(canyonSpread, wetlandsSpread * 2f,
                "the canyon must read as far more dramatic than the tidal plain");
        }

        [Test]
        public void HeightsStayDeterministicFiniteAndInsideTheVerticalBand_PHASE_E2()
        {
            var a = new NoiseField();
            var b = new NoiseField();
            float worst = 0f;
            float worstSlope = 0f;
            for (float x = 16f; x < WorldConstants.WorldSizeMeters; x += 61f)
            for (float z = 16f; z < WorldConstants.WorldSizeMeters; z += 67f)
            {
                float h = a.BaseHeight(x, z);
                Assert.IsFalse(float.IsNaN(h) || float.IsInfinity(h), $"non-finite height at ({x},{z})");
                Assert.That(h, Is.InRange(WorldConstants.TerrainMinY - 6f, WorldConstants.TerrainMaxY + 6f),
                    $"height {h:F1} m at ({x},{z}) left the −20..520 m band");
                worst = Math.Max(worst, Math.Abs(h - b.BaseHeight(x, z)));
                worstSlope = Math.Max(worstSlope, a.SlopeDegrees(x, z, 8f));
            }

            Assert.AreEqual(0f, worst, "two NoiseField instances must agree exactly");
            Assert.Less(worstSlope, 80f, $"slope {worstSlope:F1}° is not terrain, it is a wall");
        }

        /// <summary>
        /// KI-068 guard. Before Phase E2 the authoring mirror in Tools/Validation/formula_checks.py and
        /// the runtime generator disagreed — different octave seeding and a different lattice hash — so
        /// every authored height in Content/ was computed on a terrain the game never builds (up to 88 m
        /// off at road waypoints, and mask counts 7,518 vs 7,362). Both sides now pin these samples:
        /// change one model without the other and this test or formula_checks.py fails immediately.
        /// </summary>
        [Test]
        public void RuntimeHeightsMatchTheAuthoringMirrorPins_KI068()
        {
            var routes = AuthoredRoutes();
            TerrainCorridors.Bind(routes);
            var nf = new NoiseField();

            var pins = new (float x, float z, float height)[]
            {
                (600f, 3400f, 156.087f),
                (2400f, 1800f, 58.980f),
                (4200f, 4900f, 222.769f),
                (1500f, 4700f, 423.288f),
                (3500f, 900f, 25.822f),
                (5000f, 2500f, 110.649f),
            };

            foreach (var pin in pins)
            {
                Assert.AreEqual(pin.height, nf.BaseHeight(pin.x, pin.z), 0.01f,
                    $"({pin.x},{pin.z}) drifted from the authoring mirror's pinned height");
            }
        }

        [Test]
        public void CountableMaskStillCoversTheMainlandWithReliefAndKeepsHomeReachable_PHASE_E2()
        {
            var routes = AuthoredRoutes();
            TerrainCorridors.Bind(routes);
            var nf = new NoiseField();
            var mask = nf.BuildCountableMask();

            int cells = mask.CountSet();
            Assert.Greater(cells, 7000,
                $"countable mask shrank to {cells} cells; relief must not swallow the mainland");

            var (hx, hz) = WorldConstants.MapCellOf(WorldConstants.ForestRelayAnchor.x, WorldConstants.ForestRelayAnchor.z);
            Assert.IsTrue(mask.Get(hx, hz), "the home forest relay stays on countable land");
            Assert.IsFalse(mask.Get(0, 0), "the open ocean corner stays uncountable");
        }
    }
}

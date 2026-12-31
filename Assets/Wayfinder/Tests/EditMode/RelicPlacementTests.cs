using System;
using System.Collections.Generic;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Persistence;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    /// <summary>
    /// KI-047: the relics were the one collectible with no meaningful place in the world. They have carried
    /// `positionHint` coordinates, a biome and a reward key for a while, and the sensor sweep, the field prompt
    /// and `CollectRelic` all read them — but nobody had ever checked that the coordinates agree with the biome
    /// the relic claims, that the relic is reachable rather than floating in the ocean, or that a real session
    /// can actually pick one up. Two of the five wetlands relics were standing in the forest: the world's own
    /// biome map put them there, which quietly made the forest set seven relics deep and the wetlands three.
    /// </summary>
    public class RelicPlacementTests
    {
        /// <summary>Close enough to feel deliberate, far enough not to overlap a sensor blip with its neighbour.</summary>
        public const float MinimumRelicSpacingMeters = 250f;

        string _root;

        [SetUp]
        public void SetUp() => _root = NewTempRoot();

        [TearDown]
        public void TearDown() => DeleteRoot(_root);

        static IEnumerable<RelicDefinition> AllRelics() => Content.Relics.Values;

        [Test]
        public void EveryBiomeShipsItsOwnSet()
        {
            var perBiome = new Dictionary<string, int>();
            foreach (var relic in AllRelics())
            {
                perBiome.TryGetValue(relic.Biome, out int count);
                perBiome[relic.Biome] = count + 1;
            }

            Assert.AreEqual(25, Content.Relics.Count, "relics.json defines five relics for each of five biomes");
            Assert.AreEqual(5, perBiome.Count, "five biomes, not four and not six");
            foreach (var kv in perBiome)
                Assert.AreEqual(5, kv.Value, kv.Key + " must ship exactly five relics");
            foreach (string biome in perBiome.Keys)
                Assert.AreEqual(5, Content.RelicSets[biome].Count,
                    "the relic set the Atlas and the reward ledger use must agree with the content");
        }

        [Test]
        public void EveryRelicStandsInTheBiomeItClaims()
        {
            var problems = new List<string>();
            foreach (var relic in AllRelics())
            {
                var actual = WorldHydrology.NearestBiome(relic.Position.X, relic.Position.Z);
                string claimed = relic.Biome;
                if (!string.Equals(actual.ToString().ToLowerInvariant(), claimed, StringComparison.Ordinal))
                    problems.Add($"{relic.Id} claims {claimed} but stands in {actual} " +
                                 $"({relic.Position.X:0}, {relic.Position.Z:0})");
            }
            CollectionAssert.IsEmpty(problems,
                "a relic in the wrong biome breaks its set, the Atlas count and the certificate");
        }

        [Test]
        public void EveryRelicIsInsideTheWorldAndAboveWater()
        {
            var noise = new NoiseField();
            var problems = new List<string>();
            foreach (var relic in AllRelics())
            {
                float x = relic.Position.X, z = relic.Position.Z;
                if (!WorldConstants.InBounds(x, z))
                {
                    problems.Add($"{relic.Id} is outside the world at ({x:0}, {z:0})");
                    continue;
                }
                float water = WorldHydrology.WaterDepthAt(x, z, WetlandWaterState.LowWater, noise);
                float height = noise.BaseHeight(x, z);
                if (water > 0.01f)
                    problems.Add($"{relic.Id} stands in {water:0.00} m of water");
                if (height <= WorldConstants.SeaLevelY)
                    problems.Add($"{relic.Id} is below sea level ({height:0.0} m)");
            }
            CollectionAssert.IsEmpty(problems, "a relic you cannot park next to is a relic nobody can collect");
        }

        [Test]
        public void NoTwoRelicsSitOnTopOfEachOther()
        {
            var relics = new List<RelicDefinition>(AllRelics());
            for (int i = 0; i < relics.Count; i++)
            {
                for (int j = i + 1; j < relics.Count; j++)
                {
                    float dx = relics[i].Position.X - relics[j].Position.X;
                    float dz = relics[i].Position.Z - relics[j].Position.Z;
                    float distance = (float)Math.Sqrt(dx * dx + dz * dz);
                    Assert.GreaterOrEqual(distance, MinimumRelicSpacingMeters,
                        relics[i].Id + " and " + relics[j].Id + " are " + distance.ToString("0") + " m apart");
                }
            }
        }

        [Test]
        public void TheSensorPulsesForAPlacedRelicAndStopsOnceItIsRecovered()
        {
            var session = NewGame(new SaveService(_root));
            session.Depart();

            var relic = Content.Relics["relic.forest.03"];
            var readings = session.SensorScan(relic.Position.X, relic.Position.Z);
            // SensorLoop.Reading is a struct, so List.Find would hand back a default instead of null and make
            // both of these assertions vacuous — Exists is the honest question here.
            Assert.IsTrue(readings.Exists(r => r.Id == relic.Id),
                "standing on an uncollected relic must produce a sensor blip");
            Assert.AreEqual(0f, readings.Find(r => r.Id == relic.Id).DistanceM, 0.5f);

            Ok(session.CollectRelic(relic.Id), "collecting the relic the sensor just found");
            Assert.IsTrue(session.Discovery.HasRelic(relic.Id));
            var after = session.SensorScan(relic.Position.X, relic.Position.Z);
            Assert.IsFalse(after.Exists(r => r.Id == relic.Id), "a recovered relic is no longer a signal");
        }

        [Test]
        public void ARelicCollectedAtItsPositionReachesTheCertificate()
        {
            var session = NewGame(new SaveService(_root));
            session.Depart();
            var relic = Content.Relics["relic.wetlands.05"];

            Ok(session.CollectRelic(relic.Id), "collecting a wetlands relic at its placed position");
            Assert.IsTrue(session.Discovery.HasRelic(relic.Id));
            Assert.AreEqual(1, session.RelicsFoundInSet("wetlands"));

            var certificate = ExpeditionCertificateModel.Derive(session.CaptureSnapshot());
            Assert.AreEqual(1, certificate.RelicsFound, "the certificate counts what the save recorded");
            Assert.AreEqual(25, certificate.RelicsTotal);
        }

        [Test]
        public void TheWholeForestSetCanBeRecovered()
        {
            var session = NewGame(new SaveService(_root));
            session.Depart();
            foreach (string id in Content.RelicSets["forest"])
                Ok(session.CollectRelic(id), "collecting " + id);

            Assert.IsTrue(session.IsRelicSetComplete("forest"));
            Assert.AreEqual(5, session.RelicsFoundInSet("forest"));
            var certificate = ExpeditionCertificateModel.Derive(session.CaptureSnapshot());
            Assert.AreEqual(5, certificate.RelicsFound);
        }
    }
}

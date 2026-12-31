using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text;
using NUnit.Framework;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.World;
using static Wayfinder.Tests.CampaignTestKit;

namespace Wayfinder.Tests
{
    public class StreamingAssetTests
    {
        string _tempRoot;

        [SetUp]
        public void SetUp() => _tempRoot = NewTempRoot();

        [TearDown]
        public void TearDown() => DeleteRoot(_tempRoot);

        [Test]
        public void CanonicalCatalogHasExactlySixtyRequired3DStreamingAssets()
        {
            Assert.IsTrue(CampaignContent.RequiredFiles.Contains("streaming_assets.json"));
            Assert.AreEqual(60, StreamingAssetCatalog.RequiredAssetCount);
            Assert.AreEqual(StreamingAssetCatalog.RequiredAssetCount, Content.StreamingAssets.Count);
            foreach (string requiredId in StreamingAssetCatalog.RequiredAssetIds)
            {
                Assert.IsTrue(Content.StreamingAssets.TryGetValue(requiredId, out var def),
                    $"Missing required 3D streaming asset '{requiredId}'");
                Assert.IsTrue(def.Required, $"Streaming asset '{requiredId}' must be marked required");
                Assert.AreEqual("obj", def.Format);
                Assert.IsTrue(StreamingAssetCatalog.IsLegalLicense(def),
                    $"Streaming asset '{requiredId}' has an illegal licence '{def.License}'");
                Assert.Greater(def.VertexCount, 0);
                Assert.Greater(def.TriangleCount, 0);
                Assert.LessOrEqual(def.TriangleCount, def.MaxTrianglesLod0);
                StringAssert.StartsWith("StreamingModels/", StreamingAssetCatalog.ResourceStemFor(def));
            }
        }

        [Test]
        public void AllSixtyStreamingAssetsExistOnDiskAndProduceValidFlattenedMeshBuffers()
        {
            var loaded = StreamingAssetCatalog.LoadAllAndVerifyFromDisk(Content.StreamingAssets, StreamingAssetsDir);
            Assert.AreEqual(StreamingAssetCatalog.RequiredAssetCount, loaded.Count);

            foreach (var def in Content.StreamingAssets.Values)
            {
                string fullPath = Path.Combine(StreamingAssetsDir,
                    def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                byte[] rawBytes = File.ReadAllBytes(fullPath);

                // Ensure LF line endings (no CRLF) for cross-platform Git safety
                for (int i = 0; i < rawBytes.Length - 1; i++)
                {
                    if (rawBytes[i] == (byte)'\r' && rawBytes[i + 1] == (byte)'\n')
                        Assert.Fail($"Streaming asset '{def.Id}' contains CRLF line endings at byte {i}");
                }

                ObjMeshData mesh = StreamingAssetCatalog.VerifyAssetContent(def, rawBytes);
                Assert.AreEqual(def.VertexCount, mesh.Vertices.Count);
                Assert.AreEqual(def.UvCount, mesh.Uvs.Count);
                Assert.AreEqual(def.NormalCount, mesh.Normals.Count);
                Assert.AreEqual(def.TriangleCount, mesh.Triangles.Count);

                // Verify flattened GPU/collider buffers (both CW Unity winding and CCW OBJ winding)
                FlattenedMeshBuffers flatCw = mesh.ToFlattenedBuffers(clockwiseWinding: true);
                FlattenedMeshBuffers flatCcw = mesh.ToFlattenedBuffers(clockwiseWinding: false);
                Assert.AreEqual(def.Id, flatCw.ObjectName);
                Assert.AreEqual(def.TriangleCount * 3, flatCw.Triangles.Length);
                Assert.AreEqual(flatCw.Positions.Length, flatCw.Uvs.Length);
                Assert.AreEqual(flatCw.Positions.Length, flatCw.Normals.Length);
                Assert.Greater(flatCw.Positions.Length, 0);

                for (int t = 0; t < def.TriangleCount; t++)
                {
                    int b = t * 3;
                    Assert.AreEqual(flatCcw.Triangles[b], flatCw.Triangles[b]);
                    Assert.AreEqual(flatCcw.Triangles[b + 1], flatCw.Triangles[b + 2]);
                    Assert.AreEqual(flatCcw.Triangles[b + 2], flatCw.Triangles[b + 1]);
                    for (int k = 0; k < 3; k++)
                    {
                        int vIdx = flatCw.Triangles[b + k];
                        Assert.GreaterOrEqual(vIdx, 0);
                        Assert.Less(vIdx, flatCw.Positions.Length);
                    }
                }
            }
        }

        [Test]
        public void MissingStreamingAssetFileOnDiskThrowsFileNotFoundException()
        {
            string modelsDir = Path.Combine(_tempRoot, "Models");
            Directory.CreateDirectory(modelsDir);
            foreach (var def in Content.StreamingAssets.Values)
            {
                string src = Path.Combine(StreamingAssetsDir, def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                string dst = Path.Combine(_tempRoot, def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                File.Copy(src, dst, overwrite: true);
            }

            string victimPath = Path.Combine(_tempRoot,
                Content.StreamingAssets["veh.scout.s1.chassis"].RelativePath.Replace('/', Path.DirectorySeparatorChar));
            File.Delete(victimPath);

            Assert.Throws<FileNotFoundException>(() =>
                StreamingAssetCatalog.VerifyAllOnDisk(Content.StreamingAssets, _tempRoot));
        }

        [Test]
        public void TamperedStreamingAssetBytesThrowSha256Mismatch()
        {
            var def = Content.StreamingAssets["env.landmark.watchtower"];
            string fullPath = Path.Combine(StreamingAssetsDir,
                def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            byte[] rawBytes = File.ReadAllBytes(fullPath);
            byte[] tampered = Encoding.UTF8.GetBytes(Encoding.UTF8.GetString(rawBytes) + "\n# tampered\n");

            var ex = Assert.Throws<InvalidDataException>(() =>
                StreamingAssetCatalog.VerifyAssetContent(def, tampered));
            StringAssert.Contains("SHA-256 mismatch", ex.Message);
        }

        [Test]
        public void MissingRequiredStreamingAssetInManifestThrowsInvalidDataException()
        {
            var files = new Dictionary<string, string>();
            foreach (string name in CampaignContent.RequiredFiles)
                files[name] = File.ReadAllText(Path.Combine(ContentDir, name));

            var subset = Content.StreamingAssets.Values.Take(StreamingAssetCatalog.RequiredAssetCount - 1).ToList();
            files["streaming_assets.json"] = Newtonsoft.Json.JsonConvert.SerializeObject(subset);

            var ex = Assert.Throws<InvalidDataException>(() => CampaignContent.FromJson(files));
            StringAssert.Contains("streaming_assets.json", ex.Message);
        }

        [Test]
        public void AllSixtyRequiredAssetsAreActivelyBoundAcrossVehiclesWorldAndBiomes()
        {
            var bound = StreamingAssetBindings.CollectAllBoundAssetIds();
            Assert.AreEqual(StreamingAssetCatalog.RequiredAssetCount, bound.Count,
                $"Expected all {StreamingAssetCatalog.RequiredAssetCount} required 3D streaming assets to be bound, got {bound.Count}: " +
                string.Join(", ", StreamingAssetCatalog.RequiredAssetIds.Except(bound)));

            foreach (string requiredId in StreamingAssetCatalog.RequiredAssetIds)
            {
                Assert.IsTrue(bound.Contains(requiredId),
                    $"Required 3D asset '{requiredId}' is not bound in StreamingAssetBindings");
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(requiredId),
                    $"Required 3D asset '{requiredId}' missing from Content.StreamingAssets");
            }
        }

        [Test]
        public void EveryBiomeMixesSeveralDistinctStreamingSpeciesAndStructures()
        {
            // Phase E1: no biome may fall back to a single silhouette pair. Each biome must have at
            // least 4 scatter species, all bound to distinct verified assets, and at least 3 distinct
            // structure set pieces that the world can place.
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                var rules = WorldScatterSurface.DefaultBiomeRules(biome);
                Assert.GreaterOrEqual(rules.Length, 4, $"{biome} has too few scatter species");

                var species = new HashSet<string>(StringComparer.Ordinal);
                var assets = new HashSet<string>(StringComparer.Ordinal);
                var layers = new HashSet<int>();
                foreach (var rule in rules)
                {
                    Assert.IsTrue(species.Add(rule.SpeciesId), $"{biome} repeats species '{rule.SpeciesId}'");
                    Assert.IsTrue(layers.Add(rule.LayerId), $"{biome} repeats scatter layer {rule.LayerId}");
                    string assetId = StreamingAssetBindings.ScatterSpeciesAssetFor(rule.SpeciesId);
                    Assert.IsTrue(Content.StreamingAssets.ContainsKey(assetId),
                        $"{biome} species '{rule.SpeciesId}' resolved to unknown asset '{assetId}'");
                    assets.Add(assetId);
                }

                Assert.GreaterOrEqual(assets.Count, 4, $"{biome} does not use at least 4 distinct meshes");

                var pieces = new HashSet<string>(StringComparer.Ordinal);
                for (int i = 0; i < 6; i++)
                {
                    string piece = StreamingAssetBindings.StructureSetPieceFor(biome, i);
                    pieces.Add(piece);
                    Assert.IsTrue(Content.StreamingAssets.ContainsKey(piece),
                        $"{biome} set piece {i} resolved to unknown asset '{piece}'");
                }

                Assert.GreaterOrEqual(pieces.Count, 3, $"{biome} has too few distinct structure set pieces");

                // Rotation must be stable: the same index always returns the same piece.
                Assert.AreEqual(StreamingAssetBindings.StructureSetPieceFor(biome, 2),
                    StreamingAssetBindings.StructureSetPieceFor(biome, 2));
            }
        }

        [Test]
        public void BiomeSetPiecesUseGroundDatumAndSitInsideTheirTriangleBudgets()
        {
            var structureIds = new HashSet<string>(StringComparer.Ordinal);
            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
                foreach (string id in StreamingAssetBindings.StructureSetPiecesFor(biome))
                    structureIds.Add(id);

            Assert.GreaterOrEqual(structureIds.Count, 20, "Phase E1 should add at least 20 structure set pieces");

            foreach (string id in structureIds)
            {
                var def = Content.StreamingAssets[id];
                Assert.AreEqual("ground_datum_y0", def.PivotConvention, $"{id} must sit on the ground datum");
                Assert.LessOrEqual(def.TriangleCount, def.MaxTrianglesLod0, $"{id} exceeds its bracket budget");
                Assert.GreaterOrEqual(def.TriangleCount, 100, $"{id} is too simple for a Phase E1 set piece");
                Assert.LessOrEqual(def.TriangleCount, 900, $"{id} exceeds the 900-triangle hero bracket");
            }
        }

        [Test]
        public void EveryPlayableVehicleHasDistinctChassisAndAxleCenteredWheelAssets()
        {
            var chassisSet = new HashSet<string>();
            var wheelSet = new HashSet<string>();
            foreach (string vehicleId in StreamingAssetBindings.AllVehicleIds)
            {
                string chassisId = StreamingAssetBindings.ChassisForVehicle(vehicleId);
                string wheelId = StreamingAssetBindings.WheelForVehicle(vehicleId);
                Assert.IsTrue(chassisSet.Add(chassisId), $"Duplicate chassis binding '{chassisId}' for '{vehicleId}'");
                Assert.IsTrue(wheelSet.Add(wheelId), $"Duplicate wheel binding '{wheelId}' for '{vehicleId}'");

                var chassisDef = Content.StreamingAssets[chassisId];
                var wheelDef = Content.StreamingAssets[wheelId];
                Assert.AreEqual("vehicle", chassisDef.Category);
                Assert.AreEqual("vehicle_wheel", wheelDef.Category);
                Assert.AreEqual("axle_center", wheelDef.PivotConvention);
                Assert.AreEqual("ground_datum_y0", chassisDef.PivotConvention);
            }
            Assert.AreEqual(4, chassisSet.Count);
            Assert.AreEqual(4, wheelSet.Count);
        }

        [Test]
        public void AllCampaignWorldEntitiesResolveToVerifiedStreamingAssets()
        {
            foreach (var garage in Content.Garages.Values)
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(StreamingAssetBindings.GarageBuildingFor(garage.Id)),
                    $"Garage '{garage.Id}' failed to resolve to a verified 3D asset");

            foreach (var lm in Content.Landmarks.Values)
            {
                var biome = WorldHydrology.NearestBiome(lm.Position.X, lm.Position.Z);
                string assetId = StreamingAssetBindings.LandmarkAssetFor(lm.Id, lm.Vista, biome);
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(assetId),
                    $"Landmark '{lm.Id}' resolved to unknown 3D asset '{assetId}'");
            }

            foreach (var site in Content.Slice.InspectTargets)
            {
                string assetId = StreamingAssetBindings.WorldSiteAssetFor(site.Id, "inspect", WorldBiome.Forest);
                Assert.IsTrue(Content.StreamingAssets.ContainsKey(assetId),
                    $"Inspect site '{site.Id}' resolved to unknown 3D asset '{assetId}'");
            }

            foreach (WorldBiome biome in Enum.GetValues(typeof(WorldBiome)))
            {
                foreach (var rule in WorldScatterSurface.DefaultBiomeRules(biome))
                {
                    string assetId = StreamingAssetBindings.ScatterSpeciesAssetFor(rule.SpeciesId);
                    Assert.IsTrue(Content.StreamingAssets.ContainsKey(assetId),
                        $"Biome scatter rule '{rule.SpeciesId}' ({biome}) resolved to unknown 3D asset '{assetId}'");
                }
            }
        }

        /// <summary>
        /// Floor for a hero mesh: structures, landmarks, vehicles and their wheels are the silhouettes the
        /// player looks at for seconds, so a 40-triangle blob would be a placeholder, not an asset.
        /// </summary>
        private const int HeroMeshTriangleFloor = 100;

        /// <summary>
        /// Floor for a scatter prop. Phase M5 Batch 2 imported Kenney trees, rocks and reeds that are far
        /// cheaper than a set piece (a 35-triangle basalt column, a 44-triangle signpost), and the world
        /// scatters them by the hundred, so the E1 floor of 100 cannot apply to them. The floor still
        /// catches a degenerate or truncated mesh.
        /// </summary>
        private const int ScatterMeshTriangleFloor = 20;

        /// <summary>The hero ceiling from §14.2 / E1 also applies to every imported CC0 mesh.</summary>
        private const int ImportedMeshTriangleCeiling = 900;

        [Test]
        public void ImportedCc0MeshesRecordTheirUrlAndPackAndStayInsideTheirBracket()
        {
            var imported = Content.StreamingAssets.Values
                .Where(def => def.License == "CC0 1.0")
                .ToArray();

            Assert.GreaterOrEqual(imported.Length, 20,
                "Phase M5 imports the Kenney structures, vehicles, wheels and scatter props; a regression toward zero means the import was reverted");

            foreach (var def in imported)
            {
                Assert.IsTrue(StreamingAssetCatalog.IsLegalLicense(def),
                    $"{def.Id}: a CC0 mesh must carry an absolute sourceUrl and a packName (LEGAL-01)");
                StringAssert.StartsWith("https://", def.SourceUrl, $"{def.Id}: source URL must be https");
                StringAssert.Contains("CC0", def.PackName, $"{def.Id}: the pack credit must state the licence");
                Assert.AreEqual("Tools/Art/import_cc0_assets.py", def.Generator,
                    $"{def.Id}: only the importer may write a CC0 row");

                if (def.Category == "vehicle_wheel")
                    Assert.AreEqual("axle_center", def.PivotConvention,
                        $"{def.Id}: a wheel pivots on its axle so it can spin with the collider");
                else
                    Assert.AreEqual("ground_datum_y0", def.PivotConvention,
                        $"{def.Id}: everything else sits on the ground datum");

                Assert.LessOrEqual(def.TriangleCount, def.MaxTrianglesLod0, $"{def.Id} exceeds its own bracket");
                int floor = def.Category == "tree" || def.Category == "rock" || def.Category == "prop"
                    ? ScatterMeshTriangleFloor
                    : HeroMeshTriangleFloor;
                Assert.GreaterOrEqual(def.TriangleCount, floor,
                    $"{def.Id}: {def.TriangleCount} triangles is below the {(floor == HeroMeshTriangleFloor ? "hero" : "scatter")} floor");
                Assert.LessOrEqual(def.TriangleCount, ImportedMeshTriangleCeiling,
                    $"{def.Id}: imported meshes stay inside the 900-triangle hero bracket");
                Assert.Greater(def.BoundsMax.y - def.BoundsMin.y, 0.2f,
                    $"{def.Id}: a flat mesh has no silhouette to stream");
            }

            // The revision pinned in the manifest is what makes the CC0 claim checkable later.
            var garage = Content.StreamingAssets["env.hub.outpost_garage"];
            StringAssert.Contains("/Starter-Kit-City-Builder/blob/", garage.SourceUrl);
            StringAssert.Contains("building-garage.glb", garage.SourceUrl);

            // Batch 2 meshes come from the pinned Kenney library mirror, one file per vehicle body, so
            // no two rigs share a silhouette.
            var scout = Content.StreamingAssets["veh.scout.s1.chassis"];
            StringAssert.Contains("/shorepine/kenney/blob/", scout.SourceUrl);
            StringAssert.Contains("3d/car/suv.glb", scout.SourceUrl);
            Assert.AreNotEqual(Content.StreamingAssets["veh.mule.m2.chassis"].SourceUrl, scout.SourceUrl);
            Assert.AreNotEqual(Content.StreamingAssets["veh.lynx.l3.chassis"].SourceUrl, scout.SourceUrl);
            Assert.AreNotEqual(Content.StreamingAssets["veh.atlas.a4.chassis"].SourceUrl, scout.SourceUrl);
        }

        [Test]
        public void AProjectGeneratedMeshNeedsNoSourceButACc0OneDoes()
        {
            var generated = new StreamingAssetDefinition
            {
                Id = "env.tree.forest_pine",
                License = "Project-owned generated"
            };
            Assert.IsTrue(StreamingAssetCatalog.IsLegalLicense(generated));

            var cc0WithoutProvenance = new StreamingAssetDefinition
            {
                Id = "env.hub.outpost_garage",
                License = "CC0 1.0"
            };
            Assert.IsFalse(StreamingAssetCatalog.IsLegalLicense(cc0WithoutProvenance),
                "a bare 'CC0 1.0' string is not provenance");

            cc0WithoutProvenance.SourceUrl = "https://example.com/building.glb";
            Assert.IsFalse(StreamingAssetCatalog.IsLegalLicense(cc0WithoutProvenance),
                "the pack credit is part of the claim");

            cc0WithoutProvenance.PackName = "Example · Pack (assets CC0 1.0)";
            Assert.IsTrue(StreamingAssetCatalog.IsLegalLicense(cc0WithoutProvenance));

            var ccBy = new StreamingAssetDefinition
            {
                Id = "env.tree.forest_birch",
                License = "CC-BY 4.0",
                SourceUrl = "https://example.com/x.glb",
                PackName = "Example"
            };
            Assert.IsFalse(StreamingAssetCatalog.IsLegalLicense(ccBy), "CC-BY can never cover shipped art");
            Assert.IsFalse(StreamingAssetCatalog.IsLegalLicense(null));
        }
    }
}

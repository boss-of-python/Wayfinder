using System.IO;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using Wayfinder.Editor;
using Wayfinder.Platform;
using Wayfinder.Presentation;
using Wayfinder.Simulation;

namespace Wayfinder.Tests
{
    /// <summary>Run after Setup Project in Unity EditMode. Not included in headless C# tests.</summary>
    public class ProjectSetupTests
    {
        [Test]
        public void GeneratedInputMatchesAuthoritativeSource()
        {
            var resource = Resources.Load<TextAsset>("WayfinderControls");
            Assert.IsNotNull(resource, "Run Setup Project first");
            Assert.AreEqual(File.ReadAllText("Assets/Wayfinder/Content/Input/WayfinderControls.inputactions"), resource.text);
        }

        [Test]
        public void QualityAndPipelineAreConfigured()
        {
            CollectionAssert.AreEqual(new[] { "BatteryLow", "Balanced", "High" }, QualitySettings.names);
            Assert.IsNotNull(GraphicsSettings.defaultRenderPipeline);
            Assert.IsNotNull(AssetDatabase.LoadMainAssetAtPath(ProjectSetup.PipelinePath));
        }

        [Test]
        public void AndroidReleaseAndDevelopmentHaveDifferentArtifactFormats()
        {
            Assert.IsTrue(BuildCommands.AndroidDevPath.EndsWith(".apk"));
            Assert.IsTrue(BuildCommands.AndroidReleasePath.EndsWith(".aab"));
        }

        [Test]
        public void GeneratedProvingGroundHasPersistentRigAndInputReferences()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene(SceneBuilder.ScenesDir + "/PhysicsTestGround.unity");
                var driver = Object.FindFirstObjectByType<ProvingGroundDriver>();
                Assert.IsNotNull(driver);
                Assert.IsNotNull(driver.vehicle);
                Assert.IsNotNull(driver.input);
                Assert.IsNotNull(driver.chaseCamera);
                Assert.AreEqual(driver.vehicle.transform, driver.chaseCamera.target);
                var fidelity = Object.FindFirstObjectByType<VisualFidelityDriver>();
                Assert.IsNotNull(fidelity);
                Assert.AreEqual(SceneBuilder.DefaultRequestedVisualLevel, fidelity.requestedLevel);
                Assert.IsTrue(fidelity.useTierOverride);
                Assert.AreEqual(VisualFidelityTier.High, fidelity.visualTier);
                var vehicle = driver.vehicle;
                Assert.AreEqual(Vector3.one, vehicle.transform.localScale, "WheelCollider root must not be non-uniformly scaled");
                Assert.IsNotNull(vehicle.wheelFrontLeft);
                Assert.IsNotNull(vehicle.wheelFrontRight);
                Assert.IsNotNull(vehicle.wheelRearLeft);
                Assert.IsNotNull(vehicle.wheelRearRight);
                foreach (var behaviour in Object.FindObjectsByType<MonoBehaviour>(FindObjectsSortMode.None))
                {
                    var script = MonoScript.FromMonoBehaviour(behaviour);
                    Assert.IsNotNull(script, behaviour.name + " must have a serializable script reference");
                    Assert.AreEqual(behaviour.GetType(), script.GetClass());
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        [Test]
        public void CampaignContentIsCopiedToResourcesVerbatim()
        {
            foreach (var name in Wayfinder.Campaign.CampaignContent.RequiredFiles)
            {
                var asset = Resources.Load<TextAsset>(ProjectSetup.CampaignContentResourcesDir.Substring(
                    "Assets/Wayfinder/Resources/".Length) + "/" + Path.GetFileNameWithoutExtension(name));
                Assert.IsNotNull(asset, name + " missing from Resources — run Setup Project");
                Assert.AreEqual(File.ReadAllText(ProjectSetup.CanonicalContentDir + "/" + name), asset.text, name + " is stale");
            }
        }

        [Test]
        public void Required3DStreamingAssetsArePresentAndVerified()
        {
            Assert.DoesNotThrow(() => ProjectSetup.VerifyStreamingAssets());
            var content = Wayfinder.Campaign.CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir);
            Assert.AreEqual(Wayfinder.World.StreamingAssetCatalog.RequiredAssetCount, content.StreamingAssets.Count);
            StreamingMeshLoader.ClearCache();
            foreach (var def in content.StreamingAssets.Values)
            {
                var resource = Resources.Load<TextAsset>(Wayfinder.World.StreamingAssetCatalog.ResourceStemFor(def));
                Assert.IsNotNull(resource, def.Id + " missing from Resources/StreamingModels — run Setup Project");
                var mesh = StreamingMeshLoader.LoadMesh(def.Id, content);
                Assert.IsNotNull(mesh);
                Assert.AreEqual(def.Id, mesh.name);
            }
        }

        [Test]
        public void GeneratedVerticalSliceHasDriverAtTheGarageSpawn()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene(SceneBuilder.ScenesDir + "/VerticalSlice.unity");
                var driver = Object.FindFirstObjectByType<VerticalSliceDriver>();
                Assert.IsNotNull(driver);
                Assert.IsNotNull(driver.vehicle);
                Assert.IsNotNull(driver.input);
                Assert.IsNotNull(driver.chaseCamera);
                Assert.AreEqual(driver.vehicle.transform, driver.chaseCamera.target);
                var fidelity = Object.FindFirstObjectByType<VisualFidelityDriver>();
                Assert.IsNotNull(fidelity);
                Assert.AreEqual(SceneBuilder.DefaultRequestedVisualLevel, fidelity.requestedLevel);
                Assert.AreEqual(driver.vehicle.transform, fidelity.vehicleBody);
                Assert.AreEqual(driver.chaseCamera, fidelity.chaseCamera);
                var slice = Wayfinder.Campaign.CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir).Slice;
                var scenery = Object.FindFirstObjectByType<ForestSceneryView>();
                Assert.IsNotNull(scenery);
                Assert.AreEqual(fidelity, scenery.driver);
                Assert.AreEqual(420, scenery.pineCount);
                Assert.AreEqual(160, scenery.boulderCount);
                Assert.IsNotNull(scenery.pineMaterial);
                Assert.IsNotNull(scenery.boulderMaterial);
                Assert.AreEqual(slice.AreaMinX, scenery.areaMin.x);
                Assert.AreEqual(slice.AreaMinZ, scenery.areaMin.y);
                Assert.GreaterOrEqual(scenery.routePoints.Length, 2);
                Assert.GreaterOrEqual(scenery.keepoutPoints.Length, slice.CacheIds.Count);
                Assert.IsNull(scenery.GetComponent<Collider>(), "visual dressing must not affect gameplay physics");
                var ground = GameObject.Find("Ground").GetComponent<Renderer>().sharedMaterial;
                Assert.IsNotNull(ground);
                Assert.IsNotNull(ground.mainTexture);
                var p = driver.vehicle.transform.position;
                Assert.Less(Vector2.Distance(new Vector2(p.x, p.z), new Vector2(slice.GarageSpawn.Position.X, slice.GarageSpawn.Position.Z)), 1f,
                    "scene is built in world coordinates from vertical_slice.json");
                Assert.AreEqual(slice.CacheIds.Count, CountNamed("Cache "), "one marker per slice cache");
                Assert.AreEqual(slice.Landmarks.Count, CountNamed("Landmark "), "one marker per slice landmark");
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        [Test]
        public void GeneratedWorldShellUsesPromptMaterialsAndCityInstancing()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                EditorSceneManager.OpenScene(SceneBuilder.ScenesDir + "/WorldShell.unity");
                var streamer = Object.FindFirstObjectByType<WorldStreamer>();
                Assert.IsNotNull(streamer);
                foreach (var material in new[]
                {
                    streamer.ForestTerrainMaterial,
                    streamer.CanyonTerrainMaterial,
                    streamer.CityTerrainMaterial,
                    streamer.WetlandsTerrainMaterial,
                    streamer.HighlandsTerrainMaterial
                })
                {
                    Assert.IsNotNull(material);
                    Assert.IsNotNull(material.mainTexture);
                    foreach (var map in new[] { "_BaseMap", "_NormalMap", "_MetallicGlossMap", "_OcclusionMap" })
                    {
                        var scale = material.GetTextureScale(map);
                        Assert.Greater(scale.x, 1f, map);
                        Assert.Greater(scale.y, 1f, map);
                    }
                }

                var fidelity = Object.FindFirstObjectByType<VisualFidelityDriver>();
                Assert.IsNotNull(fidelity);
                Assert.AreEqual(SceneBuilder.DefaultRequestedVisualLevel, fidelity.requestedLevel);
                Assert.IsNotNull(fidelity.vehicleBody);
                Assert.IsNotNull(fidelity.chaseCamera);

                var avenue = Object.FindFirstObjectByType<InstancedScatterView>();
                Assert.IsNotNull(avenue);
                Assert.IsNotNull(avenue.driver);
                Assert.IsNotNull(avenue.coneView);
                Assert.IsNotNull(avenue.partMaterial);
                Assert.IsNotNull(avenue.emissiveMaterial);
                Assert.Greater(avenue.roadEnd.x, avenue.roadStart.x);
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        static int CountNamed(string prefix)
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith(prefix)) n++;
            return n;
        }
    }
}

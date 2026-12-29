using System.IO;
using System.Reflection;
using NUnit.Framework;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;
using Wayfinder.Editor;
using Wayfinder.Platform;
using Wayfinder.Presentation;
using Wayfinder.Simulation;
using Type = System.Type;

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
        public void GeneratedRendererUsesPopulatedPostProcessResources()
        {
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(ProjectSetup.RendererPath);
            Assert.IsNotNull(renderer);
            var dataType = Type.GetType(
                "UnityEngine.Rendering.Universal.PostProcessData, Unity.RenderPipelines.Universal.Runtime");
            Assert.IsNotNull(dataType);
            var data = ReadPostProcessData(renderer, dataType);
            Assert.IsNotNull(data, "renderer must reference URP PostProcessData");
            var shaders = ReadNamedMember(data, "shaders");
            Assert.IsNotNull(ReadNamedMember(shaders, "uberPostPS"), "URP uber post shader must be populated");
            Assert.IsNotNull(ReadNamedMember(shaders, "bloomPS"), "URP bloom shader must be populated");
        }

        [Test]
        public void EveryGeneratedSceneHasUrpCameraData()
        {
            var previous = EditorSceneManager.GetSceneManagerSetup();
            try
            {
                foreach (var sceneName in new[] { "Bootstrap", "Title", "PhysicsTestGround", "VerticalSlice", "WorldShell" })
                {
                    EditorSceneManager.OpenScene(SceneBuilder.ScenesDir + "/" + sceneName + ".unity");
                    var camera = Object.FindFirstObjectByType<Camera>();
                    Assert.IsNotNull(camera, sceneName + " camera");
                    Assert.IsNotNull(camera.GetComponent<UniversalAdditionalCameraData>(), sceneName + " camera URP data");
                }
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        [Test]
        public void GeneratedPbrMaterialsUseInstancedUrpMapsAndMobileMipImports()
        {
            foreach (var definition in Wayfinder.Presentation.PbrCatalog.All)
            {
                var path = PbrMaterialBuilder.OutputDir + "/" + definition.Id + ".mat";
                var material = AssetDatabase.LoadAssetAtPath<Material>(path);
                Assert.IsNotNull(material, path);
                Assert.IsTrue(material.enableInstancing, definition.Id);
                Assert.IsTrue(material.IsKeywordEnabled("_NORMALMAP"), definition.Id);
                Assert.IsTrue(material.IsKeywordEnabled("_METALLICSPECGLOSSMAP"), definition.Id);
                Assert.IsTrue(material.IsKeywordEnabled("_OCCLUSIONMAP"), definition.Id);
                Assert.AreEqual(0f, material.GetFloat("_SmoothnessTextureChannel"), definition.Id);
                Assert.AreEqual(1f, material.GetFloat("_OcclusionStrength"), definition.Id);
                foreach (var property in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
                {
                    var texture = material.GetTexture(property) as Texture2D;
                    Assert.IsNotNull(texture, definition.Id + " " + property);
                    var texturePath = AssetDatabase.GetAssetPath(texture);
                    Assert.IsTrue(texturePath.EndsWith(".png", System.StringComparison.OrdinalIgnoreCase), texturePath);
                    var importer = AssetImporter.GetAtPath(texturePath) as TextureImporter;
                    Assert.IsNotNull(importer, texturePath);
                    Assert.IsTrue(importer.mipmapEnabled, texturePath);
                    Assert.AreEqual(8, importer.anisoLevel, texturePath);
                    Assert.AreEqual(TextureWrapMode.Repeat, importer.wrapMode, texturePath);
                    var android = importer.GetPlatformTextureSettings("Android");
                    Assert.IsTrue(android.overridden, texturePath);
                    Assert.AreEqual(property == "_BumpMap"
                        ? TextureImporterFormat.ASTC_4x4
                        : TextureImporterFormat.ASTC_6x6, android.format, texturePath);
                }
                var normalImporter = AssetImporter.GetAtPath(AssetDatabase.GetAssetPath(
                    material.GetTexture("_BumpMap"))) as TextureImporter;
                Assert.AreEqual(TextureImporterType.NormalMap, normalImporter.textureType, definition.Id);
            }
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
                Assert.IsTrue(scenery.pineMaterial.enableInstancing);
                Assert.IsTrue(scenery.boulderMaterial.enableInstancing);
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
                    foreach (var map in new[] { "_BaseMap", "_BumpMap", "_MetallicGlossMap", "_OcclusionMap" })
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
                Assert.IsTrue(avenue.partMaterial.enableInstancing);
                Assert.IsTrue(avenue.emissiveMaterial.enableInstancing);
                Assert.Greater(avenue.roadEnd.x, avenue.roadStart.x);
            }
            finally { EditorSceneManager.RestoreSceneManagerSetup(previous); }
        }

        /// <summary>
        /// KI-060 / KI-060 extension: every shader this project resolves by name at run
        /// time must be in GraphicsSettings' always-included list, or the player build
        /// strips it and the device silently loses the skybox, contact shadows, lamp
        /// lenses, wheel spray, weather or the ground shader.
        /// </summary>
        [Test]
        public void EveryRuntimeResolvedShaderIsAlwaysIncluded()
        {
            var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
            Assert.IsNotNull(assets, "run Setup Project first");
            Assert.IsNotEmpty(assets);
            var serialized = new SerializedObject(assets[0]);
            var list = serialized.FindProperty("m_AlwaysIncludedShaders");
            Assert.IsNotNull(list, "GraphicsSettings has no always-included shader list");

            var included = new System.Collections.Generic.List<string>();
            for (int i = 0; i < list.arraySize; i++)
            {
                var shader = list.GetArrayElementAtIndex(i).objectReferenceValue as Shader;
                if (shader != null) included.Add(shader.name);
            }

            var missing = new System.Collections.Generic.List<string>();
            foreach (var name in Wayfinder.Core.RuntimeShaderCatalog.Pinned)
            {
                if (Wayfinder.Core.RuntimeShaderCatalog.Contains(name) && !included.Contains(name))
                    missing.Add(name);
            }
            CollectionAssert.IsEmpty(missing,
                "not always-included (run Tools → Wayfinder → Setup Project): " + string.Join(", ", missing));
        }

        static int CountNamed(string prefix)
        {
            int n = 0;
            foreach (var t in Object.FindObjectsByType<Transform>(FindObjectsSortMode.None))
                if (t.name.StartsWith(prefix)) n++;
            return n;
        }

        static object ReadPostProcessData(UniversalRendererData renderer, Type dataType)
        {
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (var type = typeof(UniversalRendererData); type != null; type = type.BaseType)
            {
                foreach (var field in type.GetFields(flags | BindingFlags.DeclaredOnly))
                    if (dataType.IsAssignableFrom(field.FieldType)) return field.GetValue(renderer);
                foreach (var property in type.GetProperties(flags | BindingFlags.DeclaredOnly))
                    if (dataType.IsAssignableFrom(property.PropertyType) && property.CanRead)
                        return property.GetValue(renderer, null);
            }
            return null;
        }

        static object ReadNamedMember(object instance, string name)
        {
            if (instance == null) return null;
            const BindingFlags flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
            for (var type = instance.GetType(); type != null; type = type.BaseType)
            {
                var field = type.GetField(name, flags | BindingFlags.DeclaredOnly);
                if (field != null) return field.GetValue(instance);
                var property = type.GetProperty(name, flags | BindingFlags.DeclaredOnly);
                if (property != null && property.CanRead) return property.GetValue(instance, null);
            }
            return null;
        }
    }
}

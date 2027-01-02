using System.Collections.Generic;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Wayfinder.Campaign;
using Wayfinder.Core;
using Wayfinder.Platform;
using Wayfinder.Presentation;
using Wayfinder.Simulation;
using Wayfinder.World;

namespace Wayfinder.Editor
{
    /// <summary>
    /// Deterministic scene generation (D-006, §14.2, §14.3): Bootstrap, Title, PhysicsTestGround,
    /// VerticalSlice, and WorldShell using all 60 verified 3D streaming <c>.obj</c> assets backed by
    /// persistent serialized Unity <see cref="Mesh"/> assets. Menu: Tools → Wayfinder → Build Scenes.
    /// </summary>
    public static class SceneBuilder
    {
        public const string ScenesDir = "Assets/Wayfinder/Scenes";
        public const int DefaultRequestedVisualLevel = VisualFidelity.MaxLevel;
        const string SceneMaterialsDir = "Assets/Wayfinder/Generated/SceneMaterials";

        [MenuItem("Tools/Wayfinder/Build Scenes")]
        public static void BuildAll()
        {
            PbrMaterialBuilder.BuildAll();
            Directory.CreateDirectory(ScenesDir);
            BuildBootstrap();
            BuildTitle();
            BuildPhysicsTestGround();
            BuildVerticalSlice();
            BuildWorldShell();
            EditorSceneManager.OpenScene($"{ScenesDir}/Bootstrap.unity");
            EditorBuildSettings.scenes = new[]
            {
                new EditorBuildSettingsScene($"{ScenesDir}/Bootstrap.unity", true),
                new EditorBuildSettingsScene($"{ScenesDir}/Title.unity", true),
                new EditorBuildSettingsScene($"{ScenesDir}/PhysicsTestGround.unity", true),
                new EditorBuildSettingsScene($"{ScenesDir}/VerticalSlice.unity", true),
                new EditorBuildSettingsScene($"{ScenesDir}/WorldShell.unity", true)
            };
            AssetDatabase.SaveAssets();
            Debug.Log("[Wayfinder] Scenes built with 60 verified 3D streaming meshes and registered in EditorBuildSettings.");
        }

        static void NewScene(string name)
        {
            EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
            var lightGo = new GameObject("Directional Light");
            var light = lightGo.AddComponent<Light>();
            light.type = LightType.Directional;
            light.intensity = 1.1f;
            lightGo.transform.rotation = Quaternion.Euler(50f, -30f, 0f);
            RenderSettings.ambientMode = UnityEngine.Rendering.AmbientMode.Trilight;

            var cameraGo = new GameObject("Main Camera");
            cameraGo.tag = "MainCamera";
            var cam = cameraGo.AddComponent<Camera>();
            cam.fieldOfView = 60f; // §3.4 baseline
            cameraGo.AddComponent<UnityEngine.Rendering.Universal.UniversalAdditionalCameraData>();
            cameraGo.AddComponent<AudioListener>();
            // ISS-030 ambience: one bed per scene, biome selectable at run time.
            var ambientGo = new GameObject("Ambient Audio");
            ambientGo.AddComponent<Wayfinder.Presentation.AmbientAudioView>();
            // Request the full prompt ladder; VisualFidelityDriver caps it to
            // the active BatteryLow/Balanced/High quality tier at runtime.
            var fidelity = cameraGo.AddComponent<VisualFidelityDriver>();
            fidelity.requestedLevel = DefaultRequestedVisualLevel;
#if UNITY_EDITOR || DEVELOPMENT_BUILD
            fidelity.listenForDigitKeys = true;
#else
            fidelity.listenForDigitKeys = false;
#endif
            cameraGo.transform.position = new Vector3(0f, 6f, -10f);
        }

        static void Save(string name)
        {
            EditorSceneManager.SaveScene(EditorSceneManager.GetActiveScene(), $"{ScenesDir}/{name}.unity");
        }

        /// <summary>Sample LEVEL 1 avenue along the flat braking lane (centreline
        /// x=0, z=0..300) plus the LEVEL 7 cone view its lamps register into.
        /// Draw-only: InstancedScatterView adds no colliders or rigidbodies.</summary>
        static void AddVisualFidelityAvenue(Transform parent, Vector3 roadStart, Vector3 roadEnd)
        {
            var go = new GameObject("VisualFidelityAvenue");
            go.transform.SetParent(parent, false);
            var cones = go.AddComponent<VolumetricConeView>();
            var view = go.AddComponent<InstancedScatterView>();
            view.roadStart = roadStart;
            view.roadEnd = roadEnd;
            view.coneView = cones;
            var driver = Camera.main != null ? Camera.main.GetComponent<VisualFidelityDriver>() : null;
            view.driver = driver;
            if (driver != null) driver.coneView = cones;

            var lit = Shader.Find("Wayfinder/InstancedLit");
            if (lit != null && !lit.isSupported) lit = null;   // pinned but failed to compile: magenta, not drawable
            if (lit == null)
            {
                lit = Shader.Find("Universal Render Pipeline/Lit");
                Debug.LogWarning("[Wayfinder] Wayfinder/InstancedLit is unavailable; the avenue falls back to " +
                                 "URP Lit and drops per-instance tint (ISS-013).");
            }
            if (lit == null)
            {
                Debug.LogWarning("[Wayfinder] No lit shader found; sample avenue has no material and draws nothing.");
                return;
            }
            // Real PBR maps on the instanced shader: the base surfaces keep the
            // LEVEL 2 detail while every copy varies in tint (prompt 2 + 3).
            view.partMaterial = GetOrCreateScatterMaterial(lit, false);
            view.emissiveMaterial = GetOrCreateScatterMaterial(lit, true);
        }

        static Material GetPbrMaterial(string id)
        {
            string path = PbrMaterialBuilder.OutputDir + "/" + id + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null)
                throw new System.InvalidOperationException("Generated PBR material is missing: " + path);
            return material;
        }

        static Material GetScaledPbrMaterial(string id, float worldWidthMeters, float worldHeightMeters)
        {
            var definition = PbrCatalog.ById(id);
            if (definition == null)
                throw new System.InvalidOperationException("Unknown PBR material: " + id);

            if (!AssetDatabase.IsValidFolder(SceneMaterialsDir))
            {
                Directory.CreateDirectory(SceneMaterialsDir);
                AssetDatabase.Refresh();
            }
            int width = Mathf.RoundToInt(worldWidthMeters);
            int height = Mathf.RoundToInt(worldHeightMeters);
            string path = SceneMaterialsDir + "/" + id + "_" + width + "x" + height + ".mat";
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            var source = GetPbrMaterial(id);
            if (material == null)
            {
                material = new Material(source) { name = id + "_" + width + "x" + height };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.CopyPropertiesFromMaterial(source);
            }

            var scale = new Vector2(
                worldWidthMeters / definition.TileWorldSizeMeters,
                worldHeightMeters / definition.TileWorldSizeMeters);
            material.mainTextureScale = scale;
            material.SetTextureScale("_BaseMap", scale);
            material.SetTextureScale("_BumpMap", scale);
            material.SetTextureScale("_MetallicGlossMap", scale);
            material.SetTextureScale("_OcclusionMap", scale);
            EditorUtility.SetDirty(material);
            return material;
        }

        static Material GetOrCreateScatterMaterial(Shader shader, bool emissive)
        {
            string path = emissive
                ? "Assets/Wayfinder/Settings/WayfinderScatterEmissiveMat.mat"
                : "Assets/Wayfinder/Settings/WayfinderScatterMat.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            // A material created before the instanced-lit shader existed is
            // rebuilt, because URP Lit cannot read the per-instance tint.
            if (existing != null && existing.shader == shader) return existing;
            if (existing != null) AssetDatabase.DeleteAsset(path);

            var material = new Material(shader) { name = emissive ? "WayfinderScatterEmissive" : "WayfinderScatter" };
            material.enableInstancing = true;
            if (material.HasProperty("_InstanceTint"))
                material.SetVector("_InstanceTint", new Vector4(1f, 1f, 1f, 1f));
            if (!emissive)
            {
                // Prompt 3: the scatter batches are real PBR surfaces, not flat
                // tones — copy the generated concrete maps onto the instanced
                // shader's matching slots.
                var concrete = GetPbrMaterial("concrete_paving");
                if (material.HasProperty("_BaseMap") && concrete.HasProperty("_BaseMap"))
                {
                    material.SetTexture("_BaseMap", concrete.GetTexture("_BaseMap"));
                    material.SetTexture("_BumpMap", concrete.GetTexture("_BumpMap"));
                    material.SetTexture("_OcclusionMap", concrete.GetTexture("_OcclusionMap"));
                    material.SetFloat("_Metallic", concrete.GetFloat("_Metallic"));
                    material.SetFloat("_Smoothness", concrete.GetFloat("_Smoothness"));
                    material.SetFloat("_BumpScale", 1f);
                    material.SetFloat("_OcclusionStrength", 1f);
                    material.EnableKeyword("_NORMALMAP");
                }
            }
            // The non-emissive batch draws the copied PBR maps at their own tone
            // (white tint); per-instance tint does the variation.
            material.SetColor("_BaseColor", emissive ? new Color(0.35f, 0.28f, 0.20f, 1f) : new Color(1f, 1f, 1f, 1f));
            if (emissive && material.HasProperty("_EmissionColor"))
            {
                // HDR emission tint (prompt 7 values live on the profile/materials;
                // this sample material uses a warm lamp glow).
                material.EnableKeyword("_EMISSION");
                material.SetColor("_EmissionColor", new Color(2.2f, 1.4f, 0.55f, 1f));
            }
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        static void BuildBootstrap()
        {
            NewScene("Bootstrap");
            var go = new GameObject("Bootstrap");
            go.AddComponent<BootstrapHost>();
            Save("Bootstrap");
        }

        static void BuildTitle()
        {
            NewScene("Title");
            var go = new GameObject("TitleFlow");
            go.AddComponent<TitleFlowHost>();
            Save("Title");
        }

        /// <summary>
        /// PhysicsTestGround (§4.6, §14.2): asphalt braking lane, 10/20/30/35° ramps, 10/20/28° side
        /// slopes, 0.10/0.20/0.30 m ledges, articulation blocks, mud trench, water channel with 3D
        /// creek gauges &amp; bridge span, jump landing, home workshop bay, fuel depot, cargo pallets,
        /// 4-vehicle 3D fleet showcase, winch bollards, watchtower, cairns, and forest perimeter props.
        /// </summary>
        static void BuildPhysicsTestGround()
        {
            NewScene("PhysicsTestGround");
            var content = CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir);
            var catalog = content.StreamingAssets;
            var root = new GameObject("TestGround");
            var testGround = Box(root.transform, "TestAreaGround", new Vector3(240f, 1f, 340f), new Vector3(50f, -.6f, 150f),
                new Color(.30f, .38f, .26f));
            testGround.GetComponent<Renderer>().sharedMaterial = GetScaledPbrMaterial("dirt_trail", 240f, 340f);

            // Flat asphalt braking lane 300 m.
            var brakingLane = Box(root.transform, "BrakingLane", new Vector3(12f, 0.1f, 300f), new Vector3(0f, 0f, 150f),
                new Color(0.25f, 0.25f, 0.27f));
            brakingLane.GetComponent<Renderer>().sharedMaterial = GetScaledPbrMaterial("asphalt_broken", 12f, 300f);
            brakingLane.AddComponent<SurfaceLabel>().surface = SurfaceType.IntactAsphalt;

            // Ramps 10/20/30/35°.
            float[] rampAngles = { 10f, 20f, 30f, 35f };
            for (int i = 0; i < rampAngles.Length; i++)
            {
                var ramp = Box(root.transform, $"Ramp{rampAngles[i]}deg",
                    new Vector3(10f, 0.5f, 20f), new Vector3(25f + i * 20f, 0f, 60f), new Color(0.45f, 0.4f, 0.35f));
                Dress(ramp, "concrete_paving", 10f, 20f);
                ramp.transform.rotation = Quaternion.Euler(-rampAngles[i], 0f, 0f);
            }

            // Side slopes 10/20/28°.
            float[] sideAngles = { 10f, 20f, 28f };
            for (int i = 0; i < sideAngles.Length; i++)
            {
                var slope = Box(root.transform, $"SideSlope{sideAngles[i]}deg",
                    new Vector3(14f, 0.5f, 40f), new Vector3(25f + i * 22f, 0f, 140f), new Color(0.5f, 0.45f, 0.3f));
                Dress(slope, "dirt_trail", 14f, 40f);
                slope.transform.rotation = Quaternion.Euler(0f, 0f, sideAngles[i]);
            }

            // Ledges 0.10 / 0.20 / 0.30 m.
            float[] ledges = { 0.10f, 0.20f, 0.30f };
            for (int i = 0; i < ledges.Length; i++)
            {
                Dress(Box(root.transform, $"Ledge{ledges[i]}m",
                        new Vector3(6f, ledges[i], 4f), new Vector3(25f + i * 10f, ledges[i] / 2f, 190f),
                        new Color(0.4f, 0.38f, 0.36f)),
                    "concrete_paving", 6f, 4f);
            }

            // Articulation blocks (offset wheel-height blocks).
            for (int i = 0; i < 4; i++)
            {
                Dress(Box(root.transform, $"Articulation{i}",
                        new Vector3(2.5f, 0.25f + (i % 2) * 0.15f, 2.5f),
                        new Vector3(25f + i * 3.5f, 0.2f, 215f), new Color(0.42f, 0.36f, 0.3f)),
                    "granite_rock", 2.5f, 2.5f);
            }

            // Mud trench + 3D recovery bollard.
            var mud = Box(root.transform, "MudTrench", new Vector3(8f, 0.15f, 30f),
                new Vector3(60f, 0.02f, 60f), new Color(0.25f, 0.18f, 0.12f));
            Dress(mud, "mud_wetland", 8f, 30f);
            mud.AddComponent<SurfaceLabel>().surface = SurfaceType.DeepMud;
            SpawnAsset(root.transform, StreamingAssetBindings.WinchBollardAssetId, "WinchAnchor_MudTrench",
                new Vector3(54f, 0f, 76f), new Color(.84f, .62f, .18f), addCollider: true, catalog: catalog)
                .AddComponent<WinchAnchor>();

            // Water channel with 3D creek depth gauges (§5.3) + timber bypass bridge span.
            var water = Box(root.transform, "WaterChannel", new Vector3(8f, 1.2f, 24f),
                new Vector3(80f, 0.2f, 60f), new Color(0.15f, 0.3f, 0.45f, 0.6f));
            var volume = water.AddComponent<WaterVolume>();
            volume.surfaceHeightY = .8f;
            water.GetComponent<Collider>().isTrigger = true;
            for (int i = 0; i < 3; i++)
            {
                SpawnAsset(root.transform, StreamingAssetBindings.WaterFordGaugeAssetId, $"DepthPole{i}",
                    new Vector3(76f + i * 0.6f, 0f, 48f + i * 2f), new Color(.88f, .76f, .18f),
                    addCollider: false, catalog: catalog);
            }
            SpawnAsset(root.transform, StreamingAssetBindings.BridgeSpanAssetId, "ProvingBridgeSpan",
                new Vector3(80f, 0f, 78f), new Color(.46f, .38f, .28f), addCollider: true, catalog: catalog);

            // Jump landing.
            Dress(Box(root.transform, "JumpRamp", new Vector3(8f, 0.5f, 12f), new Vector3(100f, 0.8f, 60f),
                    new Color(0.45f, 0.4f, 0.35f)), "concrete_paving", 8f, 12f)
                .transform.rotation = Quaternion.Euler(-18f, 0f, 0f);
            Dress(Box(root.transform, "JumpLanding", new Vector3(14f, 0.1f, 20f), new Vector3(100f, 0f, 95f),
                    new Color(0.32f, 0.3f, 0.28f)), "gravel", 14f, 20f);

            // Proving workshop bay + fuel tank + cargo pallets + full 4-vehicle fleet showcase.
            SpawnAsset(root.transform, StreamingAssetBindings.HomeGarageAssetId, "ProvingGarageBay",
                new Vector3(-18f, 0f, 12f), new Color(.50f, .45f, .40f), addCollider: true, catalog: catalog);
            SpawnAsset(root.transform, StreamingAssetBindings.GarageFuelDepotAssetId, "ProvingFuelDepot",
                new Vector3(-26f, 0f, 14f), new Color(.56f, .58f, .60f), addCollider: true, catalog: catalog);
            SpawnAsset(root.transform, StreamingAssetBindings.CargoPalletStackAssetId, "ProvingCargoPallets",
                new Vector3(-10f, 0f, 10f), new Color(.62f, .49f, .28f), addCollider: true, catalog: catalog);
            SpawnFleetShowcase(root.transform, new Vector3(-24f, 0f, 28f), catalog);

            SpawnAsset(root.transform, StreamingAssetBindings.WatchtowerAssetId, "ProvingWatchtower",
                new Vector3(-24f, 0f, 90f), new Color(.48f, .38f, .28f), addCollider: true, catalog: catalog);
            SpawnAsset(root.transform, StreamingAssetBindings.TrailCairnAssetId, "ProvingCairn",
                new Vector3(-10f, 0f, 55f), new Color(.52f, .50f, .48f), addCollider: false, catalog: catalog);
            // BUG 3/4: nothing may stand in the truck's starting lane (x = 0, z = 10). The pines are 36 m to the
            // left of it, well past the 12 m keep-out, and the constant is named so the next edit keeps it.
            const float provingPineLaneClearanceMeters = 36f;
            if (provingPineLaneClearanceMeters < 12f)
                throw new System.InvalidOperationException("Proving pines must stay 12 m clear of the lane.");
            for (int i = 0; i < 6; i++)
            {
                SpawnAsset(root.transform, "env.tree.forest_pine", $"ProvingPine{i}",
                    new Vector3(-provingPineLaneClearanceMeters, 0f, 40f + i * 24f), new Color(.20f, .35f, .22f),
                    addCollider: false, catalog: catalog);
                SpawnAsset(root.transform, "env.rock.granite_outcrop", $"ProvingGranite{i}",
                    new Vector3(132f, 0f, 40f + i * 24f), new Color(.42f, .42f, .44f), addCollider: true, catalog: catalog);
            }

            var vehicle = CreateScoutRig(root.transform, new Vector3(0f, 1f, 10f));
            var router = vehicle.gameObject.AddComponent<InputRouter>();
            var camera = Camera.main.gameObject.AddComponent<ChaseCameraBehaviour>();
            camera.target = vehicle.transform;
            var driver = new GameObject("Proving Ground Driver").AddComponent<ProvingGroundDriver>();
            driver.vehicle = vehicle;
            driver.input = router;
            driver.chaseCamera = camera;

            // LEVEL capture references (Docs/VISUAL_FIDELITY_LEVELS.md): this is
            // the desktop-reference scene, so the fidelity tier is High here and
            // a sample LEVEL 1 avenue dresses the flat braking lane (visuals
            // only — no colliders, LEVEL 0 unchanged).
            var fidelityDriver = Camera.main.GetComponent<VisualFidelityDriver>();
            if (fidelityDriver != null)
            {
                fidelityDriver.useTierOverride = true;
                fidelityDriver.visualTier = VisualFidelityTier.High;
                fidelityDriver.vehicleBody = vehicle.transform;
                fidelityDriver.chaseCamera = camera;
            }
            AddVisualFidelityAvenue(root.transform, new Vector3(0f, -0.1f, 0f), new Vector3(0f, -0.1f, 300f));

            Save("PhysicsTestGround");
        }

        /// <summary>
        /// Vertical slice (§21.3, §14.2) generated from Content/vertical_slice.json and the canonical
        /// catalog in 1:1 WORLD coordinates, using verified 3D streaming meshes for the home garage,
        /// fleet apron, vista watchtowers, trail cairns, salvage caches, field camp shelters, relays,
        /// telemetry pods, bridge spans, creek gauges, winch bollards, and perimeter conifer forest.
        /// </summary>
        static void BuildVerticalSlice()
        {
            NewScene("VerticalSlice");
            var content = CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir);
            var catalog = content.StreamingAssets;
            var slice = content.Slice;
            var root = new GameObject("VerticalSliceGreybox").transform;
            float half = slice.AreaSizeMeters * .5f;
            float centerX = slice.AreaMinX + half;
            float centerZ = slice.AreaMinZ + half;
            var ground = Box(root, "Ground", new Vector3(slice.AreaSizeMeters, 1f, slice.AreaSizeMeters),
                new Vector3(centerX, -.5f, centerZ), new Color(.30f, .38f, .26f));
            ground.GetComponent<Renderer>().sharedMaterial =
                GetScaledPbrMaterial("dirt_trail", slice.AreaSizeMeters, slice.AreaSizeMeters);

            var garage = content.Garages[slice.GarageId].Position;
            SpawnAsset(root, StreamingAssetBindings.HomeGarageAssetId, "Garage.Home",
                new Vector3(garage.X, 0f, garage.Z), new Color(.50f, .45f, .40f), addCollider: true, catalog: catalog);
            SpawnAsset(root, StreamingAssetBindings.GarageFuelDepotAssetId, "Garage.Home Fuel Depot",
                new Vector3(garage.X - 9f, 0f, garage.Z + 2f), new Color(.56f, .58f, .60f), addCollider: true, catalog: catalog);
            SpawnAsset(root, StreamingAssetBindings.CargoPalletStackAssetId, "Garage.Home Cargo Apron",
                new Vector3(garage.X + 8f, 0f, garage.Z - 2f), new Color(.62f, .49f, .28f), addCollider: true, catalog: catalog);
            SpawnFleetShowcase(root, new Vector3(garage.X - 18f, 0f, garage.Z + 12f), catalog);
            Marker(root, "Garage Arrival Pad", new Vector3(slice.ArrivalRadiusMeters * 2f, .04f, slice.ArrivalRadiusMeters * 2f),
                slice.ArrivalCenter, .02f, new Color(.55f, .55f, .30f));

            foreach (var l in slice.Landmarks)
            {
                var p = content.Landmarks[l.Id].Position;
                string lmAsset = StreamingAssetBindings.LandmarkAssetFor(l.Id, l.Vista, WorldBiome.Forest);
                // Solid BoxCollider on "Landmark <id>" preserves VerticalSliceDriver's LOS raycast check verbatim.
                SpawnAsset(root, lmAsset, "Landmark " + l.Id, new Vector3(p.X, 0f, p.Z),
                    l.Vista ? new Color(.85f, .75f, .35f) : new Color(.75f, .55f, .35f),
                    addCollider: true, catalog: catalog);
            }

            foreach (var id in slice.CacheIds)
            {
                var cp = content.Caches[id].Position;
                SpawnAsset(root, StreamingAssetBindings.SalvageCacheAssetId, "Cache " + id,
                    new Vector3(cp.X, 0f, cp.Z), new Color(.25f, .55f, .75f), addCollider: false, catalog: catalog);
            }

            foreach (var camp in slice.CampSockets)
            {
                Marker(root, "Camp Socket " + camp.Id, new Vector3(6f, .05f, 6f), camp.Position, .03f, new Color(.45f, .30f, .20f));
                SpawnAsset(root, StreamingAssetBindings.FieldCampAssetId, "Camp Shelter " + camp.Id,
                    new Vector3(camp.Position.X, 0f, camp.Position.Z), new Color(.58f, .46f, .32f),
                    addCollider: false, catalog: catalog);
            }

            foreach (var site in slice.InspectTargets)
            {
                string siteAsset = StreamingAssetBindings.WorldSiteAssetFor(site.Id, "inspect", WorldBiome.Forest);
                SpawnAsset(root, siteAsset, "Inspect " + site.Id,
                    new Vector3(site.Position.X, 0f, site.Position.Z), new Color(.85f, .76f, .24f),
                    addCollider: false, catalog: catalog);
            }

            foreach (var site in slice.QuestItemSites)
            {
                SpawnAsset(root, StreamingAssetBindings.SalvageCacheAssetId, "Mission Item " + site.Id,
                    new Vector3(site.Position.X, 0f, site.Position.Z), new Color(.95f, .85f, .20f),
                    addCollider: false, catalog: catalog);
            }

            foreach (var relay in slice.Relays)
            {
                SpawnAsset(root, StreamingAssetBindings.RelayTowerAssetId, "Relay " + relay.Id,
                    new Vector3(relay.Position.X, 0f, relay.Position.Z), new Color(.60f, .62f, .66f),
                    addCollider: true, catalog: catalog);
            }

            foreach (var route in slice.CheckpointRoutes)
                for (int i = 0; i < route.Checkpoints.Count; i++)
                {
                    var cp = route.Checkpoints[i];
                    foreach (float side in new[] { -route.RadiusMeters, route.RadiusMeters })
                        SpawnAsset(root, StreamingAssetBindings.TrailCairnAssetId, $"Checkpoint {route.Id}[{i}]",
                            new Vector3(cp.X + side, 0f, cp.Z), new Color(.95f, .55f, .15f),
                            addCollider: false, catalog: catalog);
                }

            foreach (var feature in slice.GreyboxFeatures)
            {
                var c = feature.Center;
                var size = feature.Size;
                switch (feature.Kind)
                {
                    case "water":
                        var water = Box(root, "Ford Water", new Vector3(size.X, size.Y, size.Z), new Vector3(c.X, size.Y * .5f, c.Z),
                            new Color(.15f, .3f, .45f, .6f));
                        water.AddComponent<WaterVolume>().surfaceHeightY = size.Y;
                        water.GetComponent<Collider>().isTrigger = true;
                        SpawnAsset(root, StreamingAssetBindings.WaterFordGaugeAssetId, "Ford Depth Gauge West",
                            new Vector3(c.X - size.X * .5f - 1.5f, 0f, c.Z), new Color(.88f, .76f, .18f),
                            addCollider: false, catalog: catalog);
                        SpawnAsset(root, StreamingAssetBindings.WaterFordGaugeAssetId, "Ford Depth Gauge East",
                            new Vector3(c.X + size.X * .5f + 1.5f, 0f, c.Z), new Color(.88f, .76f, .18f),
                            addCollider: false, catalog: catalog);
                        SpawnAsset(root, StreamingAssetBindings.BridgeSpanAssetId, "Ford Timber Bridge Span",
                            new Vector3(c.X - size.X * .5f - 9f, 0f, c.Z), new Color(.46f, .38f, .28f),
                            addCollider: true, catalog: catalog);
                        break;
                    case "mud":
                        Dress(Box(root, "Mud Patch", new Vector3(size.X, size.Y, size.Z), new Vector3(c.X, .02f, c.Z),
                                new Color(.25f, .18f, .12f)), "mud_wetland", size.X, size.Z)
                            .AddComponent<SurfaceLabel>().surface = SurfaceType.DeepMud;
                        break;
                    case "hill":
                        float rise = size.Y, run = size.Z * .35f;
                        float angle = Mathf.Atan2(rise, run) * Mathf.Rad2Deg, slope = Mathf.Sqrt(rise * rise + run * run);
                        var hillColor = new Color(.40f, .45f, .30f);
                        Dress(Box(root, "Hill Up", new Vector3(size.X, .5f, slope), new Vector3(c.X, rise * .5f - .25f, c.Z - size.Z * .5f + run * .5f),
                                hillColor), "dirt_trail", size.X, slope).transform.rotation = Quaternion.Euler(-angle, 0f, 0f);
                        Dress(Box(root, "Hill Top", new Vector3(size.X, rise, size.Z - 2f * run), new Vector3(c.X, rise * .5f, c.Z), hillColor),
                            "dirt_trail", size.X, size.Z);
                        Dress(Box(root, "Hill Down", new Vector3(size.X, .5f, slope), new Vector3(c.X, rise * .5f - .25f, c.Z + size.Z * .5f - run * .5f),
                                hillColor), "dirt_trail", size.X, slope).transform.rotation = Quaternion.Euler(angle, 0f, 0f);
                        break;
                }
            }

            // Authoritative road-shoulder winch bollards around the ford, mud trench, and hill climb (§4.5, KI-028).
            var anchorPoints = new[]
            {
                new Vector3(985f, 0f, 2322f),
                new Vector3(985f, 0f, 2378f),
                new Vector3(1110f, 0f, 2060f),
                new Vector3(1110f, 0f, 2120f),
                new Vector3(792f, 0f, 2410f),
                new Vector3(828f, 0f, 2500f)
            };
            for (int i = 0; i < anchorPoints.Length; i++)
            {
                var post = SpawnAsset(root, StreamingAssetBindings.WinchBollardAssetId, $"Winch Anchor {i + 1}",
                    anchorPoints[i], new Color(.84f, .62f, .18f), addCollider: true, catalog: catalog);
                post.AddComponent<WinchAnchor>();
            }

            // Perimeter forest pines & granite outcrops framing the 1 km² basin.
            for (int i = 0; i < 20; i++)
            {
                float rad = i * (360f / 20f) * Mathf.Deg2Rad;
                SpawnAsset(root, "env.tree.forest_pine", $"SlicePine{i}",
                    new Vector3(centerX + Mathf.Cos(rad) * (half - 24f), 0f, centerZ + Mathf.Sin(rad) * (half - 24f)),
                    new Color(.20f, .35f, .22f), addCollider: false, catalog: catalog);
                if (i % 2 == 0)
                {
                    SpawnAsset(root, "env.rock.granite_outcrop", $"SliceGranite{i}",
                        new Vector3(centerX + Mathf.Cos(rad + .14f) * (half - 14f), 0f, centerZ + Mathf.Sin(rad + .14f) * (half - 14f)),
                        new Color(.42f, .42f, .44f), addCollider: true, catalog: catalog);
                }
            }

            var spawn = slice.GarageSpawn;
            var vehicle = CreateScoutRig(root, new Vector3(spawn.Position.X, spawn.Position.Y + .4f, spawn.Position.Z));
            vehicle.transform.rotation = Quaternion.Euler(0f, spawn.YawDegrees, 0f);
            var router = vehicle.gameObject.AddComponent<InputRouter>();
            Camera.main.farClipPlane = 1500f;
            var camera = Camera.main.gameObject.AddComponent<ChaseCameraBehaviour>();
            camera.target = vehicle.transform;
            var driver = new GameObject("Vertical Slice Driver").AddComponent<VerticalSliceDriver>();
            driver.vehicle = vehicle;
            driver.input = router;
            driver.chaseCamera = camera;
            var fidelity = Camera.main.GetComponent<VisualFidelityDriver>();
            fidelity.vehicleBody = vehicle.transform;
            fidelity.chaseCamera = camera;
            AddVerticalSliceScenery(root, slice, content, fidelity);
            Save("VerticalSlice");
        }

        static void AddVerticalSliceScenery(
            Transform parent,
            VerticalSliceManifest slice,
            CampaignContent content,
            VisualFidelityDriver driver)
        {
            var go = new GameObject("VisualFidelityForestScenery");
            go.transform.SetParent(parent, false);
            var view = go.AddComponent<ForestSceneryView>();
            view.driver = driver;
            view.areaMin = new Vector2(slice.AreaMinX, slice.AreaMinZ);
            view.areaMax = new Vector2(slice.AreaMinX + slice.AreaSizeMeters, slice.AreaMinZ + slice.AreaSizeMeters);
            view.seed = (ulong)VisualFidelity.CanonicalVisualSeed;
            view.pineCount = 420;
            view.boulderCount = 160;
            view.pineMaterial = GetOrCreateForestMaterial(
                "ForestPine", new Color(.16f, .24f, .15f), smoothness: .22f, pbrId: "dirt_trail");
            view.boulderMaterial = GetOrCreateForestMaterial(
                "ForestGranite", new Color(.34f, .33f, .31f), smoothness: .18f, pbrId: "granite_rock");
            // Prompt 2's three depth layers: near ground detail, mid pines/boulders
            // (above) and a far treeline silhouette that fades into the haze.
            view.groundDetailMaterial = GetOrCreateForestMaterial(
                "ForestGroundDetail", new Color(.30f, .26f, .20f), smoothness: .12f, pbrId: "dirt_trail");
            view.treelineMaterial = GetOrCreateForestMaterial(
                "ForestTreeline", new Color(.12f, .16f, .13f), smoothness: .08f, pbrId: "dirt_trail");
            view.groundDetailCount = 240;
            view.treelineCount = 96;
            // Trees and logs sit flush on whatever ground they land on (ISS-014).
            view.sampleGroundHeight = true;

            var routePoints = new List<Vector3>
            {
                new Vector3(slice.GarageSpawn.Position.X, 18f, slice.GarageSpawn.Position.Z)
            };
            foreach (var route in slice.CheckpointRoutes)
                foreach (var checkpoint in route.Checkpoints)
                    routePoints.Add(new Vector3(checkpoint.X, 18f, checkpoint.Z));
            view.routePoints = routePoints.ToArray();

            var keepouts = new List<Vector3>
            {
                // BUG 6: the spawn disc is a *clearing*, not a 42 m hole in the forest. It is exactly the radius the
                // spawn grove leaves empty, so the trees start where the rig's own clearance ends.
                new Vector3(slice.GarageSpawn.Position.X, Wayfinder.Presentation.SpawnForestRules.ClearRadiusMeters,
                    slice.GarageSpawn.Position.Z),
                new Vector3(slice.ArrivalCenter.X, slice.ArrivalRadiusMeters + 12f, slice.ArrivalCenter.Z)
            };
            foreach (var landmark in slice.Landmarks)
            {
                var p = content.Landmarks[landmark.Id].Position;
                keepouts.Add(new Vector3(p.X, landmark.ObservationRadiusMeters + 12f, p.Z));
            }
            foreach (var id in slice.CacheIds)
            {
                var p = content.Caches[id].Position;
                keepouts.Add(new Vector3(p.X, 20f, p.Z));
            }
            foreach (var site in slice.CampSockets)
                keepouts.Add(new Vector3(site.Position.X, site.RadiusMeters + 10f, site.Position.Z));
            foreach (var site in slice.InspectTargets)
                keepouts.Add(new Vector3(site.Position.X, site.RadiusMeters + 10f, site.Position.Z));
            foreach (var site in slice.QuestItemSites)
                keepouts.Add(new Vector3(site.Position.X, site.RadiusMeters + 10f, site.Position.Z));
            foreach (var relay in slice.Relays)
                keepouts.Add(new Vector3(relay.Position.X, relay.RadiusMeters + 12f, relay.Position.Z));
            foreach (var route in slice.CheckpointRoutes)
                foreach (var checkpoint in route.Checkpoints)
                    keepouts.Add(new Vector3(checkpoint.X, route.RadiusMeters + 8f, checkpoint.Z));
            foreach (var feature in slice.GreyboxFeatures)
            {
                float radius = Mathf.Sqrt(feature.Size.X * feature.Size.X + feature.Size.Z * feature.Size.Z) * .5f + 12f;
                keepouts.Add(new Vector3(feature.Center.X, radius, feature.Center.Z));
            }
            view.keepoutPoints = keepouts.ToArray();

            // BUG 6: a real forest at the spawn — 48 pines on a phone, 96 on a desktop, 12–90 m out, 8 m clear of
            // the road, planted flush on the ground by the same planner the guard tests exercise.
            view.spawnGrove = true;
            view.spawnGroveCentre = new Vector3(slice.GarageSpawn.Position.X, 0f, slice.GarageSpawn.Position.Z);
            view.spawnGroveTrees = 0;
        }

        /// <summary>
        /// Forest dressing material: a real PBR surface (bark-like dirt relief for
        /// pines, granite for boulders and ground detail), tinted to the authored
        /// colour with GPU instancing on so the LEVEL 1 batches draw (prompt 2/3).
        /// </summary>
        static Material GetOrCreateForestMaterial(string name, Color color, float smoothness,
            string pbrId = "dirt_trail")
        {
            if (!AssetDatabase.IsValidFolder(SceneMaterialsDir))
            {
                Directory.CreateDirectory(SceneMaterialsDir);
                AssetDatabase.Refresh();
            }

            string path = SceneMaterialsDir + "/" + name + ".mat";
            var material = GetOrCreateTintedPbrMaterial(path, name, pbrId, color, tintCompensated: false);
            material.SetFloat("_Smoothness", Mathf.Clamp(smoothness, 0f, 1f));
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>
        /// Streaming mainland world shell (§6.4, §14.2, KI-037): initializes <see cref="WorldStreamer"/>
        /// over the baked continental heightfield, five-biome route network, scatter surface, active
        /// campaign vehicle rig, AND places verified 3D streaming meshes across all 5 garages, camps,
        /// landmarks, caches, relics, and regional biome overlooks.
        /// </summary>
        static void BuildWorldShell()
        {
            NewScene("WorldShell");
            var content = CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir);
            var catalog = content.StreamingAssets;
            var routes = MainlandRouteGraph.FromFile(
                Path.Combine(ProjectSetup.CanonicalContentDir, "routes.json"));
            TerrainCorridors.Bind(routes);   // Phase E2: relief is graded against these roads
            var noise = new NoiseField();

            var root = new GameObject("WorldShell").transform;
            var streamer = root.gameObject.AddComponent<WorldStreamer>();
            streamer.TerrainMaterial = GetScaledPbrMaterial("dirt_trail", WorldConstants.ChunkSizeMeters, WorldConstants.ChunkSizeMeters);
            streamer.ForestTerrainMaterial = streamer.TerrainMaterial;
            streamer.CanyonTerrainMaterial = GetScaledPbrMaterial("sand_dune", WorldConstants.ChunkSizeMeters, WorldConstants.ChunkSizeMeters);
            streamer.CityTerrainMaterial = GetScaledPbrMaterial("asphalt_broken", WorldConstants.ChunkSizeMeters, WorldConstants.ChunkSizeMeters);
            streamer.WetlandsTerrainMaterial = GetScaledPbrMaterial("mud_wetland", WorldConstants.ChunkSizeMeters, WorldConstants.ChunkSizeMeters);
            streamer.HighlandsTerrainMaterial = GetScaledPbrMaterial("snow_packed", WorldConstants.ChunkSizeMeters, WorldConstants.ChunkSizeMeters);
            streamer.PropMaterial = Material(new Color(.24f, .33f, .21f));
            streamer.WinchAnchorMaterial = Material(new Color(.84f, .62f, .18f));
            streamer.Initialize(routes, catalog: catalog);
            // BUG 3: Vector2 (x, z) — a Unity-serializable list that survives a built scene.
            foreach (var g in content.Garages.Values)
                streamer.GarageAnchors.Add(new Vector2(g.Position.X, g.Position.Z));

            // Continental 3D POIs across all 5 regions (Home & Outpost Garages, Camps, Landmarks, Caches, Relics, Biome Landmarks)
            var poiRoot = new GameObject("ContinentalPOIs").transform;
            poiRoot.SetParent(root, false);

            foreach (var g in content.Garages.Values)
            {
                float gy = noise.BaseHeight(g.Position.X, g.Position.Z);
                Vector3 bayPos = new Vector3(g.Position.X - 14f, gy, g.Position.Z - 12f);
                SpawnAsset(poiRoot, StreamingAssetBindings.GarageBuildingFor(g.Id), "Garage " + g.Id,
                    bayPos, new Color(.50f, .45f, .40f), addCollider: true, catalog: catalog);
                SpawnAsset(poiRoot, StreamingAssetBindings.GarageFuelDepotAssetId, "FuelDepot " + g.Id,
                    bayPos + new Vector3(-9f, 0f, 2f), new Color(.56f, .58f, .60f), addCollider: true, catalog: catalog);
                SpawnAsset(poiRoot, StreamingAssetBindings.CargoPalletStackAssetId, "CargoApron " + g.Id,
                    bayPos + new Vector3(8f, 0f, -2f), new Color(.62f, .49f, .28f), addCollider: true, catalog: catalog);
            }

            foreach (var camp in content.Camps.Values)
            {
                float cy = noise.BaseHeight(camp.Position.X, camp.Position.Z);
                SpawnAsset(poiRoot, StreamingAssetBindings.FieldCampAssetId, "Camp " + camp.Id,
                    new Vector3(camp.Position.X, cy, camp.Position.Z), new Color(.58f, .46f, .32f),
                    addCollider: true, catalog: catalog);
            }

            foreach (var lm in content.Landmarks.Values)
            {
                float ly = noise.BaseHeight(lm.Position.X, lm.Position.Z);
                var biome = WorldHydrology.NearestBiome(lm.Position.X, lm.Position.Z);
                string lmAsset = StreamingAssetBindings.LandmarkAssetFor(lm.Id, lm.Vista, biome);
                SpawnAsset(poiRoot, lmAsset, "Landmark " + lm.Id,
                    new Vector3(lm.Position.X, ly, lm.Position.Z),
                    lm.Vista ? new Color(.85f, .75f, .35f) : new Color(.70f, .56f, .40f),
                    addCollider: true, catalog: catalog);
            }

            foreach (var cache in content.Caches.Values)
            {
                float cy = noise.BaseHeight(cache.Position.X, cache.Position.Z);
                SpawnAsset(poiRoot, StreamingAssetBindings.SalvageCacheAssetId, "Cache " + cache.Id,
                    new Vector3(cache.Position.X, cy, cache.Position.Z), new Color(.25f, .55f, .75f),
                    addCollider: false, catalog: catalog);
            }

            foreach (var relic in content.Relics.Values)
            {
                float ry = noise.BaseHeight(relic.Position.X, relic.Position.Z);
                SpawnAsset(poiRoot, StreamingAssetBindings.TelemetryPodAssetId, "Relic " + relic.Id,
                    new Vector3(relic.Position.X, ry, relic.Position.Z), new Color(.86f, .74f, .28f),
                    addCollider: false, catalog: catalog);
            }

            // Signature regional setpieces ensuring all 5 biome landmarks (observatory, overpass, pump station, hoodoo, cypress, larch, basalt) stand in WorldShell
            PlaceWorldSetpiece(poiRoot, StreamingAssetBindings.HighlandObservatoryAssetId, "HighlandObservatoryDome", 4920f, 5120f, new Color(.72f, .75f, .80f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, StreamingAssetBindings.WetlandPumpStationAssetId, "WetlandPumpStation", 2140f, 4240f, new Color(.44f, .50f, .48f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, StreamingAssetBindings.CityOverpassAssetId, "RuinedCityOverpass", 3920f, 3120f, new Color(.48f, .48f, .50f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, "env.rock.canyon_hoodoo", "CanyonSandstoneHoodoo", 2920f, 1840f, new Color(.72f, .42f, .28f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, "env.tree.wetland_cypress", "WetlandButtressedCypress", 2160f, 4260f, new Color(.22f, .36f, .24f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, "env.tree.highland_larch", "HighlandWindsweptLarch", 4945f, 5135f, new Color(.24f, .38f, .26f), noise, catalog);
            PlaceWorldSetpiece(poiRoot, "env.rock.basalt_column_cluster", "HighlandBasaltColumns", 4960f, 5150f, new Color(.28f, .29f, .32f), noise, catalog);

            BuildRebuildables(root, streamer, poiRoot, content, noise, catalog);

            var home = content.Garages["garage.home"].Position;
            float groundY = noise.BaseHeight(home.X, home.Z);
            streamer.StepAt(home.X, home.Z);

            var vehicle = CreateScoutRig(root, new Vector3(home.X, groundY + 0.85f, home.Z));
            streamer.FollowTarget = vehicle.transform;
            var router = vehicle.gameObject.AddComponent<InputRouter>();
            Camera.main.farClipPlane = 2200f;
            var camera = Camera.main.gameObject.AddComponent<ChaseCameraBehaviour>();
            camera.target = vehicle.transform;
            var driver = new GameObject("Mainland Driver").AddComponent<VerticalSliceDriver>();
            driver.vehicle = vehicle;
            driver.input = router;
            driver.chaseCamera = camera;
            var fidelity = Camera.main.GetComponent<VisualFidelityDriver>();
            fidelity.vehicleBody = vehicle.transform;
            fidelity.chaseCamera = camera;

            // BUG 6: the mainland shell gets the same spawn forest as the vertical slice. The streamer dresses the
            // terrain; without this the home garage opened onto a bare plain, which is the report the phone gave.
            var spawnForestGo = new GameObject("WorldShellSpawnForest");
            spawnForestGo.transform.SetParent(root, false);
            var spawnForest = spawnForestGo.AddComponent<ForestSceneryView>();
            spawnForest.driver = fidelity;
            spawnForest.areaMin = new Vector2(home.X - 300f, home.Z - 300f);
            spawnForest.areaMax = new Vector2(home.X + 300f, home.Z + 300f);
            spawnForest.seed = (ulong)VisualFidelity.CanonicalVisualSeed;
            spawnForest.pineCount = 260;
            spawnForest.boulderCount = 90;
            spawnForest.groundDetailCount = 120;
            spawnForest.treelineCount = 64;
            spawnForest.pineMaterial = GetOrCreateForestMaterial(
                "WorldPine", new Color(.16f, .24f, .15f), smoothness: .22f, pbrId: "dirt_trail");
            spawnForest.boulderMaterial = GetOrCreateForestMaterial(
                "WorldGranite", new Color(.34f, .33f, .31f), smoothness: .18f, pbrId: "granite_rock");
            spawnForest.groundDetailMaterial = GetOrCreateForestMaterial(
                "WorldGroundDetail", new Color(.30f, .26f, .20f), smoothness: .12f, pbrId: "dirt_trail");
            spawnForest.treelineMaterial = GetOrCreateForestMaterial(
                "WorldTreeline", new Color(.12f, .16f, .13f), smoothness: .08f, pbrId: "dirt_trail");
            spawnForest.sampleGroundHeight = true;
            spawnForest.spawnGrove = true;
            spawnForest.spawnGroveCentre = new Vector3(home.X, 0f, home.Z);
            // The home garage is a building: keep the grove out of it, and out of the apron in front.
            spawnForest.keepoutPoints = new[]
            {
                new Vector3(home.X, SpawnForestRules.ClearRadiusMeters + 10f, home.Z)
            };

            float cityY = noise.BaseHeight(WorldConstants.CityRelayAnchor.x, WorldConstants.CityRelayAnchor.z);
            AddVisualFidelityAvenue(root,
                new Vector3(WorldConstants.CityRelayAnchor.x - 400f, cityY, WorldConstants.CityRelayAnchor.z),
                new Vector3(WorldConstants.CityRelayAnchor.x + 400f, cityY, WorldConstants.CityRelayAnchor.z));
            Save("WorldShell");
        }

        /// <summary>
        /// BUG 1 hotfix: author the objects the world rebuilds and register them on the
        /// <see cref="WorldRebuildView"/> that lives on the streamer's own GameObject. Without this the
        /// registration API had no callers and every scene loaded with an empty view.
        /// <para>
        /// The five regional relay towers stand at their authored sites; the Q07 Canyon bridge gets both a
        /// barrier (removed by <c>site.canyon.bridge</c>) and an intact span (shown by it); a forest rockfall
        /// pile is registered against <c>shortcut.forest.rockfall</c>. Relay towers are the only props whose
        /// look changes, and the view clones their material before tinting, so nothing here shares a mutable
        /// material with the rest of the world.
        /// </para>
        /// </summary>
        static void BuildRebuildables(
            Transform root,
            WorldStreamer streamer,
            Transform poiRoot,
            CampaignContent content,
            NoiseField noise,
            IReadOnlyDictionary<string, StreamingAssetDefinition> catalog)
        {
            var view = streamer.gameObject.GetComponent<WorldRebuildView>()
                       ?? streamer.gameObject.AddComponent<WorldRebuildView>();

            var rebuildRoot = new GameObject("Rebuildables").transform;
            rebuildRoot.SetParent(root, false);

            foreach (string relayId in WorldRebuildRules.RegionalRelayIds)
            {
                if (!content.Sites.TryGetValue(relayId, out var site)) continue;
                var tower = SpawnAsset(rebuildRoot, StreamingAssetBindings.RelayTowerAssetId, "RelayTower " + relayId,
                    new Vector3(site.Position.X, noise.BaseHeight(site.Position.X, site.Position.Z), site.Position.Z),
                    new Color(.42f, .44f, .46f), addCollider: true, catalog: catalog);
                var beacon = tower.GetComponentInChildren<Renderer>();
                if (beacon != null) view.RegisterRelayBeacon(relayId, beacon);
            }

            if (content.Sites.TryGetValue("site.canyon.bridge", out var bridgeSite))
            {
                float bx = bridgeSite.Position.X, bz = bridgeSite.Position.Z;
                float by = noise.BaseHeight(bx, bz);
                var barrier = SpawnAsset(rebuildRoot, StreamingAssetBindings.CityConcreteBarrierAssetId,
                    "BridgeBarrier bridge.canyon.q07", new Vector3(bx, by, bz + 6f),
                    new Color(.55f, .50f, .45f), addCollider: true, catalog: catalog);
                view.RegisterBlocker("bridge.canyon.q07", barrier);

                var span = SpawnAsset(rebuildRoot, StreamingAssetBindings.BridgeSpanAssetId,
                    "BridgeSpan bridge.canyon.q07", new Vector3(bx, by + .4f, bz),
                    new Color(.62f, .58f, .52f), addCollider: true, catalog: catalog);
                span.SetActive(false);              // the scene starts unrepaired; the save decides
                view.RegisterRepairedSpan("bridge.canyon.q07", span);
            }

            // Authored rockfall shortcut, kept 25 m off the forest route so a blocked pile never closes a
            // drivable road. Visual only until content grants its flag (Docs/KNOWN_ISSUES.md KI-070).
            if (content.Sites.TryGetValue("relay.forest", out var forestRelay))
            {
                float rx = forestRelay.Position.X + 25f, rz = forestRelay.Position.Z - 18f;
                var rocks = SpawnAsset(rebuildRoot, "env.rock.mossy_cluster", "Rockfall shortcut.forest.rockfall",
                    new Vector3(rx, noise.BaseHeight(rx, rz), rz), new Color(.34f, .38f, .30f),
                    addCollider: true, catalog: catalog);
                view.RegisterBlocker("shortcut.forest.rockfall", rocks);
            }
        }

        static void PlaceWorldSetpiece(
            Transform parent,
            string assetId,
            string name,
            float x,
            float z,
            Color color,
            NoiseField noise,
            IReadOnlyDictionary<string, StreamingAssetDefinition> catalog)
        {
            float y = noise.BaseHeight(x, z);
            SpawnAsset(parent, assetId, name, new Vector3(x, y, z), color, addCollider: true, catalog: catalog);
        }

        static void SpawnFleetShowcase(
            Transform parent,
            Vector3 origin,
            IReadOnlyDictionary<string, StreamingAssetDefinition> catalog)
        {
            var fleetRoot = new GameObject("ExpeditionFleetShowcase").transform;
            fleetRoot.SetParent(parent, false);
            fleetRoot.position = origin;

            var tireMat = Material(new Color(.11f, .12f, .13f));
            (string vehicleId, string label, Color color)[] fleet =
            {
                ("vehicle.mule.m2", "Fleet_Mule_M2", new Color(.55f, .48f, .30f)),
                ("vehicle.lynx.l3", "Fleet_Lynx_L3", new Color(.28f, .52f, .58f)),
                ("vehicle.atlas.a4", "Fleet_Atlas_A4", new Color(.64f, .30f, .24f))
            };

            Vector3[] wheelOffsets =
            {
                new Vector3(-.88f, .38f, 1.35f),
                new Vector3(.88f, .38f, 1.35f),
                new Vector3(-.88f, .38f, -1.35f),
                new Vector3(.88f, .38f, -1.35f)
            };

            for (int i = 0; i < fleet.Length; i++)
            {
                Vector3 bayOrigin = origin + new Vector3(i * 4.2f, 0f, 0f);
                var chassis = SpawnAsset(fleetRoot, StreamingAssetBindings.ChassisForVehicle(fleet[i].vehicleId),
                    fleet[i].label + "_Chassis", bayOrigin, fleet[i].color, addCollider: true, catalog: catalog);
                // Parked fleet rigs get the same contact shadow and lamps as the hero
                // (prompts 5 and 7: "all four vehicle rigs"); they have no wheels, so
                // articulation is zero and no spray is ever emitted for them.
                chassis.AddComponent<VehicleGroundShadow>();
                chassis.AddComponent<VehicleLightRig>();
                for (int w = 0; w < wheelOffsets.Length; w++)
                {
                    var wheelGo = SpawnAsset(fleetRoot, StreamingAssetBindings.WheelForVehicle(fleet[i].vehicleId),
                        $"{fleet[i].label}_Wheel_{w}", bayOrigin + wheelOffsets[w],
                        new Color(.11f, .12f, .13f), addCollider: false, catalog: catalog);
                    wheelGo.GetComponent<Renderer>().sharedMaterial = tireMat;
                }
            }
        }

        static GameObject SpawnAsset(
            Transform parent,
            string assetId,
            string name,
            Vector3 position,
            Color color,
            bool addCollider,
            IReadOnlyDictionary<string, StreamingAssetDefinition> catalog = null)
        {
            var map = catalog ?? CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir).StreamingAssets;
            var def = map[assetId];
            var go = StreamingMeshRuntime.InstantiateModel(
                def,
                Material(color),
                parent,
                addBoxCollider: addCollider,
                meshResolver: ProjectSetup.LoadOrCreateStreamingMeshAsset);
            go.name = name;
            go.transform.position = position;
            return go;
        }

        /// <summary>Visual-only marker (no collider) standing on the ground at <paramref name="p"/>.</summary>
        static GameObject Marker(Transform parent, string name, Vector3 scale, WorldPoint p, float centerY, Color color)
        {
            var go = Box(parent, name, scale, new Vector3(p.X, centerY, p.Z), color);
            Object.DestroyImmediate(go.GetComponent<Collider>());
            return go;
        }

        public static VehicleController CreateScoutRig(Transform parent, Vector3 position)
        {
            var catalog = CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir).StreamingAssets;
            var go = new GameObject("Scout S1");
            go.transform.SetParent(parent, false);
            go.transform.position = position;
            go.layer = 2; // Ignore Raycast: the chase camera must not collide with its own rig.
            var body = go.AddComponent<Rigidbody>();
            var spec = VehicleSpec.ScoutS1();
            body.mass = spec.DryMassKg + spec.FuelCapacityLiters * VehicleSpec.FuelDensityKgPerLiter;
            body.centerOfMass = new Vector3(0f, .1f, 0f);
            body.interpolation = RigidbodyInterpolation.Interpolate;
            // Hotfix, Bug 1: the aero/rolling model does the real deceleration; this is the damping floor.
            body.linearDamping = Wayfinder.Simulation.VehicleDragMath.BaselineLinearDamping;
            body.angularDamping = Wayfinder.Simulation.VehicleDragMath.BaselineAngularDamping;
            body.collisionDetectionMode = CollisionDetectionMode.ContinuousDynamic;
            var hull = go.AddComponent<BoxCollider>();
            hull.center = new Vector3(0f, .30f, 0f);
            hull.size = new Vector3(1.7f, .7f, 3.9f);

            var controller = go.AddComponent<VehicleController>();
            controller.spec = spec;
            // ISS-030: the vehicle's voice. A placeholder procedural clip plays until real
            // assets land (Docs/ASSET_MANIFEST.csv), and the mix comes from the session
            // settings through VehicleAudioView.ApplySettings.
            var audioGo = new GameObject("Vehicle Audio");
            audioGo.transform.SetParent(go.transform, false);
            var vehicleAudio = audioGo.AddComponent<Wayfinder.Presentation.VehicleAudioView>();
            vehicleAudio.controller = controller;
            var wheels = new WheelCollider[4];
            var visuals = new Transform[4];
            for (int i = 0; i < 4; i++)
            {
                bool front = i < 2;
                var wheelGo = new GameObject(new[] { "Front Left", "Front Right", "Rear Left", "Rear Right" }[i]);
                wheelGo.transform.SetParent(go.transform, false);
                wheelGo.layer = 2;
                wheelGo.transform.localPosition = new Vector3((i % 2 == 0 ? -1f : 1f) * spec.TrackM * .5f,
                    0f, (front ? 1f : -1f) * spec.WheelbaseM * .5f);
                var wheel = wheelGo.AddComponent<WheelCollider>();
                wheel.radius = spec.WheelRadiusM;
                wheel.mass = 20f;
                wheel.suspensionDistance = spec.SuspensionTravelM;
                wheel.suspensionSpring = new JointSpring
                {
                    spring = front ? spec.SpringRateFrontNm : spec.SpringRateRearNm,
                    damper = front ? spec.DamperFrontNsm : spec.DamperRearNsm,
                    targetPosition = .5f
                };
                wheel.sprungMass = body.mass * (front ? spec.FrontAxleLoadFraction : 1f - spec.FrontAxleLoadFraction) * .5f;
                wheels[i] = wheel;
                var pivot = new GameObject(wheelGo.name + " Visual").transform;
                pivot.gameObject.layer = 2;
                pivot.SetParent(go.transform, false);
                pivot.localPosition = wheelGo.transform.localPosition;
                visuals[i] = pivot;
            }
            controller.wheelFrontLeft = wheels[0]; controller.wheelFrontRight = wheels[1];
            controller.wheelRearLeft = wheels[2]; controller.wheelRearRight = wheels[3];
            controller.wheelVisualFrontLeft = visuals[0]; controller.wheelVisualFrontRight = visuals[1];
            controller.wheelVisualRearLeft = visuals[2]; controller.wheelVisualRearRight = visuals[3];

            StreamingMeshRuntime.ApplyVehicleVisuals(
                controller,
                "vehicle.scout.s1",
                showCargoStack: false,
                chassisMaterial: GetPbrMaterial("vehicle_paint_hero"),
                wheelMaterial: Material(new Color(.10f, .11f, .12f)),
                cargoMaterial: Material(new Color(.62f, .49f, .28f)),
                catalog: catalog,
                meshResolver: ProjectSetup.LoadOrCreateStreamingMeshAsset);

            // Phase B2 rig visuals (KI-055/KI-051): the soft contact shadow under the
            // chassis, the HDR head/tail lamps plus their two forward spots, and the
            // pooled wheel spray. All three are inert until the driver raises LEVEL 4
            // (shadow), LEVEL 6 (lamps) and LEVEL 8 (spray); none touches physics.
            go.AddComponent<VehicleGroundShadow>();
            go.AddComponent<VehicleLightRig>();
            go.AddComponent<WheelSprayView>();
            // Phase F1: the visible winch line. Inert until a winch is attached, so a scene with no
            // winch module simply never shows a cable.
            go.AddComponent<WinchCableView>();
            return controller;
        }

        const string GreyboxMaterialsDir = "Assets/Wayfinder/Art/Generated/Greybox";

        /// <summary>
        /// Prompt 3: "replace every flat colour with PBR materials." Every greybox
        /// colour therefore resolves to a real generated PBR surface (base map,
        /// normal, metallic/smoothness and AO all from one heightfield) tinted so
        /// the scene keeps the brightness the greybox author intended. Surfaces
        /// that genuinely need alpha (the water channel) keep a transparent Lit
        /// material instead, because a terrain PBR surface has no alpha to spend.
        /// </summary>
        static Material Material(Color color)
        {
            if (color.a < 0.999f) return TransparentMaterial(color);
            Directory.CreateDirectory(GreyboxMaterialsDir);
            if (!AssetDatabase.IsValidFolder(GreyboxMaterialsDir)) AssetDatabase.Refresh();
            string path = $"{GreyboxMaterialsDir}/Color_{ColorUtility.ToHtmlStringRGBA(color)}.mat";
            return GetOrCreateTintedPbrMaterial(path, "Greybox_" + ColorUtility.ToHtmlStringRGBA(color),
                PbrIdForColor(color), color, tintCompensated: true);
        }

        /// <summary>Transparent surface (water/glass-like) built from URP Lit in
        /// transparent mode, so LEVEL 0 water keeps the opacity it always had.</summary>
        static Material TransparentMaterial(Color color)
        {
            Directory.CreateDirectory(GreyboxMaterialsDir);
            if (!AssetDatabase.IsValidFolder(GreyboxMaterialsDir)) AssetDatabase.Refresh();
            string path = $"{GreyboxMaterialsDir}/Transparent_{ColorUtility.ToHtmlStringRGBA(color)}.mat";
            var existing = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (existing != null) return existing;
            var shader = Shader.Find("Universal Render Pipeline/Lit");
            if (shader == null)
                throw new System.InvalidOperationException("URP Lit shader missing; resolve URP packages first.");
            var material = new Material(shader) { name = "Transparent_" + ColorUtility.ToHtmlStringRGBA(color) };
            material.SetColor("_BaseColor", color);
            material.SetFloat("_Surface", 1f);
            material.SetFloat("_Blend", 0f);
            material.SetFloat("_SrcBlend", (float)UnityEngine.Rendering.BlendMode.SrcAlpha);
            material.SetFloat("_DstBlend", (float)UnityEngine.Rendering.BlendMode.OneMinusSrcAlpha);
            material.SetFloat("_ZWrite", 0f);
            material.SetFloat("_Smoothness", .92f);
            material.SetFloat("_Metallic", 0f);
            material.EnableKeyword("_SURFACE_TYPE_TRANSPARENT");
            material.SetOverrideTag("RenderType", "Transparent");
            material.renderQueue = (int)UnityEngine.Rendering.RenderQueue.Transparent;
            AssetDatabase.CreateAsset(material, path);
            return material;
        }

        /// <summary>
        /// Chooses the generated PBR family that best matches a greybox colour:
        /// greens/browns read as trail dirt or mud, blues as painted metal, warm
        /// yellows as sand, and neutral greys split by brightness into asphalt,
        /// granite, paving and packed snow.
        /// </summary>
        static string PbrIdForColor(Color color)
        {
            float luma = .299f * color.r + .587f * color.g + .114f * color.b;
            bool greenish = color.g > color.r * 1.08f && color.g > color.b * 1.08f;
            bool brownish = color.r > color.g * 1.12f && color.g >= color.b * .95f;
            bool bluish = color.b > color.r * 1.12f && color.b > color.g * 1.04f;
            if (greenish || brownish) return luma < .22f ? "mud_wetland" : "dirt_trail";
            if (bluish) return luma < .30f ? "painted_metal" : "concrete_paving";
            if (color.r > .55f && color.g > .45f && color.b < .38f) return "sand_dune";
            if (luma < .18f) return "asphalt_broken";
            if (luma < .45f) return "granite_rock";
            if (luma < .70f) return "concrete_paving";
            return "snow_packed";
        }

        /// <summary>
        /// Creates (or refreshes) a URP Lit material whose maps come from
        /// <paramref name="pbrId"/>. With <paramref name="tintCompensated"/> the
        /// tint divides by the base albedo so a dark grey box stays dark instead
        /// of becoming "concrete × 0.2"; otherwise the colour is the multiplier
        /// the caller wants (forest tinting).
        /// </summary>
        static Material GetOrCreateTintedPbrMaterial(string path, string assetName, string pbrId,
            Color color, bool tintCompensated)
        {
            string dir = Path.GetDirectoryName(path);
            if (!string.IsNullOrEmpty(dir))
            {
                Directory.CreateDirectory(dir);
                if (!AssetDatabase.IsValidFolder(dir)) AssetDatabase.Refresh();
            }

            var definition = PbrCatalog.ById(pbrId);
            if (definition == null)
                throw new System.InvalidOperationException("Unknown PBR material: " + pbrId);
            var source = GetPbrMaterial(pbrId);
            var litShader = Shader.Find("Universal Render Pipeline/Lit");
            var material = AssetDatabase.LoadAssetAtPath<Material>(path);
            if (material == null || material.shader != litShader || material.GetTexture("_BaseMap") == null)
            {
                if (material != null) AssetDatabase.DeleteAsset(path);
                material = new Material(source) { name = assetName };
                AssetDatabase.CreateAsset(material, path);
            }
            else
            {
                material.CopyPropertiesFromMaterial(source);
            }

            var albedo = definition.BaseAlbedoLinear;
            float r = color.r, g = color.g, b = color.b;
            if (tintCompensated)
            {
                r /= Mathf.Max(.02f, albedo.R);
                g /= Mathf.Max(.02f, albedo.G);
                b /= Mathf.Max(.02f, albedo.B);
            }
            material.SetColor("_BaseColor", new Color(Mathf.Clamp(r, .05f, 1.6f), Mathf.Clamp(g, .05f, 1.6f),
                Mathf.Clamp(b, .05f, 1.6f), 1f));
            material.enableInstancing = true;
            EditorUtility.SetDirty(material);
            return material;
        }

        /// <summary>Assigns a generated PBR surface sized in metres to a greybox
        /// primitive, so a 20 m ramp tiles its real 40 cm paving features instead
        /// of stretching one tile across the whole face (prompt 3).</summary>
        static GameObject Dress(GameObject go, string pbrId, float widthMeters, float heightMeters)
        {
            var renderer = go.GetComponent<Renderer>();
            if (renderer == null) return go;
            renderer.sharedMaterial = GetScaledPbrMaterial(pbrId, widthMeters, heightMeters);
            return go;
        }

        static GameObject Box(Transform parent, string name, Vector3 scale, Vector3 position, Color color)
        {
            var go = GameObject.CreatePrimitive(PrimitiveType.Cube);
            go.name = name;
            go.transform.SetParent(parent);
            go.transform.localScale = scale;
            go.transform.position = position;
            go.GetComponent<Renderer>().sharedMaterial = Material(color);
            return go;
        }
    }
}

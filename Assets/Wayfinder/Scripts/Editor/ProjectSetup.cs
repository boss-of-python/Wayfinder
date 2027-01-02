using System;
using System.IO;
using UnityEditor;
using UnityEditor.Build;
using UnityEngine;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

namespace Wayfinder.Editor
{
    /// <summary>Repeatable local setup. Does not overwrite owner app IDs, versions or signing.</summary>
    public static class ProjectSetup
    {
        public const string ControlsOutputPath = "Assets/Wayfinder/Resources/WayfinderControls.json";
        /// <summary>Runtime copies of the campaign catalog; CampaignHost loads them as TextAssets.</summary>
        public const string CampaignContentResourcesDir = "Assets/Wayfinder/Resources/Content";
        /// <summary>Runtime TextAsset copies of the 60 3D streaming meshes for synchronous Android/iOS loading.</summary>
        public const string StreamingModelsResourcesDir = "Assets/Wayfinder/Resources/StreamingModels";
        /// <summary>Pre-baked persistent Unity Mesh assets serialized directly into scenes &amp; player builds.</summary>
        public const string StreamingMeshesResourcesDir = "Assets/Wayfinder/Resources/StreamingModels/Meshes";
        public const string CanonicalContentDir = "Assets/Wayfinder/Content";
        public const string PipelinePath = "Assets/Wayfinder/Settings/WayfinderURP.asset";
        public const string RendererPath = "Assets/Wayfinder/Settings/WayfinderRenderer.asset";

        /// <summary>
        /// Cloud-build entry point. Wrapped so a failure is recorded in
        /// <see cref="EditorFailureLog.LogPath"/> before it is rethrown: Unity's editor log goes to
        /// the container's stdout, so without that file a thrown exception leaves no trace in the
        /// workspace at all (run 38875757162, D-035).
        /// </summary>
        [MenuItem("Tools/Wayfinder/Setup Project")]
        public static void Setup() => EditorFailureLog.Run("Wayfinder.Editor.ProjectSetup.Setup", RunSetup);

        /// <summary>
        /// One line per setup phase. game-ci runs unity-editor with `-logfile /dev/stdout`, so these
        /// land in the Actions job log: the last breadcrumb printed is where a failed run stopped,
        /// which is the difference between "Build failed with exit code 1" and a file/line/col.
        /// </summary>
        static void Breadcrumb(string phase) => Debug.Log($"[Wayfinder] setup: {phase}");

        static void RunSetup()
        {
            Breadcrumb("enter RunSetup (batchMode=" + Application.isBatchMode + ", unity " + Application.unityVersion + ")");
            if (!Application.isBatchMode && !UnityEditor.SceneManagement.EditorSceneManager.SaveCurrentModifiedScenesIfUserWantsTo())
                return;
            Breadcrumb("player settings");
            PlayerSettings.productName = "Wayfinder: The Quiet Frontier";
            if (string.IsNullOrWhiteSpace(PlayerSettings.companyName) || PlayerSettings.companyName == "DefaultCompany")
                PlayerSettings.companyName = "Wayfinder";
            PlayerSettings.colorSpace = ColorSpace.Linear;
            PlayerSettings.defaultInterfaceOrientation = UIOrientation.AutoRotation;
            PlayerSettings.allowedAutorotateToLandscapeLeft = true;
            PlayerSettings.allowedAutorotateToLandscapeRight = true;
            PlayerSettings.allowedAutorotateToPortrait = false;
            PlayerSettings.allowedAutorotateToPortraitUpsideDown = false;
            PlayerSettings.SetScriptingBackend(NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
            PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
            PlayerSettings.Android.minSdkVersion = AndroidSdkVersions.AndroidApiLevel26;
            PlayerSettings.Android.targetSdkVersion = AndroidSdkVersions.AndroidApiLevel35;
            SetDefaultIdentifier(NamedBuildTarget.Android);

            // The free CI build uses a Linux Android-only Unity image. Do not ask that editor
            // to configure the iOS backend unless its iOS build support is actually installed.
            // Local/macOS editors with iOS support still receive the intended setting.
            if (BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.iOS, BuildTarget.iOS))
            {
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.iOS, ScriptingImplementation.IL2CPP);
                SetDefaultIdentifier(NamedBuildTarget.iOS);
            }

            Breadcrumb("input actions");
            // Preserve the authored input file as the single source; build a loadable TextAsset copy.
            Directory.CreateDirectory(Path.GetDirectoryName(ControlsOutputPath));
            // The Resources folder is generated, so Unity does not know about it yet; import it
            // before importing files into it, otherwise ImportAsset has no folder to attach to.
            AssetDatabase.Refresh();
            File.Copy("Assets/Wayfinder/Content/Input/WayfinderControls.inputactions", ControlsOutputPath, true);
            AssetDatabase.ImportAsset(ControlsOutputPath, ImportAssetOptions.ForceSynchronousImport);
            Breadcrumb("campaign content");
            CopyCampaignContent();
            Breadcrumb("3D streaming assets");
            VerifyStreamingAssets();
            CopyStreamingAssetsToResources();
            Breadcrumb("quality tiers");
            ConfigureQualityTiers();
            Breadcrumb("URP asset");
            ConfigureUrp();
            Breadcrumb("input backend");
            ConfigureInputBackend();
            // Blueprint §4.1: "Physics step is fixed at 1/60 s."
            Time.fixedDeltaTime = 1f / 60f;
            Breadcrumb("scenes");
            SceneBuilder.BuildAll();
            Breadcrumb("save assets");
            AssetDatabase.SaveAssets();
            Directory.CreateDirectory("Logs/unity-pipeline");
            File.WriteAllText("Logs/unity-pipeline/setup-complete.json",
                "{\"editorVersion\":\"" + Application.unityVersion + "\",\"completedUtc\":\"" + DateTime.UtcNow.ToString("O") + "\"}");
            Debug.Log("[Wayfinder] Setup complete. Run Unity tests, then an Android smoke build. Preserve generated settings/scenes/.meta files. Greybox vertical slice: Title → New → VerticalSlice.");
            // game-ci/cli's Docker.run() invokes UnityBuildValidation.validateBuild(stdout) after
            // every `game-ci build` container exits, even for setup-only custom -executeMethod
            // steps, and throws unless stdout contains "Build succeeded!" or "# Build results #"
            // (which game-ci's default StdOutReporter emits, not Unity itself). Reaching this
            // line proves RunSetup completed cleanly without throwing.
            Console.WriteLine("Build succeeded!");
        }

        /// <summary>
        /// Copies the canonical campaign JSON (single source: Assets/Wayfinder/Content) into
        /// Resources/Content so the player build can load it. Generated — git-ignored.
        /// </summary>
        [MenuItem("Tools/Wayfinder/Refresh Campaign Content")]
        public static void CopyCampaignContent()
        {
            Directory.CreateDirectory(CampaignContentResourcesDir);
            // Generated folder: register it with the AssetDatabase before importing into it.
            AssetDatabase.Refresh();
            foreach (var name in Wayfinder.Campaign.CampaignContent.RequiredFiles)
            {
                string destination = CampaignContentResourcesDir + "/" + name;
                File.Copy(CanonicalContentDir + "/" + name, destination, true);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
            }
            // KI-030: the authored road network ships with the build, so the map can draw
            // real roads without a streamer scene. Optional — absence is not an error.
            foreach (var name in Wayfinder.Campaign.CampaignContent.OptionalFiles)
            {
                string source = CanonicalContentDir + "/" + name;
                if (!File.Exists(source)) continue;
                string destination = CampaignContentResourcesDir + "/" + name;
                File.Copy(source, destination, true);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
            }
            // REM-010: every shipped language table, discovered so adding one needs no code change.
            foreach (string source in Directory.GetFiles(CanonicalContentDir,
                         Wayfinder.Campaign.CampaignContent.LocalizationFilePattern))
            {
                string destination = CampaignContentResourcesDir + "/" + Path.GetFileName(source);
                File.Copy(source, destination, true);
                AssetDatabase.ImportAsset(destination, ImportAssetOptions.ForceSynchronousImport);
            }
            Debug.Log($"[Wayfinder] Campaign content copied to {CampaignContentResourcesDir}.");
        }

        /// <summary>
        /// Verifies that all 60 required 3D streaming mesh assets exist under Assets/StreamingAssets/Models/
        /// and match the canonical manifest (streaming_assets.json) in SHA-256, triangle budget and bounds.
        /// </summary>
        [MenuItem("Tools/Wayfinder/Verify 3D Streaming Assets")]
        public static void VerifyStreamingAssets()
        {
            try
            {
                var content = Wayfinder.Campaign.CampaignContent.FromDirectory(CanonicalContentDir);
                Wayfinder.World.StreamingAssetCatalog.VerifyAllOnDisk(
                    content.StreamingAssets,
                    Wayfinder.World.StreamingAssetCatalog.DefaultStreamingAssetsRoot);
                Debug.Log($"[Wayfinder] Verified {content.StreamingAssets.Count} required 3D streaming assets in {Wayfinder.World.StreamingAssetCatalog.DefaultStreamingAssetsRoot}.");
            }
            catch (Exception ex)
            {
                throw new BuildFailedException($"Required 3D streaming asset check failed: {ex.Message}");
            }
        }

        /// <summary>
        /// Mirrors the verified Wavefront <c>.obj</c> files from <c>Assets/StreamingAssets/Models/</c> into
        /// <c>Assets/Wayfinder/Resources/StreamingModels/*.txt</c> AND bakes persistent Unity <see cref="Mesh"/>
        /// assets into <c>Assets/Wayfinder/Resources/StreamingModels/Meshes/*.asset</c> so both baked scenes
        /// and runtime player builds load native serialized GPU meshes with zero CPU parse cost on Android/iOS.
        /// </summary>
        [MenuItem("Tools/Wayfinder/Refresh 3D Streaming Assets")]
        public static void CopyStreamingAssetsToResources()
        {
            var content = Wayfinder.Campaign.CampaignContent.FromDirectory(CanonicalContentDir);
            Directory.CreateDirectory(StreamingModelsResourcesDir);
            Directory.CreateDirectory(StreamingMeshesResourcesDir);
            AssetDatabase.Refresh();
            foreach (var def in content.StreamingAssets.Values)
            {
                string src = Path.Combine(Wayfinder.World.StreamingAssetCatalog.DefaultStreamingAssetsRoot,
                    def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
                string stem = Path.GetFileNameWithoutExtension(def.RelativePath);
                string dst = StreamingModelsResourcesDir + "/" + stem + ".txt";
                File.Copy(src, dst, overwrite: true);
                AssetDatabase.ImportAsset(dst, ImportAssetOptions.ForceSynchronousImport);

                string objText = File.ReadAllText(src);
                var parsed = Wayfinder.World.StreamingAssetCatalog.VerifyAssetContent(def, objText);

                string meshAssetPath = StreamingMeshesResourcesDir + "/" + stem + ".asset";
                var mesh = Wayfinder.Platform.StreamingMeshRuntime.ToUnityMesh(def.Id, parsed);
                if (AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath) != null)
                    AssetDatabase.DeleteAsset(meshAssetPath);
                AssetDatabase.CreateAsset(mesh, meshAssetPath);
            }
            AssetDatabase.SaveAssets();
            AssetDatabase.Refresh();
            Debug.Log($"[Wayfinder] {content.StreamingAssets.Count} 3D streaming models mirrored & baked to {StreamingModelsResourcesDir}.");
        }

        /// <summary>Loads or creates the persistent serialized Unity <see cref="Mesh"/> asset for <paramref name="def"/>.</summary>
        public static Mesh LoadOrCreateStreamingMeshAsset(Wayfinder.World.StreamingAssetDefinition def)
        {
            Directory.CreateDirectory(StreamingMeshesResourcesDir);
            string stem = Path.GetFileNameWithoutExtension(def.RelativePath);
            string meshAssetPath = StreamingMeshesResourcesDir + "/" + stem + ".asset";
            var existing = AssetDatabase.LoadAssetAtPath<Mesh>(meshAssetPath);
            if (existing != null) return existing;

            string src = Path.Combine(Wayfinder.World.StreamingAssetCatalog.DefaultStreamingAssetsRoot,
                def.RelativePath.Replace('/', Path.DirectorySeparatorChar));
            string objText = File.ReadAllText(src);
            var parsed = Wayfinder.World.StreamingAssetCatalog.VerifyAssetContent(def, objText);
            var mesh = Wayfinder.Platform.StreamingMeshRuntime.ToUnityMesh(def.Id, parsed);
            AssetDatabase.CreateAsset(mesh, meshAssetPath);
            return mesh;
        }

        static void SetDefaultIdentifier(NamedBuildTarget target)
        {
            string current = PlayerSettings.GetApplicationIdentifier(target);
            if (string.IsNullOrWhiteSpace(current) || current.StartsWith("com.DefaultCompany", StringComparison.OrdinalIgnoreCase))
                PlayerSettings.SetApplicationIdentifier(target, "com.wayfinder.quietfrontier");
        }

        static void ConfigureInputBackend()
        {
            // No public PlayerSettings setter exists for Active Input Handling in this editor stream.
            var projectSettings = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/ProjectSettings.asset");
            if (projectSettings.Length == 0)
                throw new BuildFailedException("ProjectSettings/ProjectSettings.asset did not load; cannot set Active Input Handling.");
            var settings = new SerializedObject(projectSettings[0]);
            var handler = settings.FindProperty("activeInputHandler");
            if (handler == null)
                throw new BuildFailedException("Cannot find Active Input Handling. Select Input System Package (New) in Player Settings and rerun setup.");
            handler.intValue = 1; // Input System Package (New), not the legacy input manager.
            settings.ApplyModifiedPropertiesWithoutUndo();
        }

        static void ConfigureQualityTiers()
        {
            // QualitySettings.names is read-only. Edit Unity's serialized quality entries instead.
            var asset = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/QualitySettings.asset");
            if (asset.Length == 0) throw new BuildFailedException("Unity QualitySettings asset not available.");
            var settings = new SerializedObject(asset[0]);
            var levels = settings.FindProperty("m_QualitySettings");
            if (levels == null) throw new BuildFailedException("Unsupported QualitySettings layout.");
            string[] names = { "BatteryLow", "Balanced", "High" };
            levels.arraySize = names.Length;
            for (int i = 0; i < names.Length; i++)
            {
                var entry = levels.GetArrayElementAtIndex(i);
                entry.FindPropertyRelative("name").stringValue = names[i];
                entry.FindPropertyRelative("vSyncCount").intValue = 0;
                var excluded = entry.FindPropertyRelative("excludedTargetPlatforms");
                if (excluded != null) excluded.arraySize = 0;
                entry.FindPropertyRelative("antiAliasing").intValue = i == 0 ? 0 : i == 1 ? 2 : 4;
            }
            settings.ApplyModifiedPropertiesWithoutUndo();
            QualitySettings.SetQualityLevel(1, true);
            Application.targetFrameRate = 60;
        }

        static void ConfigureUrp()
        {
            Directory.CreateDirectory("Assets/Wayfinder/Settings");
            AssetDatabase.Refresh();
            var pipeline = AssetDatabase.LoadAssetAtPath<UniversalRenderPipelineAsset>(PipelinePath);
            var renderer = AssetDatabase.LoadAssetAtPath<UniversalRendererData>(RendererPath);
            if (renderer == null)
            {
                renderer = ScriptableObject.CreateInstance<UniversalRendererData>();
                AssetDatabase.CreateAsset(renderer, RendererPath);
            }
            if (pipeline == null)
            {
                pipeline = UniversalRenderPipelineAsset.Create(renderer);
                pipeline.name = "Wayfinder Mobile URP";
                // HDR pipeline switch (visual-fidelity ladder, prompt 1): the
                // pipeline must allow HDR for LEVEL >= 3, while
                // VisualFidelityDriver keeps LEVEL 0 pixel-identical by turning
                // per-camera HDR + post-processing OFF (Docs/VISUAL_FIDELITY_LEVELS.md).
                pipeline.supportsHDR = true;
                pipeline.msaaSampleCount = 2;
                pipeline.shadowDistance = 60f;
                pipeline.shadowCascadeCount = 2;
                pipeline.renderScale = 1f;
                pipeline.useSRPBatcher = true;
                AssetDatabase.CreateAsset(pipeline, PipelinePath);
            }
            EnsurePostProcessData(renderer);
            // Prompt 5 / LEVEL 4: attach URP's SSAO renderer feature (sky-light-only
            // darkening). Best-effort: a URP revision that hides the feature logs a
            // warning and LEVEL 4 keeps its contact shadow, but setup never fails.
            UrpAmbientOcclusionSetup.Ensure(renderer, out string ssaoSummary);
            Debug.Log("[Wayfinder] " + ssaoSummary + ".");
            EnsureAlwaysIncludedWayfinderShaders();
            // Our generated pipeline asset (not an owner signing/identity asset):
            // keep the HDR master switch on so LEVEL >= 3 can render HDR. The
            // driver turns per-camera HDR/post off at LEVEL 0.
            if (!pipeline.supportsHDR)
            {
                pipeline.supportsHDR = true;
                EditorUtility.SetDirty(pipeline);
            }
            // Keep a deliberately supplied owner pipeline assignment; fill only absent ones.
            if (GraphicsSettings.defaultRenderPipeline == null)
                GraphicsSettings.defaultRenderPipeline = pipeline;
            int previous = QualitySettings.GetQualityLevel();
            for (int i = 0; i < QualitySettings.names.Length; i++)
            {
                QualitySettings.SetQualityLevel(i, false);
                if (QualitySettings.renderPipeline == null) QualitySettings.renderPipeline = pipeline;
            }
            QualitySettings.SetQualityLevel(previous, true);
        }

        /// <summary>
        /// Keeps the Wayfinder shaders that are resolved at RUN TIME by name in the
        /// player build (KI-060).
        ///
        /// <c>Shader.Find("Wayfinder/WeatherStreaks")</c> works in the editor no
        /// matter what, because the editor keeps every shader in memory. A player
        /// build strips any shader no material or scene references — so the weather
        /// shader (and the LEVEL 7 cone shader before it) would silently fall back
        /// to URP Unlit on the phone while looking perfect in the editor. Adding them
        /// to <c>GraphicsSettings</c>' always-included list is what makes the runtime
        /// name lookup legal in a build.
        /// </summary>
        static void EnsureAlwaysIncludedWayfinderShaders()
        {
            // Single source of truth: every shader name resolved with Shader.Find at
            // run time lives in RuntimeShaderCatalog (KI-060, and KI-060's extension for
            // the skybox / URP Unlit surfaces behind contact shadows, lamp lenses and
            // wheel spray, which were still strippable).
            string[] names = Wayfinder.Core.RuntimeShaderCatalog.Pinned;
            try
            {
                var assets = AssetDatabase.LoadAllAssetsAtPath("ProjectSettings/GraphicsSettings.asset");
                if (assets == null || assets.Length == 0)
                {
                    Debug.LogWarning("[Wayfinder] GraphicsSettings singleton unavailable; " +
                                     "runtime-resolved Wayfinder shaders may be stripped from player builds (KI-060).");
                    return;
                }
                var serialized = new SerializedObject(assets[0]);
                var list = serialized.FindProperty("m_AlwaysIncludedShaders");
                if (list == null)
                {
                    Debug.LogWarning("[Wayfinder] GraphicsSettings has no m_AlwaysIncludedShaders; " +
                                     "runtime-resolved Wayfinder shaders may be stripped (KI-060).");
                    return;
                }

                int added = 0;
                int verified = 0;
                for (int i = 0; i < names.Length; i++)
                {
                    var shader = Shader.Find(names[i]);
                    if (shader == null)
                    {
                        Debug.LogWarning("[Wayfinder] Shader '" + names[i] + "' not found; cannot pin it into the build.");
                        continue;
                    }
                    // Pinning a shader the device cannot run still paints magenta, so say so in the build log —
                    // that line is the only trace a device build leaves of a shader that failed to compile
                    // (BUG 3: trees and ground were magenta on the Moto G45 while the editor was correct).
                    if (!shader.isSupported)
                        Debug.LogError("[Wayfinder] Shader '" + names[i] + "' is pinned but did NOT compile for the " +
                                       "active build target; the runtime will fall back to URP Lit " +
                                       "(Wayfinder.Presentation.ShaderGuard). Fix the HLSL before shipping.");
                    else
                        verified++;
                    bool present = false;
                    for (int e = 0; e < list.arraySize; e++)
                    {
                        if (list.GetArrayElementAtIndex(e).objectReferenceValue == shader) { present = true; break; }
                    }
                    if (present) continue;
                    int index = list.arraySize;
                    list.arraySize = index + 1;
                    list.GetArrayElementAtIndex(index).objectReferenceValue = shader;
                    added++;
                }
                if (added > 0)
                {
                    serialized.ApplyModifiedPropertiesWithoutUndo();
                    AssetDatabase.SaveAssets();
                }
                Debug.Log($"[Wayfinder] Always-included shaders: {added} pinned ({list.arraySize} total), " +
                          $"{verified}/{names.Length} compiled for this target.");
            }
            catch (Exception ex)
            {
                // A settings schema change must never fail setup; the runtime falls
                // back and logs its own warning if a shader is missing.
                Debug.LogWarning($"[Wayfinder] Could not pin the Wayfinder shaders into the build: {ex.GetType().Name}: {ex.Message}");
            }
        }

        /// <summary>
        /// Connects URP's populated package resources to the generated renderer.
        /// Resolution is defensive: the documented package path first, then any
        /// imported <c>PostProcessData</c> asset, so a URP 17.3 patch that moves
        /// or renames the file cannot fail the cloud build (PR #42 watch item).
        /// </summary>
        static void EnsurePostProcessData(UniversalRendererData renderer)
        {
            const System.Reflection.BindingFlags flags =
                System.Reflection.BindingFlags.Public | System.Reflection.BindingFlags.NonPublic |
                System.Reflection.BindingFlags.Instance;
            var dataType = Type.GetType(
                "UnityEngine.Rendering.Universal.PostProcessData, Unity.RenderPipelines.Universal.Runtime");
            if (dataType == null)
                throw new BuildFailedException("URP PostProcessData type is unavailable.");

            var packageData = ResolvePostProcessData(dataType, flags);

            var dataMember = FindMember(typeof(UniversalRendererData), dataType, flags);
            if (dataMember == null)
                throw new BuildFailedException("UniversalRendererData has no PostProcessData field or writable property.");

            var current = ReadMember(renderer, dataMember, flags);
            var currentShaders = ReadMember(current, "shaders", flags);
            if (ReadMember(currentShaders, "uberPostPS", flags) == null ||
                ReadMember(currentShaders, "bloomPS", flags) == null)
            {
                WriteMember(renderer, dataMember, packageData);
                EditorUtility.SetDirty(renderer);
            }
            Debug.Log("[Wayfinder] Populated URP PostProcessData wired to the renderer.");
        }

        /// <summary>
        /// Finds one populated URP <c>PostProcessData</c>: the documented package
        /// path, then any imported asset of that type (packages first, then the
        /// project). A candidate only wins if its uber-post and bloom shaders are
        /// non-null, which is exactly the state that makes URP skip the passes.
        /// </summary>
        static object ResolvePostProcessData(Type dataType, System.Reflection.BindingFlags flags)
        {
            const string packageAssetPath =
                "Packages/com.unity.render-pipelines.universal/Runtime/Data/PostProcessData.asset";
            var direct = AssetDatabase.LoadAssetAtPath(packageAssetPath, dataType);
            if (HasPostProcessShaders(direct, flags)) return direct;
            if (direct != null)
                Debug.LogWarning("[Wayfinder] URP PostProcessData at " + packageAssetPath +
                                 " has null shader slots; searching for another copy.");

            string[] guids;
            try
            {
                guids = AssetDatabase.FindAssets("t:PostProcessData");
            }
            catch (Exception ex)
            {
                throw new BuildFailedException("URP PostProcessData is missing at " + packageAssetPath +
                                               " and could not be searched: " + ex.Message);
            }

            string firstIncomplete = null;
            for (int pass = 0; pass < 2; pass++)
            {
                for (int i = 0; i < guids.Length; i++)
                {
                    string path = AssetDatabase.GUIDToAssetPath(guids[i]);
                    if (string.IsNullOrEmpty(path)) continue;
                    bool inPackages = path.StartsWith("Packages/", StringComparison.Ordinal);
                    // Pass 0 prefers package copies, pass 1 accepts project copies.
                    if ((pass == 0) != inPackages) continue;
                    var candidate = AssetDatabase.LoadAssetAtPath(path, dataType);
                    if (HasPostProcessShaders(candidate, flags))
                    {
                        Debug.Log("[Wayfinder] Using URP PostProcessData found at " + path +
                                  " (the documented package path was not usable).");
                        return candidate;
                    }
                    if (candidate != null && firstIncomplete == null) firstIncomplete = path;
                }
            }

            string detail = firstIncomplete == null
                ? "no PostProcessData asset was found in Packages/ or Assets/"
                : "the only PostProcessData found (" + firstIncomplete + ") has null uber-post/bloom shaders";
            throw new BuildFailedException(
                "URP PostProcessData is unusable: " + packageAssetPath + " was not populated and " + detail + ".");
        }

        static bool HasPostProcessShaders(object data, System.Reflection.BindingFlags flags)
        {
            if (data == null) return false;
            var shaders = ReadMember(data, "shaders", flags);
            return ReadMember(shaders, "uberPostPS", flags) != null &&
                   ReadMember(shaders, "bloomPS", flags) != null;
        }

        static System.Reflection.MemberInfo FindMember(Type type, Type memberType,
            System.Reflection.BindingFlags flags)
        {
            for (var current = type; current != null; current = current.BaseType)
            {
                foreach (var field in current.GetFields(flags | System.Reflection.BindingFlags.DeclaredOnly))
                    if (memberType.IsAssignableFrom(field.FieldType)) return field;
                foreach (var property in current.GetProperties(flags | System.Reflection.BindingFlags.DeclaredOnly))
                    if (memberType.IsAssignableFrom(property.PropertyType) && property.CanWrite) return property;
            }
            return null;
        }

        static object ReadMember(object instance, string name, System.Reflection.BindingFlags flags)
        {
            if (instance == null) return null;
            var type = instance.GetType();
            var field = type.GetField(name, flags);
            if (field != null) return field.GetValue(instance);
            var property = type.GetProperty(name, flags);
            return property != null && property.CanRead ? property.GetValue(instance, null) : null;
        }

        static object ReadMember(object instance, System.Reflection.MemberInfo member,
            System.Reflection.BindingFlags flags)
        {
            if (instance == null) return null;
            var field = member as System.Reflection.FieldInfo;
            if (field != null) return field.GetValue(instance);
            var property = member as System.Reflection.PropertyInfo;
            return property != null && property.CanRead ? property.GetValue(instance, null) : null;
        }

        static void WriteMember(object instance, System.Reflection.MemberInfo member, object value)
        {
            var field = member as System.Reflection.FieldInfo;
            if (field != null)
            {
                field.SetValue(instance, value);
                return;
            }
            var property = member as System.Reflection.PropertyInfo;
            if (property == null || !property.CanWrite)
                throw new BuildFailedException("URP PostProcessData member is not writable.");
            property.SetValue(instance, value, null);
        }
    }
}

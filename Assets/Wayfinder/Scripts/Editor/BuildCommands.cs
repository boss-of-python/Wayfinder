using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.Build;
using UnityEditor.Build.Reporting;
using UnityEngine;
using Wayfinder.Presentation;

namespace Wayfinder.Editor
{
    /// <summary>Local build entry points. No publication or stored signing secrets.</summary>
    public static class BuildCommands
    {
        public const string AndroidDevPath = "Builds/Android/Wayfinder-dev.apk";
        public const string AndroidReleasePath = "Builds/Android/Wayfinder.aab";

        // Phase H4: the desktop artifact. One folder, unzipped and double-clicked on the i5 laptop: the .exe
        // plus its _Data folder, UnityPlayer.dll and MonoBleedingEdge/.
        public const string WindowsDesktopDir = "Builds/Windows";
        public const string WindowsDesktopPath = "Builds/Windows/Wayfinder.exe";
        public const string WindowsDesktopArtifact = "Wayfinder-Windows-x64-EXE";

        static string[] GetScenes()
        {
            var scenes = EditorBuildSettings.scenes.Where(s => s.enabled).Select(s => s.path).ToArray();
            if (scenes.Length == 0 || scenes.Any(s => !File.Exists(s)))
                throw new BuildFailedException("Missing build scenes. Run Tools → Wayfinder → Setup Project first.");
            if (Path.GetFileNameWithoutExtension(scenes[0]) != "Bootstrap")
                throw new BuildFailedException("Bootstrap must be the first enabled build scene.");
            if (!File.Exists(ProjectSetup.ControlsOutputPath))
                throw new BuildFailedException("Generated input resource missing. Run Setup Project.");
            ProjectSetup.VerifyStreamingAssets();
            EnsureBakedStreamingAssetsPresent();
            return scenes;
        }

        static void EnsureBakedStreamingAssetsPresent()
        {
            var content = Wayfinder.Campaign.CampaignContent.FromDirectory(ProjectSetup.CanonicalContentDir);
            bool missingAny = false;
            foreach (var def in content.StreamingAssets.Values)
            {
                string stem = Path.GetFileNameWithoutExtension(def.RelativePath);
                string txtPath = ProjectSetup.StreamingModelsResourcesDir + "/" + stem + ".txt";
                string meshPath = ProjectSetup.StreamingMeshesResourcesDir + "/" + stem + ".asset";
                if (!File.Exists(txtPath) || !File.Exists(meshPath))
                {
                    missingAny = true;
                    break;
                }
            }
            if (missingAny)
            {
                Debug.Log("[Wayfinder] Rebuilding missing Resources/StreamingModels assets prior to player build...");
                ProjectSetup.CopyStreamingAssetsToResources();
            }
        }

        // The four entry points below are what CI invokes with -executeMethod. EditorFailureLog
        // records the cause in Logs/wayfinder-editor-failure.log before rethrowing, because the
        // editor log itself only exists on the build container's stdout (D-035).
        [MenuItem("Tools/Wayfinder/Build/Android Development")]
        public static void BuildAndroidDev() =>
            EditorFailureLog.Run("Wayfinder.Editor.BuildCommands.BuildAndroidDev", () => BuildAndroid(true));

        [MenuItem("Tools/Wayfinder/Build/Android Release AAB")]
        public static void BuildAndroidRelease() =>
            EditorFailureLog.Run("Wayfinder.Editor.BuildCommands.BuildAndroidRelease", () => BuildAndroid(false));

        static void BuildAndroid(bool development)
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Android, BuildTarget.Android))
                throw new BuildFailedException("Install Android Build Support, SDK/NDK and OpenJDK in Unity Hub.");
            var scenes = GetScenes();
            Directory.CreateDirectory("Builds/Android");
            Directory.CreateDirectory("Logs");
            bool previousBundle = EditorUserBuildSettings.buildAppBundle;
            bool previousCustomKey = PlayerSettings.Android.useCustomKeystore;
            string previousStore = PlayerSettings.Android.keystoreName;
            string previousAlias = PlayerSettings.Android.keyaliasName;
            string previousStorePass = PlayerSettings.Android.keystorePass;
            string previousAliasPass = PlayerSettings.Android.keyaliasPass;
            try
            {
                EditorUserBuildSettings.buildAppBundle = !development;
                PlayerSettings.SetScriptingBackend(UnityEditor.Build.NamedBuildTarget.Android, ScriptingImplementation.IL2CPP);
                PlayerSettings.Android.targetArchitectures = AndroidArchitecture.ARM64;
                if (development)
                    PlayerSettings.Android.useCustomKeystore = false;
                else
                    ConfigureReleaseSigning();

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = development ? AndroidDevPath : AndroidReleasePath,
                    target = BuildTarget.Android,
                    targetGroup = BuildTargetGroup.Android,
                    options = development ? BuildOptions.Development : BuildOptions.None
                };
                LogReport("Android", BuildPipeline.BuildPlayer(options));
            }
            finally
            {
                EditorUserBuildSettings.buildAppBundle = previousBundle;
                PlayerSettings.Android.useCustomKeystore = previousCustomKey;
                PlayerSettings.Android.keystoreName = previousStore;
                PlayerSettings.Android.keyaliasName = previousAlias;
                PlayerSettings.Android.keystorePass = previousStorePass;
                PlayerSettings.Android.keyaliasPass = previousAliasPass;
            }
        }

        static void ConfigureReleaseSigning()
        {
            string[] keys = { "WAYFINDER_KEYSTORE_PATH", "WAYFINDER_KEYSTORE_PASS", "WAYFINDER_KEY_ALIAS", "WAYFINDER_KEY_ALIAS_PASS" };
            var values = keys.Select(Environment.GetEnvironmentVariable).ToArray();
            int provided = values.Count(v => !string.IsNullOrEmpty(v));
            if (provided > 0 && provided != keys.Length)
                throw new BuildFailedException("Provide all four WAYFINDER signing environment variables, or none and use Publishing Settings.");
            if (provided == keys.Length)
            {
                PlayerSettings.Android.useCustomKeystore = true;
                PlayerSettings.Android.keystoreName = Path.GetFullPath(values[0]);
                PlayerSettings.Android.keystorePass = values[1];
                PlayerSettings.Android.keyaliasName = values[2];
                PlayerSettings.Android.keyaliasPass = values[3];
            }
            if (!PlayerSettings.Android.useCustomKeystore ||
                !File.Exists(PlayerSettings.Android.keystoreName) ||
                string.IsNullOrWhiteSpace(PlayerSettings.Android.keyaliasName) ||
                string.IsNullOrEmpty(PlayerSettings.Android.keystorePass) ||
                string.IsNullOrEmpty(PlayerSettings.Android.keyaliasPass))
                throw new BuildFailedException("Release requires a private upload keystore and passwords. Configure Publishing Settings or signing environment variables. Never commit them.");
            string id = PlayerSettings.GetApplicationIdentifier(UnityEditor.Build.NamedBuildTarget.Android);
            if (string.IsNullOrWhiteSpace(id) || id.StartsWith("com.DefaultCompany", StringComparison.OrdinalIgnoreCase))
                throw new BuildFailedException("Set your permanent Android application identifier before a release build.");
            Debug.LogWarning("[Wayfinder] Verify target API, native 16 KB compatibility, permanent app ID and version code against current Play requirements. A successful AAB build is not release approval.");
        }

        /// <summary>
        /// Phase H4: the Windows x64 desktop build — the Desktop Ultra half of the platform split.
        ///
        /// <para>
        /// It is built from the Linux CI runner with the Mono scripting backend on purpose: Mono2x needs no
        /// Windows MSVC toolchain, so a <c>ubuntu-24.04</c> GameCI job can produce a real, runnable
        /// <c>Wayfinder.exe</c> without a Windows host. IL2CPP for Windows would require the MSVC cross toolchain
        /// and would turn a 25-minute build into an hour, for no gameplay difference.
        /// </para>
        /// <para>
        /// <see cref="PlatformRealismProfile.DesktopUltraDefine"/> is added to the Standalone defines for the
        /// duration of the build and restored in a <c>finally</c>, so the define can never leak into an editor
        /// session or a later Android build. The target itself is <c>StandaloneWindows64</c>, whose player
        /// already compiles under <c>UNITY_STANDALONE_WIN</c>, so the define is belt-and-braces for an editor
        /// that has no Standalone target active while the scenes are generated.
        /// </para>
        /// </summary>
        [MenuItem("Tools/Wayfinder/Build/Windows Desktop (x64)")]
        public static void BuildWindowsDesktop() =>
            EditorFailureLog.Run("Wayfinder.Editor.BuildCommands.BuildWindowsDesktop", BuildWindowsDesktopInternal);

        static void BuildWindowsDesktopInternal()
        {
            if (!BuildPipeline.IsBuildTargetSupported(BuildTargetGroup.Standalone, BuildTarget.StandaloneWindows64))
                throw new BuildFailedException(
                    "Install Windows Build Support (Mono) in Unity Hub to build the desktop artifact.");

            var scenes = GetScenes();
            Directory.CreateDirectory(WindowsDesktopDir);
            Directory.CreateDirectory("Logs");

            // Unity returns and accepts ONE semicolon-separated string here (the hand-written stub claimed
            // string[]; a real editor run is what corrected it — see KI-076).
            string previousDefines = PlayerSettings.GetScriptingDefineSymbols(NamedBuildTarget.Standalone);
            try
            {
                var defines = new List<string>((previousDefines ?? string.Empty)
                    .Split(new[] { ';' }, StringSplitOptions.RemoveEmptyEntries));
                if (!defines.Contains(PlatformRealismProfile.DesktopUltraDefine))
                    defines.Add(PlatformRealismProfile.DesktopUltraDefine);
                PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone, string.Join(";", defines));

                // Mono, not IL2CPP: see the summary above. This is the difference between a green CI build and a
                // three-hour toolchain install on a Linux runner.
                PlayerSettings.SetScriptingBackend(NamedBuildTarget.Standalone, ScriptingImplementation.Mono2x);

                var options = new BuildPlayerOptions
                {
                    scenes = scenes,
                    locationPathName = WindowsDesktopPath,
                    target = BuildTarget.StandaloneWindows64,
                    targetGroup = BuildTargetGroup.Standalone,
                    options = BuildOptions.None
                };
                Debug.Log("[Wayfinder] Building the Desktop Ultra artifact for " + PlatformRealismProfile.Budget +
                          " (ground maps " + PbrMaterialBuilder.GroundPixelsForThisBuild + " px).");
                LogReport("Windows x64", BuildPipeline.BuildPlayer(options));
            }
            finally
            {
                // Always put the defines back, even on a failed build: the Android job shares this project.
                PlayerSettings.SetScriptingDefineSymbols(NamedBuildTarget.Standalone,
                    previousDefines ?? string.Empty);
            }
        }

        [MenuItem("Tools/Wayfinder/Build/iOS Development")]
        public static void BuildIOSDev() =>
            EditorFailureLog.Run("Wayfinder.Editor.BuildCommands.BuildIOSDev", () => BuildIOS(true));

        [MenuItem("Tools/Wayfinder/Build/iOS Release")]
        public static void BuildIOSRelease() =>
            EditorFailureLog.Run("Wayfinder.Editor.BuildCommands.BuildIOSRelease", () => BuildIOS(false));

        static void BuildIOS(bool development)
        {
            Directory.CreateDirectory("Builds/iOS");
            Directory.CreateDirectory("Logs");
            LogReport("iOS", BuildPipeline.BuildPlayer(new BuildPlayerOptions
            {
                scenes = GetScenes(), locationPathName = "Builds/iOS", target = BuildTarget.iOS,
                targetGroup = BuildTargetGroup.iOS,
                options = development ? BuildOptions.Development : BuildOptions.None
            }));
        }

        static void LogReport(string platform, BuildReport report)
        {
            string line = $"[{DateTime.UtcNow:yyyy-MM-dd HH:mm:ss}Z] {platform}: {report.summary.result}, " +
                          $"size={report.summary.totalSize}, errors={report.summary.totalErrors}, warnings={report.summary.totalWarnings}\n";
            File.AppendAllText("Logs/build_report.txt", line);
            if (report.summary.result != BuildResult.Succeeded)
                throw new BuildFailedException($"{platform} build failed: {report.summary.result}. See Logs/build_report.txt.");
            Debug.Log($"[Wayfinder] {platform} build succeeded → {report.summary.outputPath}");
            // Satisfy game-ci/cli's UnityBuildValidation.validateBuild(stdout), which expects
            // StdOutReporter's Build results table and/or "Build succeeded!" on container stdout.
            string eol = Environment.NewLine;
            Console.WriteLine(
                $"{eol}###########################{eol}" +
                $"#      Build results      #{eol}" +
                $"###########################{eol}{eol}" +
                $"Duration: {report.summary.totalTime}{eol}" +
                $"Warnings: {report.summary.totalWarnings}{eol}" +
                $"Errors: {report.summary.totalErrors}{eol}" +
                $"Size: {report.summary.totalSize} bytes{eol}");
            Console.WriteLine("Build succeeded!");
        }
    }
}

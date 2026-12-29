using System;
using System.Collections.Generic;
using System.Globalization;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using Wayfinder.Presentation;

namespace Wayfinder.Editor
{
    /// <summary>
    /// Prompt 1/10 screenshot tooling for the LEVEL ladder: opens the
    /// PhysicsTestGround capture scene, freezes the current moment (nothing
    /// is moved — the gameplay fingerprint is taken before and after every
    /// frame and must match), renders it at two LEVELs to PNG + a JSON
    /// manifest, then restores the driver's previous LEVEL. Run the pair
    /// through <c>python3 Tools/Build/compare_screenshots.py</c> afterwards.
    ///
    /// Run <c>Tools → Wayfinder → Setup Project</c> first so scenes exist.
    /// Best run in Play mode (post-processing/volume evaluation is a player
    /// loop step); in Edit mode the base frame still renders. This file is
    /// type-checked headlessly but has never run in a real editor (KI-050).
    /// </summary>
    public static class VisualCaptureCommands
    {
        public const string CaptureScenePath = SceneBuilder.ScenesDir + "/PhysicsTestGround.unity";
        public const string VerticalSliceScenePath = SceneBuilder.ScenesDir + "/VerticalSlice.unity";
        public const string WorldShellScenePath = SceneBuilder.ScenesDir + "/WorldShell.unity";
        public const string DefaultOutputDir = "Docs/evidence/visual-captures";
        public const string MomentId = "physics-ground";
        public const string VerticalSliceMomentId = "vertical-slice";
        public const string WorldShellMomentId = "world-shell";
        public const int CaptureWidth = 1280;
        public const int CaptureHeight = 720;

        [MenuItem("Tools/Wayfinder/Capture/LEVEL 0 vs LEVEL 1")]
        public static void Capture0vs1() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.Capture0vs1",
            () => CapturePair(0, 1, MomentId, DefaultOutputDir));

        [MenuItem("Tools/Wayfinder/Capture/LEVEL 0 vs LEVEL 3")]
        public static void Capture0vs3() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.Capture0vs3",
            () => CapturePair(0, 3, MomentId, DefaultOutputDir));

        [MenuItem("Tools/Wayfinder/Capture/LEVEL 0 vs LEVEL 6")]
        public static void Capture0vs6() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.Capture0vs6",
            () => CapturePair(0, 6, MomentId, DefaultOutputDir));

        [MenuItem("Tools/Wayfinder/Capture/LEVEL 0 vs LEVEL 9")]
        public static void Capture0vs9() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.Capture0vs9",
            () => CapturePair(0, 9, MomentId, DefaultOutputDir));

        [MenuItem("Tools/Wayfinder/Capture/VerticalSlice LEVEL 0 vs LEVEL 9")]
        public static void CaptureVerticalSlice0vs9() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureVerticalSlice0vs9",
            () => CaptureScenePair(VerticalSliceScenePath, VerticalSliceMomentId, 0, 9));

        [MenuItem("Tools/Wayfinder/Capture/VerticalSlice LEVEL 0 vs LEVEL 1")]
        public static void CaptureVerticalSlice0vs1() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureVerticalSlice0vs1",
            () => CaptureScenePair(VerticalSliceScenePath, VerticalSliceMomentId, 0, 1));

        [MenuItem("Tools/Wayfinder/Capture/WorldShell LEVEL 0 vs LEVEL 9")]
        public static void CaptureWorldShell0vs9() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureWorldShell0vs9",
            () => CaptureScenePair(WorldShellScenePath, WorldShellMomentId, 0, 9));

        [MenuItem("Tools/Wayfinder/Capture/WorldShell LEVEL 0 vs LEVEL 1")]
        public static void CaptureWorldShell0vs1() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureWorldShell0vs1",
            () => CaptureScenePair(WorldShellScenePath, WorldShellMomentId, 0, 1));

        [MenuItem("Tools/Wayfinder/Capture/LEVEL 4 ambient-occlusion only (B&W)")]
        public static void CaptureAmbientOcclusionOnly() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureAmbientOcclusionOnly",
            () =>
            {
                var driver = EnsureDriver();
                int restore = driver.RequestedLevel;
                try
                {
                    CaptureOne(driver, 4, MomentId + "-ao", DefaultOutputDir, aoDebug: true);
                }
                finally
                {
                    // Put the sun/grade back exactly as the previous level had them.
                    driver.SetLevel(restore);
                }
            });

        [MenuItem("Tools/Wayfinder/Capture/Current LEVEL")]
        public static void CaptureCurrent() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureCurrent",
            () =>
            {
                var driver = EnsureDriver();
                int level = driver.RequestedLevel;
                CaptureOne(driver, level, MomentId, DefaultOutputDir);
            });

        /// <summary>Batchmode entry: <c>-executeMethod Wayfinder.Editor.VisualCaptureCommands.CaptureComparisonBatch</c>
        /// (needs a graphics device; do not pass -nographics). Optional flags:
        /// <c>-wayfinderCaptureScene VerticalSlice|WorldShell|PhysicsTestGround</c>,
        /// <c>-wayfinderCaptureLevels 0,9</c>, <c>-wayfinderCaptureOut Docs/evidence/visual-captures</c>.</summary>
        public static void CaptureComparisonBatch() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureComparisonBatch",
            () => RunBatchFromCommandLine());

        /// <summary>Parses the batchmode arguments into one scene pair capture.
        /// Exposed for the CI wrapper and for Editor tests.</summary>
        public static List<VisualCaptureManifest> RunBatchFromCommandLine(string[] arguments = null)
        {
            var args = arguments ?? Environment.GetCommandLineArgs();
            string scene = ReadArgument(args, "-wayfinderCaptureScene") ?? "PhysicsTestGround";
            string levels = ReadArgument(args, "-wayfinderCaptureLevels") ?? "0,9";
            string outputDir = ReadArgument(args, "-wayfinderCaptureOut") ?? DefaultOutputDir;

            string scenePath;
            string momentId;
            switch (scene.ToLowerInvariant())
            {
                case "verticalslice":
                case "vertical-slice":
                    scenePath = VerticalSliceScenePath;
                    momentId = VerticalSliceMomentId;
                    break;
                case "worldshell":
                case "world-shell":
                    scenePath = WorldShellScenePath;
                    momentId = WorldShellMomentId;
                    break;
                case "physicstestground":
                case "physics-ground":
                case "physics":
                    scenePath = CaptureScenePath;
                    momentId = MomentId;
                    break;
                default:
                    throw new ArgumentException("Unknown capture scene '" + scene +
                                                "'. Use PhysicsTestGround, VerticalSlice or WorldShell.");
            }

            int[] parsed = ParseLevels(levels);
            Debug.Log("[Wayfinder] Capture batch: scene " + scene + ", levels " + parsed[0] + " vs " + parsed[1] +
                      ", output " + outputDir);
            return CaptureScenePair(scenePath, momentId, parsed[0], parsed[1], outputDir);
        }

        /// <summary>Splits "0,9" (or "0:9") into exactly two levels, clamped to 0–9.</summary>
        public static int[] ParseLevels(string text)
        {
            if (string.IsNullOrWhiteSpace(text))
                throw new ArgumentException("Level list is empty; pass e.g. 0,9.", nameof(text));
            var parts = text.Split(new[] { ',', ':', ' ' }, StringSplitOptions.RemoveEmptyEntries);
            if (parts.Length != 2)
                throw new ArgumentException("Level list must name exactly two levels (e.g. 0,9), got '" + text + "'.",
                    nameof(text));
            var levels = new int[2];
            for (int i = 0; i < 2; i++)
            {
                if (!int.TryParse(parts[i], NumberStyles.Integer, CultureInfo.InvariantCulture, out int level))
                    throw new ArgumentException("'" + parts[i] + "' is not a LEVEL number.", nameof(text));
                if (level < 0 || level > 9)
                    throw new ArgumentOutOfRangeException(nameof(text), level, "LEVEL must be 0–9.");
                levels[i] = level;
            }
            return levels;
        }

        static string ReadArgument(string[] args, string flag)
        {
            for (int i = 0; i < args.Length - 1; i++)
                if (string.Equals(args[i], flag, StringComparison.OrdinalIgnoreCase))
                    return args[i + 1];
            return null;
        }

        static VisualFidelityDriver EnsureDriver() => EnsureDriver(CaptureScenePath, "PhysicsTestGround");

        static VisualFidelityDriver EnsureDriver(string scenePath, string sceneName)
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!string.Equals(scene.name, sceneName, StringComparison.Ordinal))
            {
                if (!File.Exists(scenePath))
                    throw new InvalidOperationException(
                        "Capture scene missing: " + scenePath +
                        " — run Tools > Wayfinder > Setup Project first.");
                EditorSceneManager.OpenScene(scenePath);
            }

            var driver = UnityEngine.Object.FindFirstObjectByType<VisualFidelityDriver>();
            if (driver != null) return driver;

            var cam = Camera.main;
            if (cam == null)
                throw new InvalidOperationException("No Main Camera in the capture scene.");
            Debug.LogWarning("[Wayfinder] Capture scene has no VisualFidelityDriver; adding one to the camera in memory (scene is not saved).");
            driver = cam.gameObject.AddComponent<VisualFidelityDriver>();
            driver.listenForDigitKeys = false;
            return driver;
        }

        /// <summary>Captures a LEVEL pair in an explicit scene (PhysicsTestGround,
        /// VerticalSlice or WorldShell) so the real New/Continue gameplay scene can
        /// be compared, not just the desktop proving ground (ISS-012).</summary>
        public static List<VisualCaptureManifest> CaptureScenePair(string scenePath, string momentId,
            int levelA, int levelB, string outputDir = DefaultOutputDir)
        {
            string sceneName = Path.GetFileNameWithoutExtension(scenePath);
            var driver = EnsureDriver(scenePath, sceneName);
            return CapturePair(levelA, levelB, momentId, outputDir, driver);
        }

        public static List<VisualCaptureManifest> CapturePair(int levelA, int levelB, string momentId, string outputDir)
            => CapturePair(levelA, levelB, momentId, outputDir, EnsureDriver());

        static List<VisualCaptureManifest> CapturePair(int levelA, int levelB, string momentId,
            string outputDir, VisualFidelityDriver driver)
        {
            int previousRequested = driver.requestedLevel;
            bool previousOverride = driver.useTierOverride;
            var previousTier = driver.visualTier;
            bool previousFreeze = driver.freezeWeatherForCapture;
            float previousTimeScale = Time.timeScale;
            float previousCaptureDelta = Time.captureDeltaTime;
            int previousCaptureFramerate = Time.captureFramerate;

            // Captures are the desktop reference: force High so LEVEL 8/9 are reachable.
            driver.useTierOverride = true;
            driver.visualTier = VisualFidelityTier.High;
            driver.freezeWeatherForCapture = true;
            Time.timeScale = 0f;
            Time.captureDeltaTime = 1f / 60f;
            Time.captureFramerate = 60;

            try
            {
                Directory.CreateDirectory(outputDir);
                var manifests = new List<VisualCaptureManifest>
                {
                    CaptureOne(driver, levelA, momentId, outputDir),
                    CaptureOne(driver, levelB, momentId, outputDir),
                };
                var errors = VisualCaptureManifests.ValidatePair(manifests[0], manifests[1]);
                if (errors.Count > 0)
                    Debug.LogWarning("[Wayfinder] INVALID CAPTURE PAIR: " + string.Join("; ", errors));
                else
                    Debug.Log("[Wayfinder] Capture pair written to " + outputDir +
                              ". Compare them: python3 Tools/Build/compare_screenshots.py " +
                              Path.Combine(outputDir, manifests[0].PngPath) + " " +
                              Path.Combine(outputDir, manifests[1].PngPath));
                return manifests;
            }
            finally
            {
                driver.useTierOverride = previousOverride;
                driver.visualTier = previousTier;
                driver.freezeWeatherForCapture = previousFreeze;
                Time.timeScale = previousTimeScale;
                Time.captureDeltaTime = previousCaptureDelta;
                Time.captureFramerate = previousCaptureFramerate;
                driver.SetLevel(previousRequested);
            }
        }

        static VisualCaptureManifest CaptureOne(VisualFidelityDriver driver, int level, string momentId,
            string outputDir, bool aoDebug = false)
        {
            driver.SetLevel(level);
            if (aoDebug)
            {
                // Prompt 5 verification: grey, sun-suppressed frame so only the AO
                // pass darkens anything (KI-055).
                AmbientOcclusionSettings.ApplyDebugGradeGlobals(out float sunScale, out float saturation, out float bloom);
                driver.ApplyDebugGrade(sunScale, saturation, bloom);
            }
            string fingerprintBefore = driver.GameplayFingerprint();

            var cam = driver.Camera != null ? driver.Camera : Camera.main;
            if (cam == null) throw new InvalidOperationException("No camera available for capture.");

            var previousTarget = cam.targetTexture;
            var previousActive = RenderTexture.active;
            var texture = new Texture2D(CaptureWidth, CaptureHeight, TextureFormat.RGBA32, false);
            var renderTexture = new RenderTexture(CaptureWidth, CaptureHeight, 24,
                RenderTextureFormat.ARGB32, RenderTextureReadWrite.sRGB)
            {
                antiAliasing = 2,
                useMipMap = false,
                autoGenerateMips = false,
            };
            try
            {
                EditorApplication.QueuePlayerLoopUpdate();
                cam.targetTexture = renderTexture;
                foreach (var scatter in UnityEngine.Object.FindObjectsByType<InstancedScatterView>(FindObjectsSortMode.None))
                    scatter.RenderImmediate(cam);
                foreach (var forest in UnityEngine.Object.FindObjectsByType<ForestSceneryView>(FindObjectsSortMode.None))
                    forest.RenderImmediate(cam);
                foreach (var cones in UnityEngine.Object.FindObjectsByType<VolumetricConeView>(FindObjectsSortMode.None))
                    cones.RenderImmediate(cam);
                driver.RenderImmediate(cam);
                cam.Render();
                RenderTexture.active = renderTexture;
                texture.ReadPixels(new Rect(0, 0, CaptureWidth, CaptureHeight), 0, 0);
                texture.Apply();
            }
            finally
            {
                cam.targetTexture = previousTarget;
                RenderTexture.active = previousActive;
            }

            string fingerprintAfter = driver.GameplayFingerprint();
            if (!string.Equals(fingerprintBefore, fingerprintAfter, StringComparison.Ordinal))
            {
                UnityEngine.Object.DestroyImmediate(texture);
                renderTexture.Release();
                UnityEngine.Object.DestroyImmediate(renderTexture);
                throw new InvalidOperationException(
                    "Gameplay changed during capture at LEVEL " + level +
                    " (" + fingerprintBefore + " -> " + fingerprintAfter + "). Nothing was written.");
            }

            byte[] png = texture.EncodeToPNG();
            UnityEngine.Object.DestroyImmediate(texture);
            renderTexture.Release();
            UnityEngine.Object.DestroyImmediate(renderTexture);

            string fileName = momentId + "-level" + level + ".png";
            string pngPath = Path.Combine(outputDir, fileName);
            File.WriteAllBytes(pngPath, png);

            string manifestJson = string.Format(CultureInfo.InvariantCulture,
                "{{\"momentId\":\"{0}\",\"level\":{1},\"seed\":{2},\"gameplayFingerprint\":\"{3}\"," +
                "\"pngPath\":\"{4}\",\"width\":{5},\"height\":{6},\"capturedUtc\":\"{7}\",\"driver\":\"{8}\"}}",
                EscapeJson(momentId), level, (ulong)VisualFidelity.CanonicalVisualSeed,
                fingerprintBefore, EscapeJson(fileName),
                CaptureWidth, CaptureHeight,
                DateTime.UtcNow.ToString("O", CultureInfo.InvariantCulture),
                EscapeJson(driver.StatusLine()));
            File.WriteAllText(Path.Combine(outputDir, momentId + "-level" + level + ".json"), manifestJson);

            Debug.Log("[Wayfinder] Captured " + pngPath + " — " + driver.StatusLine());
            return new VisualCaptureManifest(momentId, level,
                (ulong)VisualFidelity.CanonicalVisualSeed, fingerprintBefore, fileName);
        }

        static string EscapeJson(string text)
        {
            if (string.IsNullOrEmpty(text)) return string.Empty;
            return text.Replace("\\", "\\\\").Replace("\"", "\\\"");
        }
    }
}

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
        public const string DefaultOutputDir = "Docs/evidence/visual-captures";
        public const string MomentId = "physics-ground";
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
        /// (needs a graphics device; do not pass -nographics).</summary>
        public static void CaptureComparisonBatch() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualCaptureCommands.CaptureComparisonBatch",
            () => CapturePair(0, 9, MomentId, DefaultOutputDir));

        static VisualFidelityDriver EnsureDriver()
        {
            var scene = EditorSceneManager.GetActiveScene();
            if (!string.Equals(scene.name, "PhysicsTestGround", StringComparison.Ordinal))
            {
                if (!File.Exists(CaptureScenePath))
                    throw new InvalidOperationException(
                        "Capture scene missing: " + CaptureScenePath +
                        " — run Tools > Wayfinder > Setup Project first.");
                EditorSceneManager.OpenScene(CaptureScenePath);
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

        public static List<VisualCaptureManifest> CapturePair(int levelA, int levelB, string momentId, string outputDir)
        {
            var driver = EnsureDriver();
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

        static VisualCaptureManifest CaptureOne(VisualFidelityDriver driver, int level, string momentId, string outputDir)
        {
            driver.SetLevel(level);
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

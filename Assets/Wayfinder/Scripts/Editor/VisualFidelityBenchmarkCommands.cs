using System.IO;
using UnityEditor;
using UnityEngine;
using Wayfinder.Presentation;

namespace Wayfinder.Editor
{
    /// <summary>
    /// Prompt 10's telemetry entry point: "run LEVEL 0 through 9 for N frames each
    /// and tell me the frame rate at every LEVEL".
    ///
    /// The measurement itself lives in the runtime
    /// <see cref="VisualFidelityBenchmark"/> component, because frame rate has to be
    /// sampled while the game actually plays. These menu items only attach that
    /// component, optionally enter Play Mode, and open the written table.
    /// </summary>
    public static class VisualFidelityBenchmarkCommands
    {
        public const string JsonPath = VisualFidelityBenchmark.LogFolder + "/level-fps.json";
        public const string CsvPath = VisualFidelityBenchmark.LogFolder + "/level-fps.csv";

        [MenuItem("Tools/Wayfinder/Benchmark/LEVEL 0-9 frame rate (enters Play Mode)")]
        public static void BenchmarkAllLevels() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualFidelityBenchmarkCommands.BenchmarkAllLevels",
            () =>
            {
                var benchmark = EnsureBenchmark(out bool alreadyPlaying);
                benchmark.autoStart = true;
                if (!alreadyPlaying)
                {
                    // The component's Start() runs the coroutine; entering play mode
                    // is the only way to time real frames in the editor.
                    EditorApplication.EnterPlaymode();
                    Debug.Log("[Wayfinder] Benchmark will run for " +
                              benchmark.framesPerLevel + " frames at each of " +
                              benchmark.levels.Length + " LEVELs once Play Mode starts.");
                }
                else
                {
                    benchmark.Run();
                }
            });

        [MenuItem("Tools/Wayfinder/Benchmark/Open last frame-rate table")]
        public static void OpenLastTable() => EditorFailureLog.Run(
            "Wayfinder.Editor.VisualFidelityBenchmarkCommands.OpenLastTable",
            () =>
            {
                if (!File.Exists(JsonPath))
                {
                    Debug.LogWarning("[Wayfinder] No benchmark table yet at " + JsonPath +
                                     "; run Tools → Wayfinder → Benchmark first.");
                    return;
                }
                EditorUtility.RevealInFinder(JsonPath);
                Debug.Log("[Wayfinder] Benchmark table: " + Path.GetFullPath(JsonPath));
            });

        /// <summary>
        /// Attaches (or reuses) the benchmark on the scene's driver. Returns the
        /// component and whether Play Mode was already running.
        /// </summary>
        public static VisualFidelityBenchmark EnsureBenchmark(out bool alreadyPlaying)
        {
            alreadyPlaying = EditorApplication.isPlaying;
            var driver = Object.FindFirstObjectByType<VisualFidelityDriver>();
            if (driver == null)
                throw new System.InvalidOperationException(
                    "No VisualFidelityDriver in the open scene; open PhysicsTestGround " +
                    "(Tools → Wayfinder → Build Scenes) and run the benchmark again.");

            var benchmark = driver.GetComponent<VisualFidelityBenchmark>();
            if (benchmark == null) benchmark = driver.gameObject.AddComponent<VisualFidelityBenchmark>();
            benchmark.driver = driver;
            EditorUtility.SetDirty(benchmark);
            return benchmark;
        }
    }
}

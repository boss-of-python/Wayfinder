using System;
using System.Collections;
using System.Collections.Generic;
using System.IO;
using UnityEngine;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 10: "tell me the frame rate at every LEVEL".
    ///
    /// Walks LEVEL 0 through 9, discards the first
    /// <see cref="FidelityBenchmark.DefaultWarmupFrames"/> frames of each level
    /// (shader warm-up is not frame cost), then times
    /// <see cref="FidelityBenchmark.DefaultFramesPerLevel"/> frames and hands them
    /// to the engine-free <see cref="FidelityBenchmark"/> for average / 1% low /
    /// 0.1% low / percentiles. The table is written as JSON and CSV under
    /// <c>Logs/visual-fidelity/</c> in the editor and under
    /// <c>Application.persistentDataPath</c> on device, so a Moto G45 run can be
    /// pulled off the phone without a second build.
    ///
    /// It drives an existing <see cref="VisualFidelityDriver"/>; it never creates a
    /// scene, never changes physics and restores the driver's starting level when
    /// it finishes.
    /// </summary>
    [DisallowMultipleComponent]
    public sealed class VisualFidelityBenchmark : MonoBehaviour
    {
        public const string LogFolder = "Logs/visual-fidelity";

        public VisualFidelityDriver driver;
        public bool autoStart;
        public bool stopAfterRun = true;
        public int framesPerLevel = FidelityBenchmark.DefaultFramesPerLevel;
        public int warmupFrames = FidelityBenchmark.DefaultWarmupFrames;
        /// <summary>Levels to measure, ascending. Defaults to the whole ladder.</summary>
        public int[] levels = { 0, 1, 2, 3, 4, 5, 6, 7, 8, 9 };

        public bool Running { get; private set; }
        public bool Completed { get; private set; }
        public string JsonPath { get; private set; } = string.Empty;
        public string CsvPath { get; private set; } = string.Empty;
        public string SummaryLine { get; private set; } = string.Empty;
        public string LastError { get; private set; } = string.Empty;

        readonly FidelityBenchmark _benchmark = new FidelityBenchmark();

        void Start()
        {
            if (autoStart) Run();
        }

        public void Run()
        {
            if (Running) return;
            if (driver == null) driver = FindFirstObjectByType<VisualFidelityDriver>();
            if (driver == null)
            {
                LastError = "no VisualFidelityDriver in the scene";
                Debug.LogWarning("[Wayfinder] Benchmark: " + LastError);
                return;
            }
            StartCoroutine(RunRoutine());
        }

        IEnumerator RunRoutine()
        {
            Running = true;
            Completed = false;
            LastError = string.Empty;
            _benchmark.Clear();
            int restoreLevel = driver.RequestedLevel;

            var samples = new List<double>(Mathf.Max(1, framesPerLevel));
            for (int i = 0; i < levels.Length; i++)
            {
                int level = levels[i];
                driver.SetLevel(level);
                // One frame to settle the switch itself, then the warm-up frames.
                yield return null;
                for (int w = 0; w < warmupFrames; w++) yield return null;

                samples.Clear();
                for (int f = 0; f < framesPerLevel; f++)
                {
                    yield return null;
                    // unscaledDeltaTime: a paused or time-scaled scene must not flatter
                    // the number.
                    double ms = Time.unscaledDeltaTime * 1000.0;
                    if (ms > 0.0) samples.Add(ms);
                }
                if (samples.Count == 0)
                {
                    LastError = "LEVEL " + level + " produced no frames";
                    break;
                }
                _benchmark.Add(level, samples);
            }

            driver.SetLevel(restoreLevel);
            Completed = _benchmark.Results.Count > 0;
            Running = false;
            if (!Completed)
            {
                Debug.LogWarning("[Wayfinder] Benchmark finished with no data: " + LastError);
                yield break;
            }

            WriteFiles();
            SummaryLine = _benchmark.SummaryLine();
            Debug.Log("[Wayfinder] Visual-fidelity benchmark (" + Application.platform + "): " + SummaryLine);
            if (stopAfterRun) enabled = false;
        }

        void WriteFiles()
        {
            try
            {
                string folder = Application.isEditor ? LogFolder : Application.persistentDataPath;
                Directory.CreateDirectory(folder);
                JsonPath = Path.Combine(folder, "level-fps.json");
                CsvPath = Path.Combine(folder, "level-fps.csv");
                File.WriteAllText(JsonPath, _benchmark.ToJson("active-scene", Application.platform.ToString()));
                File.WriteAllText(CsvPath, _benchmark.ToCsv());
            }
            catch (Exception ex)
            {
                LastError = ex.GetType().Name + ": " + ex.Message;
                Debug.LogWarning("[Wayfinder] Benchmark could not write its table: " + LastError);
            }
        }

        /// <summary>The table without touching the filesystem (used by tests/tools).</summary>
        public string JsonTable() => _benchmark.ToJson("active-scene", Application.platform.ToString());
        public string CsvTable() => _benchmark.ToCsv();
    }
}

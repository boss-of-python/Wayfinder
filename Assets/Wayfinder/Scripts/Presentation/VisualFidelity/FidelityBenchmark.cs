using System;
using System.Collections.Generic;
using System.Globalization;
using System.Text;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 10's closing deliverable: "show LEVEL 0 and LEVEL 9 side by side,
    /// and tell me the frame rate at every LEVEL."
    ///
    /// Engine-free statistics half — the editor/PlayMode harness feeds it frame
    /// times and it produces average FPS, 1% low, 0.1% low, frame-time percentiles
    /// and a deterministic JSON/CSV table. Percentiles are nearest-rank on the
    /// sorted samples, so the same input always gives the same table.
    /// </summary>
    public sealed class FidelityBenchmark
    {
        /// <summary>Frames captured per LEVEL by the harness (prompt 10: ~120).</summary>
        public const int DefaultFramesPerLevel = 120;
        /// <summary>Discard the first frames of a LEVEL so shader warm-up does not
        /// pollute the number (the first shade-compile spike is not frame cost).</summary>
        public const int DefaultWarmupFrames = 20;

        public readonly struct LevelResult
        {
            public readonly int Level;
            public readonly int SampleCount;
            public readonly double AverageFps;
            public readonly double Low1PercentFps;
            public readonly double Low01PercentFps;
            public readonly double AverageFrameMs;
            public readonly double P95FrameMs;
            public readonly double MaxFrameMs;

            public LevelResult(int level, int sampleCount, double averageFps, double low1, double low01,
                double averageFrameMs, double p95FrameMs, double maxFrameMs)
            {
                Level = level;
                SampleCount = sampleCount;
                AverageFps = averageFps;
                Low1PercentFps = low1;
                Low01PercentFps = low01;
                AverageFrameMs = averageFrameMs;
                P95FrameMs = p95FrameMs;
                MaxFrameMs = maxFrameMs;
            }
        }

        readonly List<LevelResult> _results = new List<LevelResult>();

        public IReadOnlyList<LevelResult> Results => _results;

        /// <summary>
        /// Turns frame times (milliseconds, in capture order) into one level's
        /// statistics. Throws on empty input or non-positive samples: a zero-length
        /// frame would report an infinite frame rate and hide a real stall.
        /// </summary>
        public static LevelResult Summarise(int level, IReadOnlyList<double> frameMilliseconds, int warmupFrames = 0)
        {
            if (frameMilliseconds == null) throw new ArgumentNullException(nameof(frameMilliseconds));
            if (frameMilliseconds.Count == 0) throw new ArgumentException("no frame samples", nameof(frameMilliseconds));
            if (warmupFrames < 0) throw new ArgumentOutOfRangeException(nameof(warmupFrames));

            var samples = new List<double>(frameMilliseconds.Count);
            for (int i = Math.Min(warmupFrames, frameMilliseconds.Count); i < frameMilliseconds.Count; i++)
            {
                double ms = frameMilliseconds[i];
                if (double.IsNaN(ms) || double.IsInfinity(ms) || ms <= 0.0)
                    throw new ArgumentOutOfRangeException(nameof(frameMilliseconds),
                        "frame time must be a positive finite number of milliseconds");
                samples.Add(ms);
            }
            if (samples.Count == 0)
                throw new ArgumentException("all frames were discarded as warm-up", nameof(frameMilliseconds));

            samples.Sort();
            double total = 0.0;
            for (int i = 0; i < samples.Count; i++) total += samples[i];

            double average = total / samples.Count;
            // 1% low = the FPS of the slowest frame inside the worst 1% tail.
            // Samples are sorted ascending, so the tail lives at the end: the
            // index is counted back from the last sample, never forward from the
            // first (KI-058 — counting forward reported the *fastest* frames).
            double worstOnePercent = SlowestOfTail(samples, 0.01);
            double worstPointOne = SlowestOfTail(samples, 0.001);
            double p95 = samples[Math.Max(0, (int)Math.Ceiling(samples.Count * 0.95) - 1)];
            double worst = samples[samples.Count - 1];

            return new LevelResult(level, samples.Count,
                1000.0 / average,
                1000.0 / worstOnePercent,
                1000.0 / worstPointOne,
                average, p95, worst);
        }

        /// <summary>Frame time of the slowest sample inside the worst
        /// <paramref name="fraction"/> of the capture (nearest-rank, at least 1 frame).</summary>
        static double SlowestOfTail(List<double> ascendingSamples, double fraction)
        {
            int tailCount = Math.Max(1, (int)Math.Ceiling(ascendingSamples.Count * fraction));
            return ascendingSamples[ascendingSamples.Count - tailCount];
        }

        public LevelResult Add(int level, IReadOnlyList<double> frameMilliseconds, int warmupFrames = 0)
        {
            var result = Summarise(level, frameMilliseconds, warmupFrames);
            _results.Add(result);
            return result;
        }

        public void Clear() => _results.Clear();

        /// <summary>Stable JSON table (one object per LEVEL, ascending).</summary>
        public string ToJson(string sceneName = "unknown", string deviceName = "unknown")
        {
            var builder = new StringBuilder();
            builder.Append("{\"scene\":").Append(Quote(sceneName));
            builder.Append(",\"device\":").Append(Quote(deviceName));
            builder.Append(",\"framesPerLevel\":").Append(DefaultFramesPerLevel);
            builder.Append(",\"levels\":[");
            var ordered = Ordered();
            for (int i = 0; i < ordered.Count; i++)
            {
                var r = ordered[i];
                if (i > 0) builder.Append(',');
                builder.Append("{\"level\":").Append(r.Level);
                builder.Append(",\"frames\":").Append(r.SampleCount);
                builder.Append(",\"averageFps\":").Append(Number(r.AverageFps));
                builder.Append(",\"low1PercentFps\":").Append(Number(r.Low1PercentFps));
                builder.Append(",\"low01PercentFps\":").Append(Number(r.Low01PercentFps));
                builder.Append(",\"averageFrameMs\":").Append(Number(r.AverageFrameMs));
                builder.Append(",\"p95FrameMs\":").Append(Number(r.P95FrameMs));
                builder.Append(",\"maxFrameMs\":").Append(Number(r.MaxFrameMs));
                builder.Append('}');
            }
            builder.Append("]}");
            return builder.ToString();
        }

        /// <summary>CSV table for spreadsheets (header + one row per LEVEL).</summary>
        public string ToCsv()
        {
            var builder = new StringBuilder();
            builder.AppendLine("level,frames,averageFps,low1PercentFps,low01PercentFps,averageFrameMs,p95FrameMs,maxFrameMs");
            foreach (var r in Ordered())
            {
                builder.Append(r.Level).Append(',')
                    .Append(r.SampleCount).Append(',')
                    .Append(Number(r.AverageFps)).Append(',')
                    .Append(Number(r.Low1PercentFps)).Append(',')
                    .Append(Number(r.Low01PercentFps)).Append(',')
                    .Append(Number(r.AverageFrameMs)).Append(',')
                    .Append(Number(r.P95FrameMs)).Append(',')
                    .Append(Number(r.MaxFrameMs)).AppendLine();
            }
            return builder.ToString();
        }

        /// <summary>The one-line answer prompt 10 asks for ("frame rate at every LEVEL").</summary>
        public string SummaryLine()
        {
            var builder = new StringBuilder();
            foreach (var r in Ordered())
            {
                if (builder.Length > 0) builder.Append(" | ");
                builder.Append("L").Append(r.Level).Append(' ')
                    .Append(Number(r.AverageFps)).Append(" fps");
            }
            return builder.ToString();
        }

        List<LevelResult> Ordered()
        {
            var ordered = new List<LevelResult>(_results);
            ordered.Sort((a, b) => a.Level.CompareTo(b.Level));
            return ordered;
        }

        static string Quote(string text) =>
            "\"" + (text ?? string.Empty).Replace("\\", "\\\\").Replace("\"", "\\\"") + "\"";

        static string Number(double value) =>
            value.ToString("0.###", CultureInfo.InvariantCulture);
    }
}

using System;
using System.Collections.Generic;
using System.Globalization;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    /// <summary>
    /// Prompt 1's screenshot contract, engine-free half: given two RGBA frames
    /// of the SAME frozen moment, quantify "a stranger could see the difference
    /// in half a second" and prove nothing else changed. The Unity Editor half
    /// (<c>VisualCaptureCommands</c>) renders the frozen frames; the Python
    /// half (<c>Tools/Build/compare_screenshots.py</c>) mirrors these metrics
    /// for PNG files.
    /// </summary>
    public readonly struct ImageDiffMetrics
    {
        public readonly int PixelCount;
        /// <summary>Mean absolute per-channel difference in [0,1].</summary>
        public readonly float MeanAbsoluteDifference;
        /// <summary>Fraction of pixels whose largest channel change exceeds the threshold.</summary>
        public readonly float FractionPixelsChanged;
        public readonly float MaxChannelDifference;
        /// <summary>Operational half-second test: visibly different when at least 2% of
        /// pixels changed materially AND the mean shift is noticeable. A human
        /// still looks at both captures (prompt 10) — this metric only refuses
        /// to call an invisible change a success.</summary>
        public readonly bool IsVisiblyDifferent;

        public ImageDiffMetrics(int pixelCount, float meanAbs, float fractionChanged, float maxDiff, bool visiblyDifferent)
        {
            PixelCount = pixelCount;
            MeanAbsoluteDifference = meanAbs;
            FractionPixelsChanged = fractionChanged;
            MaxChannelDifference = maxDiff;
            IsVisiblyDifferent = visiblyDifferent;
        }
    }

    public static class VisualCaptureCompare
    {
        /// <summary>Default "materially changed pixel" threshold (16/255 per channel).</summary>
        public const int DefaultThresholdByte = 16;
        public const float VisibleFractionThreshold = 0.02f;
        public const float VisibleMeanThreshold = 0.005f;

        public static ImageDiffMetrics Compare(byte[] rgbaA, byte[] rgbaB, int width, int height,
            int thresholdByte = DefaultThresholdByte)
        {
            if (rgbaA == null) throw new ArgumentNullException(nameof(rgbaA));
            if (rgbaB == null) throw new ArgumentNullException(nameof(rgbaB));
            if (width < 1 || height < 1) throw new ArgumentOutOfRangeException(nameof(width), "image must be non-empty");
            long expected = (long)width * height * 4L;
            if (rgbaA.Length != expected) throw new ArgumentException("frame A size does not match dimensions", nameof(rgbaA));
            if (rgbaB.Length != expected) throw new ArgumentException("frame B size does not match dimensions", nameof(rgbaB));
            if (thresholdByte < 0 || thresholdByte > 255) throw new ArgumentOutOfRangeException(nameof(thresholdByte));

            int pixels = width * height;
            double sumAbs = 0;
            int changed = 0;
            int maxDiff = 0;
            for (int i = 0; i < rgbaA.Length; i += 4)
            {
                int pixelMax = 0;
                for (int c = 0; c < 4; c++)
                {
                    int d = Math.Abs(rgbaA[i + c] - rgbaB[i + c]);
                    sumAbs += d;
                    if (d > pixelMax) pixelMax = d;
                }
                if (pixelMax > maxDiff) maxDiff = pixelMax;
                if (pixelMax > thresholdByte) changed++;
            }
            float mean = (float)(sumAbs / (rgbaA.Length * 255.0));
            float fraction = pixels == 0 ? 0f : changed / (float)pixels;
            bool visible = fraction >= VisibleFractionThreshold && mean >= VisibleMeanThreshold;
            return new ImageDiffMetrics(pixels, mean, fraction, maxDiff / 255f, visible);
        }

        /// <summary>
        /// Gameplay fingerprint of a frozen moment: seed + vehicle pose +
        /// counters that visuals must never change. Identical fingerprints are
        /// the machine-checkable form of "if anything else changed, fix it".
        /// </summary>
        public static string GameplayFingerprint(ulong seed, float vehicleX, float vehicleY, float vehicleZ,
            float vehicleYawDegrees, int inventoryItemCount, int salvageBalance)
        {
            string text = string.Format(CultureInfo.InvariantCulture,
                "seed={0}|x={1:0.###}|y={2:0.###}|z={3:0.###}|yaw={4:0.###}|items={5}|salvage={6}",
                seed, vehicleX, vehicleY, vehicleZ, vehicleYawDegrees, inventoryItemCount, salvageBalance);
            ulong hash = StableHash.Hash64(text);
            return hash.ToString("x16", CultureInfo.InvariantCulture);
        }
    }

    /// <summary>One retained capture (a LEVEL of a frozen moment).</summary>
    public sealed class VisualCaptureManifest
    {
        public string MomentId { get; }
        public int Level { get; }
        public ulong Seed { get; }
        /// <summary><see cref="VisualCaptureCompare.GameplayFingerprint"/> at capture time.</summary>
        public string GameplayFingerprint { get; }
        public string PngPath { get; }

        public VisualCaptureManifest(string momentId, int level, ulong seed, string gameplayFingerprint, string pngPath)
        {
            MomentId = momentId;
            Level = VisualFidelity.ClampLevel(level);
            Seed = seed;
            GameplayFingerprint = gameplayFingerprint ?? string.Empty;
            PngPath = pngPath ?? string.Empty;
        }
    }

    public static class VisualCaptureManifests
    {
        /// <summary>Pair rules (prompts 1, 10): same moment, same seed, same
        /// gameplay fingerprint, different LEVELs. Errors = the pair is not a
        /// valid before/after comparison and must be recaptured.</summary>
        public static List<string> ValidatePair(VisualCaptureManifest a, VisualCaptureManifest b)
        {
            var errors = new List<string>();
            if (a == null || b == null)
            {
                errors.Add("both captures are required");
                return errors;
            }
            if (!string.Equals(a.MomentId, b.MomentId, StringComparison.Ordinal))
                errors.Add("moment mismatch: " + a.MomentId + " vs " + b.MomentId);
            if (a.Seed != b.Seed)
                errors.Add("seed mismatch: visuals must be seeded identically");
            if (a.Level == b.Level)
                errors.Add("both captures are LEVEL " + a.Level + "; a comparison needs two different levels");
            if (!string.Equals(a.GameplayFingerprint, b.GameplayFingerprint, StringComparison.Ordinal))
                errors.Add("gameplay fingerprint mismatch: something other than rendering changed");
            if (string.IsNullOrEmpty(a.GameplayFingerprint) || string.IsNullOrEmpty(b.GameplayFingerprint))
                errors.Add("gameplay fingerprint missing");
            return errors;
        }

        /// <summary>Full pair verdict text used by the compare tooling.</summary>
        public static string Verdict(VisualCaptureManifest a, VisualCaptureManifest b, ImageDiffMetrics diff)
        {
            var errors = ValidatePair(a, b);
            if (errors.Count > 0) return "INVALID PAIR: " + string.Join("; ", errors);
            if (!diff.IsVisiblyDifferent)
                return "NO VISIBLE DIFFERENCE: LEVEL " + a.Level + " vs LEVEL " + b.Level +
                       " would not read in half a second — strengthen the level or accept it as a no-op.";
            return "PASS: LEVEL " + a.Level + " vs LEVEL " + b.Level +
                   " differs visibly (mean abs diff " + diff.MeanAbsoluteDifference.ToString("0.####", CultureInfo.InvariantCulture) +
                   ", " + (diff.FractionPixelsChanged * 100f).ToString("0.#", CultureInfo.InvariantCulture) +
                   "% pixels changed) with gameplay unchanged.";
        }
    }
}

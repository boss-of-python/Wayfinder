using System;
using Wayfinder.Core;

namespace Wayfinder.Presentation
{
    public readonly struct SplitToneLutPixel
    {
        public readonly byte R;
        public readonly byte G;
        public readonly byte B;

        public SplitToneLutPixel(byte r, byte g, byte b)
        {
            R = r;
            G = g;
            B = b;
        }
    }

    /// <summary>Builds a linear-space strip LUT for teal shadows and amber highlights.</summary>
    public static class SplitToneLut
    {
        public const int Size = 32;
        public const int Width = Size * Size;
        public const int Height = Size;

        const float ShadowStart = 0.15f;
        const float ShadowEnd = 0.45f;
        const float HighlightStart = 0.55f;
        const float HighlightEnd = 0.95f;

        public static SplitToneLutPixel[] Build(LinearRgb shadowTint, LinearRgb highlightTint)
        {
            if (!shadowTint.IsFinite || !highlightTint.IsFinite)
                throw new ArgumentException("Split-tone tints must contain only finite values.");

            var pixels = new SplitToneLutPixel[Width * Height];
            for (int blue = 0; blue < Size; blue++)
            for (int green = 0; green < Size; green++)
            for (int red = 0; red < Size; red++)
            {
                float r = red / (float)(Size - 1);
                float g = green / (float)(Size - 1);
                float b = blue / (float)(Size - 1);
                float luma = 0.2126f * r + 0.7152f * g + 0.0722f * b;
                float shadowWeight = 1f - SmoothStep(ShadowStart, ShadowEnd, luma);
                float highlightWeight = SmoothStep(HighlightStart, HighlightEnd, luma);

                r *= Lerp(1f, shadowTint.R, shadowWeight) * Lerp(1f, highlightTint.R, highlightWeight);
                g *= Lerp(1f, shadowTint.G, shadowWeight) * Lerp(1f, highlightTint.G, highlightWeight);
                b *= Lerp(1f, shadowTint.B, shadowWeight) * Lerp(1f, highlightTint.B, highlightWeight);
                r = MathUtil.Clamp01(r);
                g = MathUtil.Clamp01(g);
                b = MathUtil.Clamp01(b);

                int x = (blue % Size) * Size + red;
                int y = (blue / Size) * Size + green;
                pixels[y * Width + x] = new SplitToneLutPixel(ToByte(r), ToByte(g), ToByte(b));
            }
            return pixels;
        }

        public static int PixelIndex(int red, int green, int blue)
        {
            if (red < 0 || red >= Size || green < 0 || green >= Size || blue < 0 || blue >= Size)
                throw new ArgumentOutOfRangeException("LUT coordinates must be within the 32-cube.");
            int x = (blue % Size) * Size + red;
            int y = (blue / Size) * Size + green;
            return y * Width + x;
        }

        static float SmoothStep(float edge0, float edge1, float value)
        {
            float t = MathUtil.Clamp01((value - edge0) / (edge1 - edge0));
            return t * t * (3f - 2f * t);
        }

        static float Lerp(float a, float b, float t) => a + (b - a) * t;

        static byte ToByte(float value) => (byte)(value * 255f + 0.5f);
    }
}

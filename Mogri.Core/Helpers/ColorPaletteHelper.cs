using System.Runtime.InteropServices;
using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Extracts a concise, perceptually distinct color palette from a bitmap while prioritizing dominant colors.
/// </summary>
public static class ColorPaletteHelper
{
    public const int DefaultTargetCount = 24;
    public const double InitialMinDeltaE = 12.0;

    private const byte MinAlphaThreshold = 128;
    private const int SortRepetitions = 8;

    private static readonly float[] SrgbToLinearLut = createSrgbToLinearLut();

    private readonly record struct LabColor(byte R, byte G, byte B, float L, float A, float BComp);

    /// <summary>
    /// Extracts up to <paramref name="targetNumber"/> perceptually distinct colors ordered by hue/luminance cluster.
    /// Dominant colors are kept ahead of rare fringe pixels, and transparent pixels are ignored.
    /// </summary>
    public static List<SKColor> ExtractPalette(
        SKBitmap? bitmap,
        int targetNumber = DefaultTargetCount,
        double initialMinDeltaE = InitialMinDeltaE)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0 || targetNumber <= 0)
        {
            return new List<SKColor>();
        }

        var frequencies = new Dictionary<int, int>();
        countPixelFrequencies(bitmap, frequencies);

        if (frequencies.Count == 0)
        {
            return new List<SKColor>();
        }

        var orderedColors = frequencies
            .OrderByDescending(entry => entry.Value)
            .ThenBy(entry => entry.Key)
            .Select(entry => toLabColor((byte)(entry.Key >> 16), (byte)(entry.Key >> 8), (byte)entry.Key))
            .ToList();

        var minDeltaE = double.IsFinite(initialMinDeltaE)
            ? Math.Max(0.0, initialMinDeltaE)
            : InitialMinDeltaE;
        List<LabColor> selected = orderedColors;

        do
        {
            selected = filterDistinct(selected, minDeltaE);
            minDeltaE += 1.0;
        } while (selected.Count > targetNumber);

        selected.Sort((first, second) =>
        {
            var firstStep = clusteredHueLumValueStep(first, SortRepetitions);
            var secondStep = clusteredHueLumValueStep(second, SortRepetitions);

            if (firstStep.H != secondStep.H)
            {
                return firstStep.H.CompareTo(secondStep.H);
            }

            if (firstStep.Lum != secondStep.Lum)
            {
                return firstStep.Lum.CompareTo(secondStep.Lum);
            }

            return firstStep.V.CompareTo(secondStep.V);
        });

        return selected.Select(color => new SKColor(color.R, color.G, color.B)).ToList();
    }

    private static void countPixelFrequencies(SKBitmap bitmap, Dictionary<int, int> frequencies)
    {
        if (bitmap.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
        {
            var pixels = bitmap.GetPixelSpan();
            if (pixels.IsEmpty)
            {
                return;
            }

            var isRgba = bitmap.ColorType == SKColorType.Rgba8888;
            var isPremul = bitmap.AlphaType == SKAlphaType.Premul;
            var width = bitmap.Width;
            var height = bitmap.Height;
            var rowBytes = bitmap.RowBytes;

            for (var y = 0; y < height; y++)
            {
                var rowStart = y * rowBytes;
                var rowEnd = rowStart + (width * 4);
                for (var i = rowStart; i < rowEnd; i += 4)
                {
                    var alpha = pixels[i + 3];
                    if (alpha < MinAlphaThreshold)
                    {
                        continue;
                    }

                    var r = (int)(isRgba ? pixels[i] : pixels[i + 2]);
                    var g = (int)pixels[i + 1];
                    var b = (int)(isRgba ? pixels[i + 2] : pixels[i]);

                    if (isPremul && alpha < 255)
                    {
                        var halfAlpha = alpha / 2;
                        r = Math.Min(255, (r * 255 + halfAlpha) / alpha);
                        g = Math.Min(255, (g * 255 + halfAlpha) / alpha);
                        b = Math.Min(255, (b * 255 + halfAlpha) / alpha);
                    }

                    var key = (r << 16) | (g << 8) | b;
                    CollectionsMarshal.GetValueRefOrAddDefault(frequencies, key, out _)++;
                }
            }

            return;
        }

        foreach (var pixel in bitmap.Pixels)
        {
            if (pixel.Alpha < MinAlphaThreshold)
            {
                continue;
            }

            var key = (pixel.Red << 16) | (pixel.Green << 8) | pixel.Blue;
            CollectionsMarshal.GetValueRefOrAddDefault(frequencies, key, out _)++;
        }
    }

    private static List<LabColor> filterDistinct(List<LabColor> source, double minDeltaE)
    {
        var minDeltaESquared = (float)(minDeltaE * minDeltaE);
        var result = new List<LabColor>();

        foreach (var candidate in source)
        {
            var isDistinct = true;

            foreach (var existing in result)
            {
                var dL = candidate.L - existing.L;
                var dA = candidate.A - existing.A;
                var dB = candidate.BComp - existing.BComp;
                var deltaESquared = dL * dL + dA * dA + dB * dB;

                if (deltaESquared < minDeltaESquared)
                {
                    isDistinct = false;
                    break;
                }
            }

            if (isDistinct)
            {
                result.Add(candidate);
            }
        }

        return result;
    }

    private static LabColor toLabColor(byte rByte, byte gByte, byte bByte)
    {
        var r = SrgbToLinearLut[rByte];
        var g = SrgbToLinearLut[gByte];
        var b = SrgbToLinearLut[bByte];

        // D65 reference white point (Xn = 0.95047, Yn = 1.00000, Zn = 1.08883)
        var x = (r * 0.4124564f + g * 0.3575761f + b * 0.1804375f) / 0.95047f;
        var y = (r * 0.2126729f + g * 0.7151522f + b * 0.0721750f) / 1.00000f;
        var z = (r * 0.0193339f + g * 0.1191920f + b * 0.9503041f) / 1.08883f;

        var fx = labPivot(x);
        var fy = labPivot(y);
        var fz = labPivot(z);

        var l = 116.0f * fy - 16.0f;
        var a = 500.0f * (fx - fy);
        var bComp = 200.0f * (fy - fz);

        return new LabColor(rByte, gByte, bByte, l, a, bComp);
    }

    private static float[] createSrgbToLinearLut()
    {
        var lut = new float[256];
        for (var i = 0; i < lut.Length; i++)
        {
            var channel = i / 255.0;
            lut[i] = (float)(channel <= 0.04045
                ? channel / 12.92
                : Math.Pow((channel + 0.055) / 1.055, 2.4));
        }

        return lut;
    }

    private static float labPivot(float value)
    {
        return value > 0.008856f
            ? MathF.Cbrt(value)
            : 7.787f * value + 16.0f / 116.0f;
    }

    private static (int H, int Lum, int V) clusteredHueLumValueStep(LabColor color, int repetitions)
    {
        var r = color.R / 255.0;
        var g = color.G / 255.0;
        var b = color.B / 255.0;

        var max = Math.Max(r, Math.Max(g, b));
        var min = Math.Min(r, Math.Min(g, b));
        var delta = max - min;

        var hue = 0.0;
        if (delta > 0)
        {
            if (max == r)
            {
                hue = 60.0 * (((g - b) / delta) % 6.0);
            }
            else if (max == g)
            {
                hue = 60.0 * ((b - r) / delta + 2.0);
            }
            else
            {
                hue = 60.0 * ((r - g) / delta + 4.0);
            }

            if (hue < 0)
            {
                hue += 360.0;
            }
        }

        var lum = (max + min) / 2.0;
        var value = max;

        return ((int)(hue * repetitions), (int)(lum * repetitions), (int)(value * repetitions));
    }
}

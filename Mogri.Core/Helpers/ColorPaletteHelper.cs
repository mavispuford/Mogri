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

    private readonly record struct LabColor(byte R, byte G, byte B, double L, double A, double BComp);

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

        var frequencies = new Dictionary<(byte R, byte G, byte B), int>();

        for (var row = 0; row < bitmap.Height; row++)
        {
            for (var col = 0; col < bitmap.Width; col++)
            {
                var pixel = bitmap.GetPixel(col, row);
                if (pixel.Alpha < MinAlphaThreshold)
                {
                    continue;
                }

                var key = (pixel.Red, pixel.Green, pixel.Blue);
                if (frequencies.TryGetValue(key, out var count))
                {
                    frequencies[key] = count + 1;
                }
                else
                {
                    frequencies[key] = 1;
                }
            }
        }

        if (frequencies.Count == 0)
        {
            return new List<SKColor>();
        }

        var orderedColors = frequencies
            .OrderByDescending(entry => entry.Value)
            .ThenBy(entry => entry.Key.R)
            .ThenBy(entry => entry.Key.G)
            .ThenBy(entry => entry.Key.B)
            .Select(entry => toLabColor(entry.Key.R, entry.Key.G, entry.Key.B))
            .ToList();

        var minDeltaE = Math.Max(0.0, initialMinDeltaE);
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

    private static List<LabColor> filterDistinct(List<LabColor> source, double minDeltaE)
    {
        var minDeltaESquared = minDeltaE * minDeltaE;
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
        var r = linearizeSrgb(rByte / 255.0);
        var g = linearizeSrgb(gByte / 255.0);
        var b = linearizeSrgb(bByte / 255.0);

        // D65 reference white point (Xn = 0.95047, Yn = 1.00000, Zn = 1.08883)
        var x = (r * 0.4124564 + g * 0.3575761 + b * 0.1804375) / 0.95047;
        var y = (r * 0.2126729 + g * 0.7151522 + b * 0.0721750) / 1.00000;
        var z = (r * 0.0193339 + g * 0.1191920 + b * 0.9503041) / 1.08883;

        var fx = labPivot(x);
        var fy = labPivot(y);
        var fz = labPivot(z);

        var l = 116.0 * fy - 16.0;
        var a = 500.0 * (fx - fy);
        var bComp = 200.0 * (fy - fz);

        return new LabColor(rByte, gByte, bByte, l, a, bComp);
    }

    private static double linearizeSrgb(double channel)
    {
        return channel <= 0.04045
            ? channel / 12.92
            : Math.Pow((channel + 0.055) / 1.055, 2.4);
    }

    private static double labPivot(double value)
    {
        return value > 0.008856
            ? Math.Cbrt(value)
            : 7.787 * value + 16.0 / 116.0;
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

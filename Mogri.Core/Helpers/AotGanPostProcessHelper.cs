using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Converts raw AOT-GAN planar BGR model output tensors into RGBA SkiaSharp bitmaps.
/// </summary>
public static class AotGanPostProcessHelper
{
    public static SKBitmap CreateOutputBitmap(ReadOnlySpan<float> outputSpan, int width, int height)
    {
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(width);
        ArgumentOutOfRangeException.ThrowIfNegativeOrZero(height);

        var pixelCount = checked(width * height);
        var requiredLength = checked(pixelCount * 3);
        if (outputSpan.Length < requiredLength)
        {
            throw new ArgumentException(
                $"Output span length ({outputSpan.Length}) is smaller than the required {requiredLength} elements for {width}x{height} BGR data.",
                nameof(outputSpan));
        }

        var minVal = float.MaxValue;
        var maxVal = float.MinValue;
        for (var i = 0; i < requiredLength; i++)
        {
            var val = outputSpan[i];
            if (val < minVal) minVal = val;
            if (val > maxVal) maxVal = val;
        }

        var isZeroOne = minVal >= 0f && maxVal <= 1.0f;

        var bChannel = outputSpan.Slice(0, pixelCount);
        var gChannel = outputSpan.Slice(pixelCount, pixelCount);
        var rChannel = outputSpan.Slice(pixelCount * 2, pixelCount);

        var outputBitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var dstBytes = outputBitmap.GetPixelSpan();
        var dstRowBytes = outputBitmap.RowBytes;

        for (var y = 0; y < height; y++)
        {
            var rowPixelOffset = y * width;
            var dstRow = dstBytes.Slice(y * dstRowBytes, width * 4);

            for (var x = 0; x < width; x++)
            {
                var pixelIndex = rowPixelOffset + x;
                var bRaw = bChannel[pixelIndex];
                var gRaw = gChannel[pixelIndex];
                var rRaw = rChannel[pixelIndex];

                float rNorm, gNorm, bNorm;
                if (isZeroOne)
                {
                    rNorm = rRaw;
                    gNorm = gRaw;
                    bNorm = bRaw;
                }
                else
                {
                    rNorm = rRaw * 0.5f + 0.5f;
                    gNorm = gRaw * 0.5f + 0.5f;
                    bNorm = bRaw * 0.5f + 0.5f;
                }

                var outIdx = x * 4;
                dstRow[outIdx] = (byte)Math.Clamp((int)(rNorm * 255.0f), 0, 255);
                dstRow[outIdx + 1] = (byte)Math.Clamp((int)(gNorm * 255.0f), 0, 255);
                dstRow[outIdx + 2] = (byte)Math.Clamp((int)(bNorm * 255.0f), 0, 255);
                dstRow[outIdx + 3] = 255;
            }
        }

        return outputBitmap;
    }
}

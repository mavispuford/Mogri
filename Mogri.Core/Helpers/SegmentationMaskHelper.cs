using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Provides pixel-format-aware operations on segmentation mask bitmaps.
/// </summary>
public static class SegmentationMaskHelper
{
    public static SKBitmap InvertMask(SKBitmap currentMask, SKColor maskColor)
    {
        ArgumentNullException.ThrowIfNull(currentMask);

        var result = new SKBitmap(currentMask.Info);
        var width = currentMask.Width;
        var height = currentMask.Height;

        if (currentMask.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
        {
            var red = maskColor.Red;
            var green = maskColor.Green;
            var blue = maskColor.Blue;
            var alpha = maskColor.Alpha;

            if (currentMask.AlphaType == SKAlphaType.Premul && alpha < 255)
            {
                red = (byte)(red * alpha / 255);
                green = (byte)(green * alpha / 255);
                blue = (byte)(blue * alpha / 255);
            }

            var isBgra = currentMask.ColorType == SKColorType.Bgra8888;
            var c0 = isBgra ? blue : red;
            var c1 = green;
            var c2 = isBgra ? red : blue;
            var c3 = alpha;

            var srcBytes = currentMask.GetPixelSpan();
            var dstBytes = result.GetPixelSpan();
            var srcRowBytes = currentMask.RowBytes;
            var dstRowBytes = result.RowBytes;
            var rowByteLength = width * 4;

            for (var y = 0; y < height; y++)
            {
                var srcRow = srcBytes.Slice(y * srcRowBytes, rowByteLength);
                var dstRow = dstBytes.Slice(y * dstRowBytes, rowByteLength);

                for (var i = 0; i < rowByteLength; i += 4)
                {
                    if (srcRow[i + 3] == 0)
                    {
                        dstRow[i] = c0;
                        dstRow[i + 1] = c1;
                        dstRow[i + 2] = c2;
                        dstRow[i + 3] = c3;
                    }
                    else
                    {
                        dstRow[i] = 0;
                        dstRow[i + 1] = 0;
                        dstRow[i + 2] = 0;
                        dstRow[i + 3] = 0;
                    }
                }
            }

            return result;
        }

        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var pixel = currentMask.GetPixel(x, y);
                result.SetPixel(x, y, pixel.Alpha == 0 ? maskColor : SKColors.Transparent);
            }
        }

        return result;
    }
}

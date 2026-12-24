using System.Runtime.InteropServices;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

namespace Mogri.Services;

/// <summary>
/// Performs canvas bitmap composition for mask generation, merging, cropping, and stitching.
/// </summary>
public sealed class CanvasBitmapService : ICanvasBitmapService
{
    public SKBitmap? CreateBlackAndWhiteMask(SKBitmap? maskBitmap)
    {
        if (maskBitmap == null)
        {
            return null;
        }

        var resultBitmap = new SKBitmap(maskBitmap.Width, maskBitmap.Height, maskBitmap.ColorType, SKAlphaType.Unpremul);

        // Get the raw byte spans
        var srcBytes = maskBitmap.GetPixelSpan();
        var destBytes = resultBitmap.GetPixelSpan();

        // Cast the byte spans safely into SKColor spans
        var srcPixels = MemoryMarshal.Cast<byte, SKColor>(srcBytes);
        var destPixels = MemoryMarshal.Cast<byte, SKColor>(destBytes);

        // Pre-allocate colors outside the loop
        var transparentWhite = new SKColor(255, 255, 255, 0);
        var opaqueBlack = new SKColor(0, 0, 0, 255);

        // Iterate through the properly cast span
        for (int i = 0; i < srcPixels.Length; i++)
        {
            destPixels[i] = srcPixels[i].Alpha == 0 ? transparentWhite : opaqueBlack;
        }

        return resultBitmap;
    }

    public SKBitmap? CreateMaskBitmapFromSegmentationMask(SKBitmap? segmentationBitmap)
    {
        if (segmentationBitmap == null)
        {
            return null;
        }

        var resultBitmap = new SKBitmap(segmentationBitmap.Info.Width, segmentationBitmap.Info.Height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        using (var canvas = new SKCanvas(resultBitmap))
        {
            canvas.Clear(SKColors.Transparent);

            using var colorFilter = SKColorFilter.CreateBlendMode(SKColors.White, SKBlendMode.SrcIn);
            using var paint = new SKPaint
            {
                ColorFilter = colorFilter
            };
            canvas.DrawBitmap(segmentationBitmap, 0, 0, SKSamplingOptions.Default, paint);
        }

        return resultBitmap;
    }

    public SKBitmap? ApplyMaskPadding(SKBitmap? maskBitmap, int paddingPixels)
    {
        if (maskBitmap == null)
        {
            return null;
        }

        if (paddingPixels == 0)
        {
            return maskBitmap.Copy();
        }

        const int maxProcessingDimension = 512;
        int maxDim = Math.Max(maskBitmap.Width, maskBitmap.Height);

        // For images within 512px, apply morphological filter directly at full resolution
        if (maxDim <= maxProcessingDimension)
        {
            var directResult = new SKBitmap(maskBitmap.Info);

            using (var canvas = new SKCanvas(directResult))
            {
                canvas.Clear(SKColors.Transparent);

                using var imageFilter = paddingPixels > 0
                    ? SKImageFilter.CreateDilate(paddingPixels, paddingPixels)
                    : SKImageFilter.CreateErode(-paddingPixels, -paddingPixels);

                using var paint = new SKPaint
                {
                    ImageFilter = imageFilter
                };

                canvas.DrawBitmap(maskBitmap, 0, 0, SKSamplingOptions.Default, paint);
            }

            return directResult;
        }

        // For larger images (1000px-4000px+), downscale to 512px to keep morphological filtering fast (<20ms)
        float scale = (float)maxProcessingDimension / maxDim;
        int scaledWidth = Math.Max(1, (int)Math.Round(maskBitmap.Width * scale));
        int scaledHeight = Math.Max(1, (int)Math.Round(maskBitmap.Height * scale));
        int scaledRadius = Math.Max(1, (int)Math.Round(Math.Abs(paddingPixels) * scale));

        using var smallBitmap = new SKBitmap(scaledWidth, scaledHeight, maskBitmap.ColorType, maskBitmap.AlphaType);
        using (var canvasSmall = new SKCanvas(smallBitmap))
        {
            canvasSmall.Clear(SKColors.Transparent);
            canvasSmall.DrawBitmap(maskBitmap, maskBitmap.Info.Rect, smallBitmap.Info.Rect, SKSamplingOptions.Default, null);
        }

        using var dilatedSmall = new SKBitmap(smallBitmap.Info);
        using (var canvasDilated = new SKCanvas(dilatedSmall))
        {
            canvasDilated.Clear(SKColors.Transparent);

            using var imageFilter = paddingPixels > 0
                ? SKImageFilter.CreateDilate(scaledRadius, scaledRadius)
                : SKImageFilter.CreateErode(scaledRadius, scaledRadius);

            using var paint = new SKPaint
            {
                ImageFilter = imageFilter
            };

            canvasDilated.DrawBitmap(smallBitmap, 0, 0, SKSamplingOptions.Default, paint);
        }

        var resultBitmap = new SKBitmap(maskBitmap.Info);
        using (var canvasFinal = new SKCanvas(resultBitmap))
        {
            canvasFinal.Clear(SKColors.Transparent);
            canvasFinal.DrawBitmap(dilatedSmall, dilatedSmall.Info.Rect, resultBitmap.Info.Rect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None), null);
        }

        return resultBitmap;
    }

    /// <summary>
    /// Composites the rendered mask layer over the source bitmap using standard alpha blending.
    /// This delegates to SkiaSharp's canvas compositing (SrcOver) so premultiplied alpha from the
    /// rendered layer is handled consistently with the on-canvas rendering path.
    /// </summary>
    public SKBitmap? CreateMaskedBitmap(SKBitmap? sourceBitmap, SKBitmap? maskBitmapOrig)
    {
        if (sourceBitmap == null ||
            maskBitmapOrig == null)
        {
            return null;
        }

        var maskBitmap = (maskBitmapOrig.Width == sourceBitmap.Width && maskBitmapOrig.Height == sourceBitmap.Height)
            ? maskBitmapOrig
            : maskBitmapOrig.Resize(new SKImageInfo(sourceBitmap.Width, sourceBitmap.Height), new SKSamplingOptions(SKCubicResampler.Mitchell));

        if (maskBitmap == null)
        {
            return null;
        }

        using var ownedMaskBitmap = !ReferenceEquals(maskBitmap, maskBitmapOrig)
            ? maskBitmap
            : null;

        var resultBitmap = new SKBitmap(sourceBitmap.Width, sourceBitmap.Height, SKColorType.Rgba8888, SKAlphaType.Premul);

        using (var canvas = new SKCanvas(resultBitmap))
        {
            canvas.DrawBitmap(sourceBitmap, 0, 0, SKSamplingOptions.Default, null);
            canvas.DrawBitmap(maskBitmap, 0, 0, SKSamplingOptions.Default, null);
        }

        return resultBitmap;
    }

    public SKBitmap? GetCroppedBitmap(SKBitmap? bitmap, SKRect cropRect, double cropScale, float cropSize)
    {
        if (bitmap == null)
        {
            return null;
        }

        if (cropRect.Width <= 0 ||
            cropRect.Height <= 0 ||
            cropScale <= 0d ||
            cropSize <= 0f)
        {
            return bitmap;
        }

        var targetSize = Math.Max(1, (int)MathF.Round(cropSize));
        var left = (float)(cropRect.Left * cropScale);
        var top = (float)(cropRect.Top * cropScale);

        SKRect source;
        SKSamplingOptions samplingOptions;

        if (targetSize <= bitmap.Width && targetSize <= bitmap.Height)
        {
            var clampedLeft = Math.Clamp(left, 0f, bitmap.Width - targetSize);
            var clampedTop = Math.Clamp(top, 0f, bitmap.Height - targetSize);
            source = new SKRect(clampedLeft, clampedTop, clampedLeft + targetSize, clampedTop + targetSize);
            samplingOptions = new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None);
        }
        else
        {
            var clampedSide = Math.Min(bitmap.Width, bitmap.Height);
            var clampedLeft = Math.Clamp(left, 0f, MathF.Max(0f, bitmap.Width - clampedSide));
            var clampedTop = Math.Clamp(top, 0f, MathF.Max(0f, bitmap.Height - clampedSide));
            source = new SKRect(clampedLeft, clampedTop, clampedLeft + clampedSide, clampedTop + clampedSide);
            samplingOptions = new SKSamplingOptions(SKCubicResampler.Mitchell);
        }

        var info = new SKImageInfo
        {
            AlphaType = SKAlphaType.Unpremul,
            ColorSpace = bitmap.ColorSpace,
            ColorType = bitmap.ColorType,
            Height = targetSize,
            Width = targetSize,
        };

        var croppedBitmap = new SKBitmap(info);
        var dest = new SKRect(0, 0, targetSize, targetSize);

        using (var canvas = new SKCanvas(croppedBitmap))
        {
            canvas.Clear(SKColors.Transparent);

            using var paint = new SKPaint
            {
                IsAntialias = false,
            };

            using var image = SKImage.FromBitmap(bitmap);
            canvas.DrawImage(image, source, dest, samplingOptions, paint);
        }

        return croppedBitmap;
    }

    public SKBitmap? StitchBitmapIntoSource(SKBitmap? bitmap, SKBitmap? bitmapToStitchIn, SKRect rect, double rectScale)
    {
        return StitchBitmapIntoSource(bitmap, bitmapToStitchIn, rect, rectScale, 0d);
    }

    public SKBitmap? StitchBitmapIntoSource(
        SKBitmap? bitmap,
        SKBitmap? bitmapToStitchIn,
        SKRect rect,
        double rectScale,
        double edgeBlendPercent)
    {
        if (bitmap == null)
        {
            return null;
        }

        if (bitmapToStitchIn == null)
        {
            return bitmap;
        }

        var info = new SKImageInfo
        {
            AlphaType = bitmap.AlphaType,
            ColorSpace = bitmap.ColorSpace,
            ColorType = bitmap.ColorType,
            Height = bitmap.Height,
            Width = bitmap.Width,
        };

        var resultBitmap = new SKBitmap(info);

        SKRect adjustedRect;

        if (rect.Width <= 0 ||
            rect.Height <= 0 ||
            rectScale <= 0d)
        {
            adjustedRect = bitmap.Info.Rect;
        }
        else
        {
            var left = (float)(rect.Left * rectScale);
            var top = (float)(rect.Top * rectScale);
            var right = (float)(rect.Right * rectScale);
            var bottom = (float)(rect.Bottom * rectScale);
            var width = right - left;
            var height = bottom - top;

            if (width <= bitmap.Width)
            {
                left = Math.Clamp(left, 0f, bitmap.Width - width);
                right = left + width;
            }

            if (height <= bitmap.Height)
            {
                top = Math.Clamp(top, 0f, bitmap.Height - height);
                bottom = top + height;
            }

            adjustedRect = new SKRect(left, top, right, bottom);
        }

        var targetWidth = Math.Max(1, (int)Math.Round(adjustedRect.Width));
        var targetHeight = Math.Max(1, (int)Math.Round(adjustedRect.Height));
        var dest = new SKRect(adjustedRect.Left, adjustedRect.Top, adjustedRect.Right, adjustedRect.Bottom);
        var blendInfo = BoundingBoxBlendHelper.CalculateBlendInfo(adjustedRect, bitmap.Width, bitmap.Height, edgeBlendPercent);

        using (var canvas = new SKCanvas(resultBitmap))
        {
            using var paint = new SKPaint
            {
                IsAntialias = true,
            };

            canvas.DrawBitmap(bitmap, 0, 0, SKSamplingOptions.Default, null);

            var toStitch = bitmapToStitchIn.Width != targetWidth || bitmapToStitchIn.Height != targetHeight
                ? bitmapToStitchIn.Resize(new SKSizeI(targetWidth, targetHeight), new SKSamplingOptions(SKCubicResampler.Mitchell))
                : bitmapToStitchIn;

            if (toStitch != null)
            {
                using var ownedToStitch = !ReferenceEquals(toStitch, bitmapToStitchIn)
                    ? toStitch
                    : null;
                var source = new SKRect(0, 0, toStitch.Width, toStitch.Height);

                if (!blendInfo.HasFeather)
                {
                    using var image = SKImage.FromBitmap(toStitch);
                    canvas.DrawImage(image, source, dest, new SKSamplingOptions(SKCubicResampler.Mitchell), paint);
                }
                else
                {
                    var normalizedPercent = BoundingBoxBlendHelper.NormalizeBlendPercent(edgeBlendPercent);
                    var maskFeatherRadius = (Math.Min(toStitch.Width, toStitch.Height) / 2f) * (float)(normalizedPercent / 100d);

                    using var maskBitmap = createFeatherMaskBitmap(
                        toStitch.Width,
                        toStitch.Height,
                        maskFeatherRadius,
                        blendInfo.FeatherLeft,
                        blendInfo.FeatherTop,
                        blendInfo.FeatherRight,
                        blendInfo.FeatherBottom);

                    using var featheredPatch = new SKBitmap(new SKImageInfo(
                        toStitch.Width,
                        toStitch.Height,
                        SKColorType.Rgba8888,
                        SKAlphaType.Premul,
                        toStitch.ColorSpace));
                    using (var patchCanvas = new SKCanvas(featheredPatch))
                    {
                        patchCanvas.Clear(SKColors.Transparent);
                        patchCanvas.DrawBitmap(toStitch, 0, 0, SKSamplingOptions.Default, null);

                        using var maskPaint = new SKPaint
                        {
                            BlendMode = SKBlendMode.DstIn,
                        };
                        patchCanvas.DrawBitmap(maskBitmap, 0, 0, SKSamplingOptions.Default, maskPaint);
                    }

                    var isPixelAligned =
                        Math.Abs(dest.Width - toStitch.Width) < 0.001f &&
                        Math.Abs(dest.Height - toStitch.Height) < 0.001f &&
                        Math.Abs(dest.Left - MathF.Round(dest.Left)) < 0.001f &&
                        Math.Abs(dest.Top - MathF.Round(dest.Top)) < 0.001f;
                    var sampling = isPixelAligned
                        ? SKSamplingOptions.Default
                        : new SKSamplingOptions(SKCubicResampler.Mitchell);

                    using var featheredImage = SKImage.FromBitmap(featheredPatch);
                    canvas.DrawImage(featheredImage, source, dest, sampling, paint);
                }
            }
        }

        return resultBitmap;
    }

    private static SKBitmap createFeatherMaskBitmap(
        int width,
        int height,
        float featherRadius,
        bool featherLeft,
        bool featherTop,
        bool featherRight,
        bool featherBottom)
    {
        var rampX = BoundingBoxBlendHelper.BuildAxisRamp(width, featherRadius, featherLeft, featherRight);
        var rampY = BoundingBoxBlendHelper.BuildAxisRamp(height, featherRadius, featherTop, featherBottom);

        var maskBitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);
        var maskPixels = MemoryMarshal.Cast<byte, SKColor>(maskBitmap.GetPixelSpan());

        for (var y = 0; y < height; y++)
        {
            var yFactor = rampY[y];
            var rowOffset = y * width;

            for (var x = 0; x < width; x++)
            {
                var alpha = (byte)Math.Round(255f * rampX[x] * yFactor);
                maskPixels[rowOffset + x] = new SKColor(alpha, alpha, alpha, alpha);
            }
        }

        return maskBitmap;
    }
}
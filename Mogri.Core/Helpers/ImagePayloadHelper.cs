using Mogri.Models;
using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Builds encoded image payloads for workflow and navigation handoff.
/// </summary>
public static class ImagePayloadHelper
{
    private const string DefaultContentType = "image/png";

    public static string? CreateImageDataString(SKBitmap? bitmap, string? contentType = DefaultContentType)
    {
        if (bitmap == null)
        {
            return null;
        }

        using var data = bitmap.Encode(SKEncodedImageFormat.Png, 100);
        if (data == null || data.Size == 0)
        {
            return null;
        }

        var normalizedType = normalizeContentType(contentType);
        const string dataPrefix = "data:";
        const string base64Marker = ";base64,";
        var prefixLength = dataPrefix.Length + normalizedType.Length + base64Marker.Length;
        var base64Length = ((checked((int)data.Size) + 2) / 3) * 4;

        return string.Create(prefixLength + base64Length, (normalizedType, data), static (chars, state) =>
        {
            var offset = 0;
            dataPrefix.AsSpan().CopyTo(chars);
            offset += dataPrefix.Length;

            state.normalizedType.AsSpan().CopyTo(chars[offset..]);
            offset += state.normalizedType.Length;

            base64Marker.AsSpan().CopyTo(chars[offset..]);
            offset += base64Marker.Length;

            Convert.TryToBase64Chars(state.data.AsSpan(), chars[offset..], out _);
        });
    }

    public static string? CreateThumbnailString(SKBitmap? bitmap, string? contentType = DefaultContentType, int width = 256, int height = 256)
    {
        var thumbnailBitmap = GetResizedBitmap(bitmap, width, height, forceExactSize: false, filterImage: false, onlyIfLarger: true);

        using var ownedThumbnailBitmap = thumbnailBitmap != null && !ReferenceEquals(thumbnailBitmap, bitmap)
            ? thumbnailBitmap
            : null;

        return CreateImageDataString(thumbnailBitmap, contentType);
    }

    public static SKBitmap? GetResizedBitmap(SKBitmap? bitmap, int width, int height, bool forceExactSize = false, bool filterImage = false, bool onlyIfLarger = false)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return null;
        }

        if (forceExactSize)
        {
            return resizeBitmap(bitmap, width, height, filterImage);
        }

        if (bitmap.Width == width &&
            bitmap.Height == height)
        {
            return bitmap;
        }

        if (onlyIfLarger &&
            bitmap.Width < width &&
            bitmap.Height < height)
        {
            return bitmap;
        }

        var landscape = bitmap.Width > bitmap.Height;

        var bitmapRatio = landscape
            ? bitmap.Width / (float)bitmap.Height
            : bitmap.Height / (float)bitmap.Width;

        var targetWidth = 0;
        var targetHeight = 0;

        if (landscape)
        {
            targetWidth = Math.Max(1, width);
            targetHeight = Math.Max(1, (int)(targetWidth / bitmapRatio));
        }
        else
        {
            targetHeight = Math.Max(1, height);
            targetWidth = Math.Max(1, (int)(targetHeight / bitmapRatio));
        }

        return resizeBitmap(bitmap, targetWidth, targetHeight, filterImage);
    }

    public static ImageTransferPayload? CreateConstrainedPayload(SKBitmap? bitmap, string? contentType = DefaultContentType)
    {
        if (bitmap == null)
        {
            return null;
        }

        var imageDataString = CreateImageDataString(bitmap, contentType);
        if (string.IsNullOrEmpty(imageDataString))
        {
            return null;
        }

        var constrainedDimensions = MathHelper.GetAspectCorrectConstrainedDimensions(bitmap.Width, bitmap.Height, 0, 0, MathHelper.DimensionConstraint.ClosestMatch);

        return new ImageTransferPayload(
            constrainedDimensions.Width,
            constrainedDimensions.Height,
            imageDataString,
            CreateThumbnailString(bitmap, contentType));
    }

    public static ImageTransferPayload? CreateFixedPayload(SKBitmap? bitmap, double width, double height, string? contentType = DefaultContentType)
    {
        if (bitmap == null)
        {
            return null;
        }

        var imageDataString = CreateImageDataString(bitmap, contentType);
        if (string.IsNullOrEmpty(imageDataString))
        {
            return null;
        }

        return new ImageTransferPayload(
            width,
            height,
            imageDataString,
            CreateThumbnailString(bitmap, contentType));
    }

    public static bool HasVisiblePixels(SKBitmap? bitmap)
    {
        if (bitmap == null || bitmap.Width <= 0 || bitmap.Height <= 0)
        {
            return false;
        }

        var pixels = bitmap.GetPixelSpan();
        if (pixels.IsEmpty)
        {
            return false;
        }

        var width = bitmap.Width;
        var height = bitmap.Height;
        var rowBytes = bitmap.RowBytes;

        if (bitmap.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
        {
            for (var y = 0; y < height; y++)
            {
                var rowStart = y * rowBytes;
                var rowEnd = rowStart + (width * 4);
                for (var i = rowStart + 3; i < rowEnd; i += 4)
                {
                    if (pixels[i] > 0)
                    {
                        return true;
                    }
                }
            }

            return false;
        }

        if (bitmap.ColorType == SKColorType.Alpha8)
        {
            if (rowBytes == width)
            {
                return pixels.IndexOfAnyExcept((byte)0) >= 0;
            }

            for (var y = 0; y < height; y++)
            {
                if (pixels.Slice(y * rowBytes, width).IndexOfAnyExcept((byte)0) >= 0)
                {
                    return true;
                }
            }

            return false;
        }

        for (var row = 0; row < height; row++)
        {
            for (var col = 0; col < width; col++)
            {
                if (bitmap.GetPixel(col, row).Alpha > 0)
                {
                    return true;
                }
            }
        }

        return false;
    }

    private static SKBitmap resizeBitmap(SKBitmap bitmap, int width, int height, bool filterImage)
    {
        return bitmap.Resize(new SKSizeI(Math.Max(1, width), Math.Max(1, height)), filterImage
            ? new SKSamplingOptions(SKCubicResampler.Mitchell)
            : new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));
    }

    private static string normalizeContentType(string? contentType)
    {
        return string.IsNullOrWhiteSpace(contentType)
            ? DefaultContentType
            : contentType;
    }
}
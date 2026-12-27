using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

using Microsoft.Extensions.Logging;

namespace Mogri.Services;

public class ImageService : IImageService
{
    private readonly ILogger<ImageService> _logger;

    public ImageService(ILogger<ImageService> logger)
    {
        _logger = logger;
    }

    public Task<MemoryStream?> GetStreamFromContentTypeStringAsync(string? imageString, CancellationToken token)
    {
        if (string.IsNullOrEmpty(imageString))
        {
            return Task.FromResult<MemoryStream?>(null);
        }

        var base64Span = extractBase64Span(imageString);

        try
        {
            var maxDecodedLength = ((base64Span.Length + 3) / 4) * 3;
            var imageBytes = maxDecodedLength == 0 ? Array.Empty<byte>() : new byte[maxDecodedLength];
            if (!Convert.TryFromBase64Chars(base64Span, imageBytes, out var bytesWritten))
            {
                _logger.LogError("Failed to convert base64 image string to stream: invalid base64 payload");
                return Task.FromResult<MemoryStream?>(null);
            }

            if (token.IsCancellationRequested)
            {
                return Task.FromResult<MemoryStream?>(null);
            }

            return Task.FromResult<MemoryStream?>(new MemoryStream(imageBytes, 0, bytesWritten, writable: true, publiclyVisible: true));
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to convert base64 image string to stream");
        }

        return Task.FromResult<MemoryStream?>(null);
    }

    private static ReadOnlySpan<char> extractBase64Span(string imageString)
    {
        const string dataPrefix = "data:";
        const string base64Marker = ";base64,";

        if (imageString.StartsWith(dataPrefix, StringComparison.Ordinal))
        {
            var markerIndex = imageString.IndexOf(base64Marker, dataPrefix.Length, StringComparison.Ordinal);
            if (markerIndex >= dataPrefix.Length)
            {
                var isValidMime = true;
                for (var i = dataPrefix.Length; i < markerIndex; i++)
                {
                    var ch = imageString[i];
                    if (!char.IsLetterOrDigit(ch) && ch != '_' && ch != '/')
                    {
                        isValidMime = false;
                        break;
                    }
                }

                var dataStart = markerIndex + base64Marker.Length;
                if (isValidMime && dataStart < imageString.Length)
                {
                    return imageString.AsSpan(dataStart);
                }
            }
        }

        return imageString.AsSpan();
    }

    public async Task<ImageSource?> GetImageSourceFromContentTypeStringAsync(string? imageString, CancellationToken token)
    {
        using var stream = await GetStreamFromContentTypeStringAsync(imageString, token);

        if (stream == null || token.IsCancellationRequested)
        {
            return null;
        }

        var bitmap = GetSkBitmapFromStream(stream);
        if (bitmap != null)
        {
            return new SkiaSharp.Views.Maui.Controls.SKBitmapImageSource
            {
                Bitmap = bitmap
            };
        }

        return null;
    }

    public SKBitmap? GetSkBitmapFromStream(Stream? stream)
    {
        if (stream == null)
        {
            return null;
        }

        try
        {
            // Instead of a simple SKBitmap.Decode() call, we're using a codec and SKImageInfo with Unpremul for the
            // AlphaType to preserve masked image pixel data

            using var codec = SKCodec.Create(stream);
            if (codec == null)
            {
                return null;
            }

            var info = new SKImageInfo
            {
                AlphaType = SKAlphaType.Unpremul,
                ColorSpace = codec.Info.ColorSpace,
                ColorType = codec.Info.ColorType,
                Height = codec.Info.Height,
                Width = codec.Info.Width,
            };

            return SKBitmap.Decode(codec, info);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to decode SKBitmap from stream");
            return null;
        }
    }

    public (int Width, int Height)? GetImageDimensionsFromStream(Stream? stream)
    {
        if (stream == null)
        {
            return null;
        }

        try
        {
            using var codec = SKCodec.Create(stream);
            return codec == null
                ? null
                : (codec.Info.Width, codec.Info.Height);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to read image dimensions from stream");
            return null;
        }
    }

    public SKBitmap? GetResizedSKBitmap(SKBitmap? bitmap, int width, int height, bool forceExactSize = false, bool filterImage = false, bool onlyIfLarger = false)
    {
        if (bitmap == null)
        {
            return null;
        }

        try
        {
            return ImagePayloadHelper.GetResizedBitmap(bitmap, width, height, forceExactSize, filterImage, onlyIfLarger);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to resize SKBitmap");
        }

        return null;
    }

    public (byte[]? Bytes, int ActualWidth, int ActualHeight) GetResizedImageStreamBytes(Stream? stream, int width, int height, bool forceExactSize = false, bool filterImage = false, bool onlyIfLarger = false)
    {
        try
        {
            using var bitmap = GetSkBitmapFromStream(stream);

            if (bitmap == null)
            {
                return (null, 0, 0);
            }

            var resizedBitmap = GetResizedSKBitmap(bitmap, width, height, forceExactSize, filterImage, onlyIfLarger);
            using var ownedResizedBitmap = resizedBitmap != null && !ReferenceEquals(resizedBitmap, bitmap)
                ? resizedBitmap
                : null;

            if (resizedBitmap == null)
            {
                return (null, 0, 0);
            }

            using (var memStream = new MemoryStream())
            {
                using (var skiaStream = new SKManagedWStream(memStream))
                {
                    resizedBitmap.Encode(skiaStream, SKEncodedImageFormat.Png, 100);

                    memStream.Seek(0, SeekOrigin.Begin);
                    return (memStream.ToArray(), resizedBitmap.Width, resizedBitmap.Height);
                }
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get resized image stream bytes");
        }

        return (null, 0, 0);
    }

    public byte[]? CreateJpegThumbnailBytes(
        Stream? stream,
        int width = HistoryThumbnailHelper.DefaultThumbnailSize,
        int height = HistoryThumbnailHelper.DefaultThumbnailSize,
        int quality = HistoryThumbnailHelper.DefaultJpegQuality)
    {
        try
        {
            if (stream == null)
            {
                return null;
            }

            if (stream.CanSeek && stream.Position != 0)
            {
                stream.Seek(0, SeekOrigin.Begin);
            }

            using var bitmap = GetSkBitmapFromStream(stream);
            if (bitmap == null)
            {
                return null;
            }

            var resizedBitmap = GetResizedSKBitmap(bitmap, width, height, forceExactSize: false, filterImage: true, onlyIfLarger: true);
            using var ownedResizedBitmap = resizedBitmap != null && !ReferenceEquals(resizedBitmap, bitmap)
                ? resizedBitmap
                : null;

            if (resizedBitmap == null)
            {
                return null;
            }

            using var data = resizedBitmap.Encode(SKEncodedImageFormat.Jpeg, quality);
            return data?.ToArray();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to create JPEG thumbnail bytes");
            return null;
        }
    }

    public string? GetThumbnailString(Stream? stream, string contentType, int width = 256, int height = 256)
    {
        try
        {
            if (stream == null) return null;
            stream.Seek(0, SeekOrigin.Begin);
            using var bitmap = GetSkBitmapFromStream(stream);

            if (bitmap == null)
            {
                return null;
            }

            return GetThumbnailString(bitmap, contentType, width, height);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get thumbnail string from stream");
        }

        return null;
    }

    public string? GetThumbnailString(SKBitmap? bitmap, string contentType, int width = 256, int height = 256)
    {
        try
        {
            return ImagePayloadHelper.CreateThumbnailString(bitmap, contentType, width, height);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Failed to get thumbnail string from bitmap");
        }

        return null;
    }

    public List<Color>? ExtractColorPalette(SKBitmap? bitmap, int targetNumber = ColorPaletteHelper.DefaultTargetCount)
    {
        if (bitmap == null)
        {
            return null;
        }

        const int maxSize = 128;

        var smallBitmap = GetResizedSKBitmap(bitmap, maxSize, maxSize, false, false, false);

        if (smallBitmap == null)
        {
            return null;
        }

        using var ownedSmallBitmap = !ReferenceEquals(smallBitmap, bitmap)
            ? smallBitmap
            : null;

        var palette = ColorPaletteHelper.ExtractPalette(smallBitmap, targetNumber);
        return palette.Select(color => new Color(color.Red, color.Green, color.Blue)).ToList();
    }
}

using Microsoft.Extensions.Logging.Abstractions;
using Mogri.Services;
using SkiaSharp;
using SkiaSharp.Views.Maui.Controls;
using Xunit;

namespace Mogri.Tests.Services;

public class ImageServiceTests
{
    [Fact]
    public async Task GetStreamFromContentTypeStringAsync_WithDataUriPrefix_DecodesExactPayload()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        var expectedBytes = new byte[] { 10, 20, 30, 40, 50 };
        var dataUri = $"data:image/png;base64,{Convert.ToBase64String(expectedBytes)}";

        // Act
        using var stream = await service.GetStreamFromContentTypeStringAsync(dataUri, CancellationToken.None);

        // Assert
        Assert.NotNull(stream);
        Assert.Equal(expectedBytes, stream!.ToArray());
    }

    [Fact]
    public async Task GetStreamFromContentTypeStringAsync_WithRawBase64_DecodesExactPayload()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        var expectedBytes = new byte[] { 1, 2, 3, 4 };
        var rawBase64 = Convert.ToBase64String(expectedBytes);

        // Act
        using var stream = await service.GetStreamFromContentTypeStringAsync(rawBase64, CancellationToken.None);

        // Assert
        Assert.NotNull(stream);
        Assert.Equal(expectedBytes, stream!.ToArray());
    }

    [Fact]
    public async Task GetStreamFromContentTypeStringAsync_WithEmptyMimeDataUri_DecodesExactPayload()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        var expectedBytes = new byte[] { 9, 8, 7 };
        var dataUri = $"data:;base64,{Convert.ToBase64String(expectedBytes)}";

        // Act
        using var stream = await service.GetStreamFromContentTypeStringAsync(dataUri, CancellationToken.None);

        // Assert
        Assert.NotNull(stream);
        Assert.Equal(expectedBytes, stream!.ToArray());
    }

    [Fact]
    public async Task GetStreamFromContentTypeStringAsync_WithInvalidBase64_ReturnsNull()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);

        // Act
        using var stream = await service.GetStreamFromContentTypeStringAsync("data:image/png;base64,!!!invalid!!!", CancellationToken.None);

        // Assert
        Assert.Null(stream);
    }

    [Fact]
    public async Task GetImageSourceFromContentTypeStringAsync_WithValidPng_ReturnsSkBitmapImageSource()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        using var bitmap = new SKBitmap(4, 4);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var dataUri = $"data:image/png;base64,{Convert.ToBase64String(data.ToArray())}";

        // Act
        var source = await service.GetImageSourceFromContentTypeStringAsync(dataUri, CancellationToken.None);

        // Assert
        var skSource = Assert.IsType<SKBitmapImageSource>(source);
        Assert.NotNull(skSource.Bitmap);
        Assert.Equal(4, skSource.Bitmap!.Width);
        skSource.Bitmap.Dispose();
    }

    [Fact]
    public void GetThumbnailString_FromStream_ReturnsValidDataUri()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        using var bitmap = new SKBitmap(32, 32);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(data.ToArray());

        // Act
        var thumbnail = service.GetThumbnailString(stream, "image/png", 16, 16);

        // Assert
        Assert.NotNull(thumbnail);
        Assert.StartsWith("data:image/png;base64,", thumbnail);
    }

    [Fact]
    public void CreateJpegThumbnailBytes_WithValidPng_ReturnsResizedJpegBytes()
    {
        // Arrange
        var service = new ImageService(NullLogger<ImageService>.Instance);
        using var bitmap = new SKBitmap(512, 256);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.CornflowerBlue);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        using var stream = new MemoryStream(data.ToArray());

        // Act
        var jpegBytes = service.CreateJpegThumbnailBytes(stream, 256, 256, 85);

        // Assert
        Assert.NotNull(jpegBytes);
        Assert.True(jpegBytes!.Length > 2);
        Assert.Equal(0xFF, jpegBytes[0]);
        Assert.Equal(0xD8, jpegBytes[1]);
        using var decoded = SKBitmap.Decode(jpegBytes);
        Assert.NotNull(decoded);
        Assert.Equal(256, decoded!.Width);
        Assert.Equal(128, decoded.Height);
    }
}

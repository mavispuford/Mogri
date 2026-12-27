using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ImagePayloadHelperTests
{
    [Fact]
    public void CreateImageDataString_WithBlankContentType_UsesDefaultPngContentType()
    {
        // Arrange
        using var bitmap = CreateBitmap(8, 8, SKColors.CadetBlue);

        // Act
        var imageDataString = ImagePayloadHelper.CreateImageDataString(bitmap, string.Empty);

        // Assert
        Assert.StartsWith("data:image/png;base64,", imageDataString);
    }

    [Fact]
    public void CreateConstrainedPayload_WithOversizedBitmap_ReturnsEncodedImageAndConstrainedDimensions()
    {
        // Arrange
        using var bitmap = CreateBitmap(3000, 1500, SKColors.CadetBlue);

        // Act
        var payload = ImagePayloadHelper.CreateConstrainedPayload(bitmap);

        // Assert
        Assert.NotNull(payload);
        Assert.Equal(2048d, payload!.Width);
        Assert.Equal(1024d, payload.Height);
        Assert.StartsWith("data:image/png;base64,", payload.ImageDataString);
        Assert.StartsWith("data:image/png;base64,", payload.ThumbnailString);

        using var thumbnailBitmap = DecodeDataString(payload.ThumbnailString);
        Assert.NotNull(thumbnailBitmap);
        Assert.Equal(256, thumbnailBitmap!.Width);
        Assert.Equal(128, thumbnailBitmap.Height);
    }

    [Fact]
    public void CreateConstrainedPayload_WithInBoundsBitmap_PreservesDimensionsAndDoesNotUpscaleThumbnail()
    {
        // Arrange
        using var bitmap = CreateBitmap(128, 64, SKColors.CadetBlue);

        // Act
        var payload = ImagePayloadHelper.CreateConstrainedPayload(bitmap);

        // Assert
        Assert.NotNull(payload);
        Assert.Equal(128d, payload!.Width);
        Assert.Equal(64d, payload.Height);

        using var thumbnailBitmap = DecodeDataString(payload.ThumbnailString);
        Assert.NotNull(thumbnailBitmap);
        Assert.Equal(128, thumbnailBitmap!.Width);
        Assert.Equal(64, thumbnailBitmap.Height);
    }

    [Fact]
    public void CreateFixedPayload_WithBitmap_ReturnsProvidedDimensions()
    {
        // Arrange
        using var bitmap = CreateBitmap(512, 512, SKColors.Orange);

        // Act
        var payload = ImagePayloadHelper.CreateFixedPayload(bitmap, 768d, 768d);

        // Assert
        Assert.NotNull(payload);
        Assert.Equal(768d, payload!.Width);
        Assert.Equal(768d, payload.Height);
        Assert.StartsWith("data:image/png;base64,", payload.ImageDataString);
    }

    [Fact]
    public void HasVisiblePixels_WithOpaquePixel_ReturnsTrue()
    {
        // Arrange
        using var bitmap = CreateBitmap(2, 2, SKColors.Transparent);
        bitmap.SetPixel(1, 1, SKColors.Orange);

        // Act
        var hasVisiblePixels = ImagePayloadHelper.HasVisiblePixels(bitmap);

        // Assert
        Assert.True(hasVisiblePixels);
    }

    [Fact]
    public void HasVisiblePixels_WithTransparentBitmap_ReturnsFalse()
    {
        // Arrange
        using var bitmap = CreateBitmap(2, 2, SKColors.Transparent);

        // Act
        var hasVisiblePixels = ImagePayloadHelper.HasVisiblePixels(bitmap);

        // Assert
        Assert.False(hasVisiblePixels);
    }

    [Theory]
    [InlineData(SKColorType.Rgba8888)]
    [InlineData(SKColorType.Bgra8888)]
    public void HasVisiblePixels_WithUnpremulTransparentNonZeroRgb_ReturnsFalse(SKColorType colorType)
    {
        // Arrange
        using var bitmap = new SKBitmap(4, 4, colorType, SKAlphaType.Unpremul);
        bitmap.Erase(new SKColor(255, 128, 64, 0));

        // Act
        var hasVisiblePixels = ImagePayloadHelper.HasVisiblePixels(bitmap);

        // Assert
        Assert.False(hasVisiblePixels);
    }

    [Fact]
    public void HasVisiblePixels_WithAlpha8Bitmap_DetectsVisiblePixel()
    {
        // Arrange
        using var transparent = new SKBitmap(4, 4, SKColorType.Alpha8, SKAlphaType.Premul);
        transparent.Erase(new SKColor(0, 0, 0, 0));
        using var visible = new SKBitmap(4, 4, SKColorType.Alpha8, SKAlphaType.Premul);
        visible.Erase(new SKColor(0, 0, 0, 0));
        visible.SetPixel(3, 2, new SKColor(0, 0, 0, 128));

        // Act & Assert
        Assert.False(ImagePayloadHelper.HasVisiblePixels(transparent));
        Assert.True(ImagePayloadHelper.HasVisiblePixels(visible));
    }

    [Fact]
    public void CreateImageDataString_RoundTripsExactBitmapDimensionsAndColor()
    {
        // Arrange
        using var bitmap = CreateBitmap(6, 4, new SKColor(12, 120, 220, 255));

        // Act
        var imageDataString = ImagePayloadHelper.CreateImageDataString(bitmap, "image/png");
        using var decoded = DecodeDataString(imageDataString);

        // Assert
        Assert.NotNull(decoded);
        Assert.Equal(6, decoded!.Width);
        Assert.Equal(4, decoded.Height);
        Assert.Equal(new SKColor(12, 120, 220, 255), decoded.GetPixel(2, 2));
    }

    [Theory]
    [InlineData(4000, 1, 256, 256, 256, 1)]
    [InlineData(1, 4000, 256, 256, 1, 256)]
    public void GetResizedBitmap_ExtremeAspectRatio_ClampsMinimumDimensionToOne(
        int sourceWidth,
        int sourceHeight,
        int maxWidth,
        int maxHeight,
        int expectedWidth,
        int expectedHeight)
    {
        // Arrange
        using var bitmap = CreateBitmap(sourceWidth, sourceHeight, SKColors.CadetBlue);

        // Act
        using var resized = ImagePayloadHelper.GetResizedBitmap(bitmap, maxWidth, maxHeight, forceExactSize: false, filterImage: false, onlyIfLarger: true);

        // Assert
        Assert.NotNull(resized);
        Assert.Equal(expectedWidth, resized!.Width);
        Assert.Equal(expectedHeight, resized.Height);
    }

    private static SKBitmap CreateBitmap(int width, int height, SKColor fillColor)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Unpremul);

        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(fillColor);

        return bitmap;
    }

    private static SKBitmap? DecodeDataString(string? imageDataString)
    {
        if (string.IsNullOrWhiteSpace(imageDataString))
        {
            return null;
        }

        var match = Constants.ImageDataRegex.Match(imageDataString);
        if (!match.Success)
        {
            return null;
        }

        var bytes = Convert.FromBase64String(match.Groups[Constants.ImageDataCaptureGroupData].Value);
        return SKBitmap.Decode(bytes);
    }
}
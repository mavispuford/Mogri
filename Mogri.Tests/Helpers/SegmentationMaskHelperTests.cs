using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public sealed class SegmentationMaskHelperTests
{
    [Fact]
    public void InvertMask_WithRgba8888Mask_InvertsTransparentAndOpaquePixels()
    {
        // Arrange
        using var source = new SKBitmap(2, 1, SKColorType.Rgba8888, SKAlphaType.Premul);
        source.SetPixel(0, 0, SKColors.Transparent);
        source.SetPixel(1, 0, SKColors.Blue);

        // Act
        using var inverted = SegmentationMaskHelper.InvertMask(source, SKColors.Red);

        // Assert
        Assert.Equal(SKColors.Red, inverted.GetPixel(0, 0));
        Assert.Equal((byte)0, inverted.GetPixel(1, 0).Alpha);
    }

    [Fact]
    public void InvertMask_WithBgra8888Mask_PreservesRedChannelWithoutSwappingToBlue()
    {
        // Arrange
        using var source = new SKBitmap(2, 1, SKColorType.Bgra8888, SKAlphaType.Premul);
        source.SetPixel(0, 0, SKColors.Transparent);
        source.SetPixel(1, 0, SKColors.Green);

        // Act
        using var inverted = SegmentationMaskHelper.InvertMask(source, SKColors.Red);

        // Assert
        var pixel = inverted.GetPixel(0, 0);
        Assert.Equal((byte)255, pixel.Red);
        Assert.Equal((byte)0, pixel.Green);
        Assert.Equal((byte)0, pixel.Blue);
        Assert.Equal((byte)255, pixel.Alpha);
        Assert.Equal((byte)0, inverted.GetPixel(1, 0).Alpha);
    }

    [Fact]
    public void InvertMask_WithNonRgbaBgraFormat_FallsBackAndInvertsCorrectly()
    {
        // Arrange
        using var source = new SKBitmap(2, 1, SKColorType.RgbaF16, SKAlphaType.Premul);
        source.SetPixel(0, 0, SKColors.Transparent);
        source.SetPixel(1, 0, SKColors.Blue);

        // Act
        using var inverted = SegmentationMaskHelper.InvertMask(source, SKColors.Red);

        // Assert
        Assert.Equal(SKColors.Red, inverted.GetPixel(0, 0));
        Assert.Equal((byte)0, inverted.GetPixel(1, 0).Alpha);
    }

    [Fact]
    public void InvertMask_WithNullMask_ThrowsArgumentNullException()
    {
        // Arrange
        SKBitmap? source = null;

        // Act & Assert
        Assert.Throws<ArgumentNullException>(() => SegmentationMaskHelper.InvertMask(source!, SKColors.Red));
    }
}

using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public sealed class AotGanPostProcessHelperTests
{
    [Fact]
    public void CreateOutputBitmap_WithZeroToOneBgrOutput_ConvertsToRgbaCorrectly()
    {
        // Arrange
        // 2x1 planar BGR: pixel 0 = (B=1, G=0, R=0) -> Blue, pixel 1 = (B=0, G=0.5, R=1) -> Orange-Red
        float[] output =
        [
            1.0f, 0.0f,   // B
            0.0f, 0.5f,   // G
            0.0f, 1.0f    // R
        ];

        // Act
        using var bitmap = AotGanPostProcessHelper.CreateOutputBitmap(output, 2, 1);

        // Assert
        Assert.Equal(new SKColor(0, 0, 255, 255), bitmap.GetPixel(0, 0));
        Assert.Equal(new SKColor(255, 127, 0, 255), bitmap.GetPixel(1, 0));
    }

    [Fact]
    public void CreateOutputBitmap_WithMinusOneToOneBgrOutput_DenormalizesAndConvertsToRgba()
    {
        // Arrange
        // 2x1 planar BGR in [-1, 1]: pixel 0 = (B=1, G=-1, R=-1) -> Blue, pixel 1 = (B=-1, G=0, R=1) -> Orange-Red
        float[] output =
        [
            1.0f, -1.0f,  // B
            -1.0f, 0.0f,  // G
            -1.0f, 1.0f   // R
        ];

        // Act
        using var bitmap = AotGanPostProcessHelper.CreateOutputBitmap(output, 2, 1);

        // Assert
        Assert.Equal(new SKColor(0, 0, 255, 255), bitmap.GetPixel(0, 0));
        Assert.Equal(new SKColor(255, 127, 0, 255), bitmap.GetPixel(1, 0));
    }

    [Fact]
    public void CreateOutputBitmap_WithOutOfRangeValues_ClampsToByteBounds()
    {
        // Arrange
        // Triggers [-1, 1] path because min < -1 and max > 1
        float[] output =
        [
            -2.0f, // B -> clamped to 0
            0.0f,  // G -> 127
            2.0f   // R -> clamped to 255
        ];

        // Act
        using var bitmap = AotGanPostProcessHelper.CreateOutputBitmap(output, 1, 1);

        // Assert
        Assert.Equal(new SKColor(255, 127, 0, 255), bitmap.GetPixel(0, 0));
    }

    [Fact]
    public void CreateOutputBitmap_WithTooShortSpan_ThrowsArgumentException()
    {
        // Arrange
        float[] output = [0.0f, 0.5f, 1.0f];

        // Act & Assert
        Assert.Throws<ArgumentException>(() => AotGanPostProcessHelper.CreateOutputBitmap(output, 2, 1));
    }
}

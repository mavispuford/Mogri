using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class MaskHelperTests
{
    [Fact]
    public void CreateMaskBitmapShaderLines_WithOpaqueColor_ReturnsShaderThatPaintsVisiblePixels()
    {
        // Arrange
        using var bitmap = new SKBitmap(5, 5, SKColorType.Rgba8888, SKAlphaType.Premul);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(SKColors.Transparent);

        // Act
        using var shader = MaskHelper.CreateMaskBitmapShaderLines(SKColors.Red);
        using var paint = new SKPaint { Shader = shader };
        canvas.DrawRect(0, 0, 5, 5, paint);

        // Assert
        Assert.NotNull(shader);
        Assert.True(bitmap.GetPixel(0, 2).Alpha > 0);
        Assert.True(bitmap.GetPixel(0, 0).Alpha > 0);
    }
}

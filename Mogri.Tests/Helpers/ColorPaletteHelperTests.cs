using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ColorPaletteHelperTests
{
    [Fact]
    public void ExtractPalette_NullBitmapOrZeroTarget_ReturnsEmptyList()
    {
        // Arrange
        using var bitmap = new SKBitmap(4, 4);
        bitmap.Erase(SKColors.Red);

        // Act
        var nullResult = ColorPaletteHelper.ExtractPalette(null);
        var zeroTargetResult = ColorPaletteHelper.ExtractPalette(bitmap, targetNumber: 0);

        // Assert
        Assert.Empty(nullResult);
        Assert.Empty(zeroTargetResult);
    }

    [Fact]
    public void ExtractPalette_SimpleFourColorImage_KeepsAllFourColors()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 8);
        FillRect(bitmap, 0, 0, 4, 4, new SKColor(220, 40, 40));
        FillRect(bitmap, 4, 0, 4, 4, new SKColor(40, 180, 60));
        FillRect(bitmap, 0, 4, 4, 4, new SKColor(40, 90, 220));
        FillRect(bitmap, 4, 4, 4, 4, new SKColor(250, 250, 250));

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        Assert.Equal(4, palette.Count);
        Assert.Contains(new SKColor(220, 40, 40), palette);
        Assert.Contains(new SKColor(40, 180, 60), palette);
        Assert.Contains(new SKColor(40, 90, 220), palette);
        Assert.Contains(new SKColor(250, 250, 250), palette);
    }

    [Fact]
    public void ExtractPalette_SimpleImageWithRareFringePixels_PrioritizesDominantColors()
    {
        // Arrange
        using var bitmap = new SKBitmap(12, 12);
        var dominantRed = new SKColor(200, 30, 30);
        var dominantBlue = new SKColor(30, 80, 200);
        var dominantCream = new SKColor(245, 240, 225);

        FillRect(bitmap, 0, 0, 12, 4, dominantRed);
        FillRect(bitmap, 0, 4, 12, 4, dominantBlue);
        FillRect(bitmap, 0, 8, 12, 4, dominantCream);

        // Place rare near-duplicate fringe pixels at (0,0), (1,0), (2,0)
        bitmap.SetPixel(0, 0, new SKColor(204, 34, 34));
        bitmap.SetPixel(1, 0, new SKColor(196, 28, 32));
        bitmap.SetPixel(2, 0, new SKColor(34, 83, 198));

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        Assert.Equal(3, palette.Count);
        Assert.Contains(dominantRed, palette);
        Assert.Contains(dominantBlue, palette);
        Assert.Contains(dominantCream, palette);
    }

    [Theory]
    [InlineData(24)]
    [InlineData(12)]
    public void ExtractPalette_RichMultiColorImage_CapsAtTargetNumber(int targetCount)
    {
        // Arrange
        using var bitmap = CreateGradientBitmap(64, 64);

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap, targetCount);

        // Assert
        Assert.NotEmpty(palette);
        Assert.True(palette.Count <= targetCount);
        Assert.Equal(palette.Count, palette.Distinct().Count());
    }

    [Fact]
    public void ExtractPalette_WithTransparentPixels_IgnoresTransparentBackground()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 8);
        bitmap.Erase(new SKColor(0, 0, 0, 0));
        FillRect(bitmap, 2, 2, 4, 4, new SKColor(255, 180, 0, 255));

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        var onlyColor = Assert.Single(palette);
        Assert.Equal(new SKColor(255, 180, 0), onlyColor);
    }

    [Fact]
    public void ExtractPalette_PremultipliedSemiTransparentBitmap_UnpremultipliesRgb()
    {
        // Arrange: SKBitmap.Erase takes straight SKColor and stores premultiplied bytes in Premul bitmaps
        using var bitmap = new SKBitmap(new SKImageInfo(4, 4, SKColorType.Rgba8888, SKAlphaType.Premul));
        bitmap.Erase(new SKColor(200, 100, 50, 128));

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        var onlyColor = Assert.Single(palette);
        Assert.InRange(onlyColor.Red, 196, 204);
        Assert.InRange(onlyColor.Green, 96, 104);
        Assert.InRange(onlyColor.Blue, 46, 54);
    }

    [Fact]
    public void ExtractPalette_UnallocatedBitmap_ReturnsEmptyWithoutThrowing()
    {
        // Arrange
        using var bitmap = new SKBitmap();

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        Assert.Empty(palette);
    }

    [Fact]
    public void ExtractPalette_Bgra8888Bitmap_PreservesExactChannelOrder()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 8, SKColorType.Bgra8888, SKAlphaType.Premul);
        var red = new SKColor(210, 35, 45, 255);
        var blue = new SKColor(30, 85, 220, 255);
        FillRect(bitmap, 0, 0, 4, 8, red);
        FillRect(bitmap, 4, 0, 4, 8, blue);

        // Act
        var palette = ColorPaletteHelper.ExtractPalette(bitmap);

        // Assert
        Assert.Equal(2, palette.Count);
        Assert.Contains(new SKColor(210, 35, 45), palette);
        Assert.Contains(new SKColor(30, 85, 220), palette);
    }

    private static SKBitmap CreateGradientBitmap(int width, int height)
    {
        var bitmap = new SKBitmap(width, height);
        for (var y = 0; y < height; y++)
        {
            for (var x = 0; x < width; x++)
            {
                var hue = x / (float)(width - 1) * 360f;
                var lightness = 20f + y / (float)(height - 1) * 65f;
                bitmap.SetPixel(x, y, SKColor.FromHsl(hue, 85f, lightness));
            }
        }

        return bitmap;
    }

    private static void FillRect(SKBitmap bitmap, int startX, int startY, int width, int height, SKColor color)
    {
        for (var y = startY; y < startY + height; y++)
        {
            for (var x = startX; x < startX + width; x++)
            {
                bitmap.SetPixel(x, y, color);
            }
        }
    }
}

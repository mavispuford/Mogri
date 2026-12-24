using Mogri.Interfaces.Services;
using Mogri.Services;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Services;

public class CanvasBitmapServiceTests
{
    [Fact]
    public void CreateBlackAndWhiteMask_WithOpaquePixels_ReturnsOpaqueBlackMask()
    {
        // Arrange
        using var bitmap = CreateBitmap(2, 1, SKColors.Transparent);
        bitmap.SetPixel(1, 0, new SKColor(20, 40, 60, 128));
        var service = CreateService();

        // Act
        using var result = service.CreateBlackAndWhiteMask(bitmap);

        // Assert
        Assert.NotNull(result);
        Assert.Equal((byte)0, result!.GetPixel(0, 0).Alpha);
        Assert.Equal(SKColors.Black, result.GetPixel(1, 0));
    }

    [Fact]
    public void CreateMaskBitmapFromSegmentationMask_WithOpaquePixel_ReturnsOpaqueWhitePixel()
    {
        // Arrange
        using var bitmap = CreateBitmap(1, 1, SKColors.Red);
        var service = CreateService();

        // Act
        using var result = service.CreateMaskBitmapFromSegmentationMask(bitmap);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.White, result!.GetPixel(0, 0));
    }

    [Fact]
    public void CreateMaskedBitmap_WithOpaqueMask_OverlaysMaskOnSource()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(1, 1, SKColors.White);
        using var maskBitmap = CreateBitmap(1, 1, SKColors.Black);
        var service = CreateService();

        // Act
        using var result = service.CreateMaskedBitmap(sourceBitmap, maskBitmap);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.Black, result!.GetPixel(0, 0));
    }

    [Fact]
    public void GetCroppedBitmap_WithValidRect_ReturnsExpectedSection()
    {
        // Arrange
        using var bitmap = CreateBitmap(4, 4, SKColors.Transparent);
        bitmap.SetPixel(1, 1, SKColors.Red);
        bitmap.SetPixel(2, 1, SKColors.Green);
        bitmap.SetPixel(1, 2, SKColors.Blue);
        bitmap.SetPixel(2, 2, SKColors.Yellow);
        var service = CreateService();

        // Act
        using var result = service.GetCroppedBitmap(bitmap, new SKRect(1, 1, 3, 3), 1d, 2f);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.Red, result!.GetPixel(0, 0));
        Assert.Equal(SKColors.Green, result.GetPixel(1, 0));
        Assert.Equal(SKColors.Blue, result.GetPixel(0, 1));
        Assert.Equal(SKColors.Yellow, result.GetPixel(1, 1));
    }

    [Fact]
    public void GetCroppedBitmap_WithZeroCropSize_ReturnsOriginalBitmapReference()
    {
        // Arrange
        using var bitmap = CreateBitmap(4, 4, SKColors.CadetBlue);
        var service = CreateService();

        // Act
        var result = service.GetCroppedBitmap(bitmap, new SKRect(1, 1, 3, 3), 1d, 0f);

        // Assert
        Assert.Same(bitmap, result);
    }

    [Fact]
    public void GetCroppedBitmap_WithNegativeOrigin_ClampsToTopLeftEdge()
    {
        // Arrange
        using var bitmap = CreateBitmap(4, 4, SKColors.Blue);
        bitmap.SetPixel(0, 0, SKColors.Red);
        bitmap.SetPixel(1, 0, SKColors.Green);
        var service = CreateService();

        // Act
        using var result = service.GetCroppedBitmap(bitmap, new SKRect(-2, -3, 0, -1), 1d, 2f);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2, result!.Width);
        Assert.Equal(2, result.Height);
        Assert.Equal(SKColors.Red, result.GetPixel(0, 0));
        Assert.Equal(SKColors.Green, result.GetPixel(1, 0));
        Assert.Equal((byte)255, result.GetPixel(1, 1).Alpha);
    }

    [Fact]
    public void GetCroppedBitmap_WithRightBottomOverhang_ClampsInsideBitmapBounds()
    {
        // Arrange
        using var bitmap = CreateBitmap(4, 4, SKColors.Blue);
        bitmap.SetPixel(2, 2, SKColors.Yellow);
        bitmap.SetPixel(3, 3, SKColors.Magenta);
        var service = CreateService();

        // Act
        using var result = service.GetCroppedBitmap(bitmap, new SKRect(3, 3, 5, 5), 1d, 2f);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2, result!.Width);
        Assert.Equal(2, result.Height);
        Assert.Equal(SKColors.Yellow, result.GetPixel(0, 0));
        Assert.Equal(SKColors.Magenta, result.GetPixel(1, 1));
        Assert.Equal((byte)255, result.GetPixel(1, 0).Alpha);
    }

    [Fact]
    public void GetCroppedBitmap_WithOversizedCropSize_ScalesClampedRegionWithoutTransparentBorders()
    {
        // Arrange
        using var bitmap = CreateBitmap(4, 4, SKColors.CadetBlue);
        var service = CreateService();

        // Act
        using var result = service.GetCroppedBitmap(bitmap, new SKRect(-1, -1, 7, 7), 1d, 8f);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(8, result!.Width);
        Assert.Equal(8, result.Height);
        Assert.Equal(SKColors.CadetBlue, result.GetPixel(0, 0));
        Assert.Equal(SKColors.CadetBlue, result.GetPixel(7, 7));
        Assert.Equal(SKColors.CadetBlue, result.GetPixel(4, 4));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithTargetRect_DrawsInsertedBitmapInRect()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(4, 4, SKColors.White);
        using var insertBitmap = CreateBitmap(2, 2, SKColors.Black);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(1, 1, 3, 3), 1d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.White, result!.GetPixel(0, 0));
        Assert.Equal(SKColors.Black, result.GetPixel(1, 1));
        Assert.Equal(SKColors.Black, result.GetPixel(2, 2));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithZeroEdgeBlend_PreservesHardEdges()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.White);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.Black);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 0d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.White, result!.GetPixel(9, 9));
        Assert.Equal(SKColors.Black, result.GetPixel(10, 10));
        Assert.Equal(SKColors.Black, result.GetPixel(29, 29));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithFiftyPercentBlend_FeathersPerimeterAndPreservesCore()
    {
        // Arrange: 20x20 patch at (10,10)-(30,30) -> featherRadius = 5px
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        // Outer perimeter of the stitch rect has ramp == 0 -> stays background black
        Assert.Equal(SKColors.Black, result!.GetPixel(10, 10));
        Assert.Equal(SKColors.Black, result.GetPixel(29, 29));
        // Core interior (>= 5px inside) has ramp == 1 -> full white
        Assert.Equal(SKColors.White, result.GetPixel(20, 20));
        // Monotonic transition along row y=20 from x=10 (black) through feather zone to x=15 (white)
        var p11 = result.GetPixel(11, 20).Red;
        var p12 = result.GetPixel(12, 20).Red;
        var p13 = result.GetPixel(13, 20).Red;
        var p14 = result.GetPixel(14, 20).Red;
        Assert.True(p11 > 0 && p11 < p12);
        Assert.True(p12 < p13 && p13 < p14);
        Assert.True(p14 < 255);
    }

    [Fact]
    public void StitchBitmapIntoSource_WithNegativeBlend_ClampsToZeroPercentHardEdge()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.White);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.Black);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, -10d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.Black, result!.GetPixel(10, 10));
        Assert.Equal(SKColors.Black, result.GetPixel(29, 29));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithOverHundredBlend_ClampsToHundredPercent()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var clampedResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 150d);
        using var hundredResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 100d);

        // Assert
        Assert.NotNull(clampedResult);
        Assert.NotNull(hundredResult);
        Assert.Equal(hundredResult!.GetPixel(10, 10), clampedResult!.GetPixel(10, 10));
        Assert.Equal(hundredResult.GetPixel(15, 20), clampedResult.GetPixel(15, 20));
        Assert.Equal(hundredResult.GetPixel(20, 20), clampedResult.GetPixel(20, 20));
    }

    [Fact]
    public void StitchBitmapIntoSource_FlushWithLeftAndTopBorders_LeavesTouchingEdgesOpaque()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(0, 0, 20, 20), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        // Touching left/top borders remain opaque white
        Assert.Equal(SKColors.White, result!.GetPixel(0, 0));
        Assert.Equal(SKColors.White, result.GetPixel(0, 10));
        Assert.Equal(SKColors.White, result.GetPixel(10, 0));
        // Interior right/bottom edges blend smoothly to background
        Assert.Equal(SKColors.Black, result.GetPixel(19, 10));
        Assert.Equal(SKColors.Black, result.GetPixel(10, 19));
        Assert.True(result.GetPixel(17, 10).Red > 0 && result.GetPixel(17, 10).Red < 255);
    }

    [Fact]
    public void StitchBitmapIntoSource_WithSlightRightBottomOverhang_ClampsInsideCanvasAndLeavesBorderOpaque()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(20.5f, 20.5f, 40.5f, 40.5f), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        // Clamped origin starts at x=20, y=20 matching GetCroppedBitmap clamping
        Assert.Equal(SKColors.Black, result!.GetPixel(19, 30));
        Assert.Equal(SKColors.Black, result.GetPixel(20, 30));
        Assert.True(result.GetPixel(23, 30).Red > 0 && result.GetPixel(23, 30).Red < 255);
        // Touching right/bottom borders remain opaque white
        Assert.Equal(SKColors.White, result.GetPixel(39, 30));
        Assert.Equal(SKColors.White, result.GetPixel(30, 39));
        Assert.Equal(SKColors.White, result.GetPixel(39, 39));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithSlightNegativeOrigin_ClampsToTopLeftAndLeavesBorderOpaque()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(-0.5f, -0.5f, 19.5f, 19.5f), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.White, result!.GetPixel(0, 0));
        Assert.Equal(SKColors.White, result.GetPixel(0, 10));
        Assert.Equal(SKColors.White, result.GetPixel(10, 0));
        Assert.Equal(SKColors.Black, result.GetPixel(19, 10));
        Assert.Equal(SKColors.Black, result.GetPixel(20, 10));
        Assert.True(result.GetPixel(17, 10).Red > 0 && result.GetPixel(17, 10).Red < 255);
    }

    [Fact]
    public void StitchBitmapIntoSource_FullCanvasRectWithBlend_DoesNotVignetteEdges()
    {
        // Arrange
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(40, 40, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(0, 0, 40, 40), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.White, result!.GetPixel(0, 0));
        Assert.Equal(SKColors.White, result.GetPixel(39, 0));
        Assert.Equal(SKColors.White, result.GetPixel(0, 39));
        Assert.Equal(SKColors.White, result.GetPixel(39, 39));
        Assert.Equal(SKColors.White, result.GetPixel(20, 20));
    }

    [Fact]
    public void StitchBitmapIntoSource_PremulAndUnpremulSources_ProduceIdenticalBlendedPixels()
    {
        // Arrange
        using var unpremulSource = CreateBitmap(40, 40, SKColors.Black, SKAlphaType.Unpremul);
        using var premulSource = CreateBitmap(40, 40, SKColors.Black, SKAlphaType.Premul);
        using var insertBitmap = CreateBitmap(20, 20, SKColors.White);
        var service = CreateService();

        // Act
        using var unpremulResult = service.StitchBitmapIntoSource(unpremulSource, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 50d);
        using var premulResult = service.StitchBitmapIntoSource(premulSource, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 50d);

        // Assert
        Assert.NotNull(unpremulResult);
        Assert.NotNull(premulResult);
        Assert.Equal(premulResult!.GetPixel(10, 10), unpremulResult!.GetPixel(10, 10));
        Assert.Equal(premulResult.GetPixel(12, 20), unpremulResult.GetPixel(12, 20));
        Assert.Equal(premulResult.GetPixel(20, 20), unpremulResult.GetPixel(20, 20));
    }

    [Fact]
    public void StitchBitmapIntoSource_ResizedPatchWithBlend_StitchesAndFeathersCleanly()
    {
        // Arrange: 10x10 patch resized into 20x20 rect at (10,10)-(30,30)
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black);
        using var insertBitmap = CreateBitmap(10, 10, SKColors.White);
        var service = CreateService();

        // Act
        using var result = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, new SKRect(10, 10, 30, 30), 1d, 50d);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(SKColors.Black, result!.GetPixel(10, 10));
        Assert.Equal(SKColors.White, result.GetPixel(20, 20));
        Assert.True(result.GetPixel(13, 20).Red > 0 && result.GetPixel(13, 20).Red < 255);
    }

    [Fact]
    public void StitchBitmapIntoSource_WithDisplayP3CanvasAndSrgbPatch_MatchesZeroBlendInteriorColor()
    {
        // Arrange
        using var displayP3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        using var srgb = SKColorSpace.CreateSrgb();
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black, SKAlphaType.Unpremul, displayP3);
        using var insertBitmap = CreateBitmap(20, 20, new SKColor(255, 0, 0, 255), SKAlphaType.Unpremul, srgb);
        var service = CreateService();
        var targetRect = new SKRect(10, 10, 30, 30);

        // Act
        using var zeroBlendResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, targetRect, 1d, 0d);
        using var fiftyBlendResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, targetRect, 1d, 50d);

        // Assert
        Assert.NotNull(zeroBlendResult);
        Assert.NotNull(fiftyBlendResult);
        Assert.Equal(zeroBlendResult!.GetPixel(20, 20), fiftyBlendResult!.GetPixel(20, 20));
        Assert.Equal(SKColors.Black, fiftyBlendResult.GetPixel(10, 10));
    }

    [Fact]
    public void StitchBitmapIntoSource_WithDisplayP3CanvasAndDisplayP3Patch_MatchesZeroBlendInteriorColor()
    {
        // Arrange
        using var displayP3 = SKColorSpace.CreateRgb(SKColorSpaceTransferFn.Srgb, SKColorSpaceXyz.DisplayP3);
        using var sourceBitmap = CreateBitmap(40, 40, SKColors.Black, SKAlphaType.Unpremul, displayP3);
        using var insertBitmap = CreateBitmap(20, 20, new SKColor(255, 0, 0, 255), SKAlphaType.Unpremul, displayP3);
        var service = CreateService();
        var targetRect = new SKRect(10, 10, 30, 30);

        // Act
        using var zeroBlendResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, targetRect, 1d, 0d);
        using var fiftyBlendResult = service.StitchBitmapIntoSource(sourceBitmap, insertBitmap, targetRect, 1d, 50d);

        // Assert
        Assert.NotNull(zeroBlendResult);
        Assert.NotNull(fiftyBlendResult);
        Assert.Equal(zeroBlendResult!.GetPixel(20, 20), fiftyBlendResult!.GetPixel(20, 20));
        Assert.Equal(SKColors.Black, fiftyBlendResult.GetPixel(10, 10));
    }

    [Fact]
    public void ApplyMaskPadding_WithPositivePadding_DilatesMask()
    {
        // Arrange
        using var bitmap = CreateBitmap(5, 5, SKColors.Transparent);
        bitmap.SetPixel(2, 2, SKColors.Red);
        var service = CreateService();

        // Act
        using var result = service.ApplyMaskPadding(bitmap, 1);

        // Assert
        Assert.NotNull(result);
        Assert.Equal((byte)255, result!.GetPixel(2, 2).Alpha);
        Assert.Equal((byte)255, result.GetPixel(2, 1).Alpha);
        Assert.Equal((byte)255, result.GetPixel(2, 3).Alpha);
        Assert.Equal((byte)255, result.GetPixel(1, 2).Alpha);
        Assert.Equal((byte)255, result.GetPixel(3, 2).Alpha);
        Assert.Equal((byte)0, result.GetPixel(0, 0).Alpha);
    }

    [Fact]
    public void ApplyMaskPadding_WithNegativePadding_ErodesMask()
    {
        // Arrange
        using var bitmap = CreateBitmap(5, 5, SKColors.Red);
        var service = CreateService();

        // Act
        using var result = service.ApplyMaskPadding(bitmap, -1);

        // Assert
        Assert.NotNull(result);
        Assert.Equal((byte)255, result!.GetPixel(2, 2).Alpha);
        Assert.Equal((byte)0, result.GetPixel(0, 0).Alpha);
        Assert.Equal((byte)0, result.GetPixel(4, 4).Alpha);
    }

    [Fact]
    public void ApplyMaskPadding_WithZeroPadding_ReturnsCopy()
    {
        // Arrange
        using var bitmap = CreateBitmap(2, 2, SKColors.Red);
        var service = CreateService();

        // Act
        using var result = service.ApplyMaskPadding(bitmap, 0);

        // Assert
        Assert.NotNull(result);
        Assert.NotSame(bitmap, result);
        Assert.Equal(SKColors.Red, result!.GetPixel(0, 0));
    }

    [Fact]
    public void ApplyMaskPadding_WithNull_ReturnsNull()
    {
        // Arrange
        var service = CreateService();

        // Act
        var result = service.ApplyMaskPadding(null, 2);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void ApplyMaskPadding_WithLargeBitmap_DilatesUsingDownscaledPath()
    {
        // Arrange: 1000x1000 bitmap (above 512px threshold)
        using var bitmap = CreateBitmap(1000, 1000, SKColors.Transparent);
        bitmap.SetPixel(500, 500, SKColors.Red);
        var service = CreateService();

        // Act
        using var result = service.ApplyMaskPadding(bitmap, 4);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(1000, result!.Width);
        Assert.Equal(1000, result.Height);
        Assert.True(result.GetPixel(500, 500).Alpha > 0);
        Assert.Equal((byte)0, result.GetPixel(0, 0).Alpha);
    }

    private static ICanvasBitmapService CreateService()
    {
        return new CanvasBitmapService();
    }

    private static SKBitmap CreateBitmap(
        int width,
        int height,
        SKColor fillColor,
        SKAlphaType alphaType = SKAlphaType.Unpremul,
        SKColorSpace? colorSpace = null)
    {
        var info = new SKImageInfo(width, height, SKColorType.Rgba8888, alphaType, colorSpace);
        var bitmap = new SKBitmap(info);

        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(fillColor);

        return bitmap;
    }
}
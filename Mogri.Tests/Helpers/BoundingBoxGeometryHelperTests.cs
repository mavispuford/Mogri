using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class BoundingBoxGeometryHelperTests
{
    [Theory]
    [InlineData(0, 100)]
    [InlineData(100, 0)]
    [InlineData(-50, 100)]
    [InlineData(100, -50)]
    [InlineData(0, 0)]
    public void GetSupportedSizes_NonPositiveDimensions_ReturnsEmpty(int width, int height)
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.GetSupportedSizes(width, height);

        // Assert
        Assert.Empty(result);
    }

    [Theory]
    [InlineData(48, 48, new[] { 48 })]
    [InlineData(160, 240, new[] { 64, 128, 160 })]
    [InlineData(320, 480, new[] { 64, 128, 256, 320 })]
    [InlineData(512, 768, new[] { 64, 128, 256, 512 })]
    [InlineData(768, 1024, new[] { 128, 256, 512, 768 })]
    [InlineData(640, 960, new[] { 128, 256, 512, 640 })]
    [InlineData(1024, 1024, new[] { 128, 256, 512, 768, 1024 })]
    [InlineData(2048, 3072, new[] { 256, 512, 768, 1024, 1280, 2048 })]
    [InlineData(4096, 4096, new[] { 512, 768, 1024, 1280, 2048, 3072, 4096 })]
    [InlineData(5000, 5000, new[] { 768, 1024, 1280, 2048, 3072, 4096, 5000 })]
    public void GetSupportedSizes_VariousCanvases_ReturnsExpectedLadder(int width, int height, int[] expected)
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.GetSupportedSizes(width, height);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(0, 100, 256f, false, 0f)]
    [InlineData(48, 48, 0f, true, 48f)]
    [InlineData(160, 240, 0f, true, 64f)]
    [InlineData(768, 1024, 0f, true, 256f)]
    [InlineData(1024, 1024, 0f, true, 512f)]
    [InlineData(4096, 4096, 0f, true, 2048f)]
    public void ResolveSizeForCanvas_DefaultOrInvalid_SelectsExpectedSize(
        int width,
        int height,
        float currentSize,
        bool preferDefault,
        float expected)
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.ResolveSizeForCanvas(width, height, currentSize, preferDefault);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ResolveSizeForCanvas_ValidCurrentSizeOnCompatibleCanvas_PreservesCurrentSize()
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.ResolveSizeForCanvas(768, 1024, 512f, preferDefault: false);

        // Assert
        Assert.Equal(512f, result);
    }

    [Fact]
    public void ResolveSizeForCanvas_CanvasShrinksBelowCurrentSize_StepsDownToLargestSupported()
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.ResolveSizeForCanvas(512, 768, 1024f, preferDefault: false);

        // Assert
        Assert.Equal(512f, result);
    }

    [Fact]
    public void ResolveSizeForCanvas_CurrentSizeNotInLadder_PicksNearestWithSmallerTieBreak()
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.ResolveSizeForCanvas(768, 1024, 192f, preferDefault: false);

        // Assert
        Assert.Equal(128f, result);
    }

    [Theory]
    [InlineData(768, 1024, 64f, 128f)]
    [InlineData(768, 1024, 128f, 256f)]
    [InlineData(768, 1024, 256f, 512f)]
    [InlineData(768, 1024, 512f, 768f)]
    [InlineData(768, 1024, 768f, 128f)]
    [InlineData(768, 1024, 300f, 512f)]
    [InlineData(48, 48, 48f, 48f)]
    public void GetNextSize_VariousInputs_AdvancesAndWrapsCleanly(
        int width,
        int height,
        float currentSize,
        float expected)
    {
        // Arrange & Act
        var result = BoundingBoxGeometryHelper.GetNextSize(width, height, currentSize);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(0f, 100f, 100f)]
    [InlineData(100f, 0f, 100f)]
    [InlineData(100f, 100f, 0f)]
    [InlineData(-10f, 100f, 100f)]
    public void CalculateClampedBox_NonPositiveDimensions_ReturnsEmpty(
        float rectSize,
        float canvasWidth,
        float canvasHeight)
    {
        // Arrange
        var anchor = new SKPoint(0.5f, 0.5f);

        // Act
        var result = BoundingBoxGeometryHelper.CalculateClampedBox(anchor, rectSize, canvasWidth, canvasHeight);

        // Assert
        Assert.Equal(SKRect.Empty, result);
    }

    [Fact]
    public void CalculateClampedBox_CenterAnchor_CentersBoxExactly()
    {
        // Arrange
        var anchor = new SKPoint(0.5f, 0.5f);

        // Act
        var result = BoundingBoxGeometryHelper.CalculateClampedBox(anchor, 256f, 768f, 1024f);

        // Assert
        Assert.Equal(new SKRect(256f, 384f, 512f, 640f), result);
    }

    [Fact]
    public void CalculateClampedBox_CornerAnchorRoundTrip_RestoresExactOriginalCornerBox()
    {
        // Arrange
        var originalCornerBox = new SKRect(0f, 0f, 256f, 256f);
        var anchor = BoundingBoxGeometryHelper.GetNormalizedAnchor(originalCornerBox, 768f, 1024f);

        // Act
        var expanded512 = BoundingBoxGeometryHelper.CalculateClampedBox(anchor, 512f, 768f, 1024f);
        var expanded768 = BoundingBoxGeometryHelper.CalculateClampedBox(anchor, 768f, 768f, 1024f);
        var restored256 = BoundingBoxGeometryHelper.CalculateClampedBox(anchor, 256f, 768f, 1024f);

        // Assert
        Assert.Equal(new SKRect(0f, 0f, 512f, 512f), expanded512);
        Assert.Equal(new SKRect(0f, 0f, 768f, 768f), expanded768);
        Assert.Equal(originalCornerBox, restored256);
    }

    [Theory]
    [InlineData(-50f, -50f, 0f, 0f)]
    [InlineData(900f, -50f, 512f, 0f)]
    [InlineData(-50f, 1100f, 0f, 768f)]
    [InlineData(900f, 1100f, 512f, 768f)]
    public void ClampDraggedBox_PastAllFourEdges_ClampsInsideCanvas(
        float touchX,
        float touchY,
        float expectedLeft,
        float expectedTop)
    {
        // Arrange
        var currentBox = SKRect.Create(256f, 384f, 256f, 256f);

        // Act
        var result = BoundingBoxGeometryHelper.ClampDraggedBox(
            currentBox,
            new SKPoint(touchX, touchY),
            768f,
            1024f);

        // Assert
        Assert.Equal(SKRect.Create(expectedLeft, expectedTop, 256f, 256f), result);
    }

    [Fact]
    public void GetNormalizedAnchor_InvalidCanvas_ReturnsCenterFallback()
    {
        // Arrange
        var box = SKRect.Create(10f, 10f, 100f, 100f);

        // Act
        var result = BoundingBoxGeometryHelper.GetNormalizedAnchor(box, 0f, 100f);

        // Assert
        Assert.Equal(new SKPoint(0.5f, 0.5f), result);
    }

    [Fact]
    public void CalculateClampedBox_AfterCrossDimensionCanvasChange_CentersWithinShorterBounds()
    {
        // Arrange: 768x1024 canvas with 256 box replaced by shorter 768x512 canvas
        var resolvedSize = BoundingBoxGeometryHelper.ResolveSizeForCanvas(768, 512, 256f, preferDefault: false);
        var resetCenterAnchor = new SKPoint(0.5f, 0.5f);

        // Act
        var result = BoundingBoxGeometryHelper.CalculateClampedBox(resetCenterAnchor, resolvedSize, 768f, 512f);

        // Assert
        Assert.Equal(256f, resolvedSize);
        Assert.Equal(new SKRect(256f, 128f, 512f, 384f), result);
        Assert.True(result.Left >= 0f && result.Right <= 768f);
        Assert.True(result.Top >= 0f && result.Bottom <= 512f);
    }
}

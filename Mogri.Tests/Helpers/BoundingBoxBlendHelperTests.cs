using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class BoundingBoxBlendHelperTests
{
    [Theory]
    [InlineData(-25d, 0d)]
    [InlineData(double.NegativeInfinity, 0d)]
    [InlineData(double.NaN, 0d)]
    [InlineData(0d, 0d)]
    [InlineData(37.5d, 37.5d)]
    [InlineData(100d, 100d)]
    [InlineData(150d, 100d)]
    [InlineData(double.PositiveInfinity, 100d)]
    public void NormalizeBlendPercent_VariousInputs_ClampsToValidRange(double input, double expected)
    {
        // Arrange & Act
        var result = BoundingBoxBlendHelper.NormalizeBlendPercent(input);

        // Assert
        Assert.Equal(expected, result, 5);
    }

    [Fact]
    public void CalculateBlendInfo_ZeroPercent_ReturnsNoFeatherAndOriginalRect()
    {
        // Arrange
        var rect = new SKRect(10f, 20f, 110f, 120f);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 200f, 200f, 0d);

        // Assert
        Assert.Equal(0f, info.FeatherRadius);
        Assert.False(info.FeatherLeft);
        Assert.False(info.FeatherTop);
        Assert.False(info.FeatherRight);
        Assert.False(info.FeatherBottom);
        Assert.False(info.HasFeather);
        Assert.Equal(rect, info.InnerCoreRect);
    }

    [Theory]
    [InlineData(0f, 10f, 100f, 100f)]
    [InlineData(10f, 0f, 100f, 100f)]
    [InlineData(-5f, 10f, 100f, 100f)]
    public void CalculateBlendInfo_NonPositiveRectDimensions_ReturnsNoFeather(
        float width,
        float height,
        float canvasWidth,
        float canvasHeight)
    {
        // Arrange
        var rect = new SKRect(10f, 10f, 10f + width, 10f + height);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, canvasWidth, canvasHeight, 50d);

        // Assert
        Assert.Equal(0f, info.FeatherRadius);
        Assert.False(info.HasFeather);
        Assert.Equal(rect, info.InnerCoreRect);
    }

    [Fact]
    public void CalculateBlendInfo_FiftyPercentInteriorRect_InsetsAllFourSides()
    {
        // Arrange
        var rect = new SKRect(20f, 30f, 120f, 150f); // 100x120 -> min=100 -> max radius=50 -> 50% = 25

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 300f, 300f, 50d);

        // Assert
        Assert.Equal(25f, info.FeatherRadius, 3);
        Assert.True(info.FeatherLeft);
        Assert.True(info.FeatherTop);
        Assert.True(info.FeatherRight);
        Assert.True(info.FeatherBottom);
        Assert.True(info.HasFeather);
        Assert.Equal(new SKRect(45f, 55f, 95f, 125f), info.InnerCoreRect);
    }

    [Fact]
    public void CalculateBlendInfo_HundredPercentSquareRect_CollapsesInnerCoreToCenterWithoutInversion()
    {
        // Arrange
        var rect = new SKRect(20f, 20f, 120f, 120f);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 200f, 200f, 100d);

        // Assert
        Assert.Equal(50f, info.FeatherRadius, 3);
        Assert.True(info.HasFeather);
        Assert.Equal(70f, info.InnerCoreRect.Left, 3);
        Assert.Equal(70f, info.InnerCoreRect.Top, 3);
        Assert.Equal(70f, info.InnerCoreRect.Right, 3);
        Assert.Equal(70f, info.InnerCoreRect.Bottom, 3);
        Assert.True(info.InnerCoreRect.Left <= info.InnerCoreRect.Right);
        Assert.True(info.InnerCoreRect.Top <= info.InnerCoreRect.Bottom);
    }

    [Fact]
    public void CalculateBlendInfo_HundredPercentRectangularRect_CollapsesShorterAxisOnly()
    {
        // Arrange
        var rect = new SKRect(20f, 20f, 220f, 120f); // 200x100 -> radius=50

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 300f, 300f, 100d);

        // Assert
        Assert.Equal(50f, info.FeatherRadius, 3);
        Assert.Equal(70f, info.InnerCoreRect.Left, 3);
        Assert.Equal(70f, info.InnerCoreRect.Top, 3);
        Assert.Equal(170f, info.InnerCoreRect.Right, 3);
        Assert.Equal(70f, info.InnerCoreRect.Bottom, 3);
        Assert.True(info.InnerCoreRect.Left <= info.InnerCoreRect.Right);
        Assert.True(info.InnerCoreRect.Top <= info.InnerCoreRect.Bottom);
    }

    [Fact]
    public void CalculateBlendInfo_FullCanvasRect_DisablesAllFeatherFlags()
    {
        // Arrange
        var rect = new SKRect(0f, 0f, 200f, 200f);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 200f, 200f, 50d);

        // Assert
        Assert.Equal(50f, info.FeatherRadius, 3);
        Assert.False(info.FeatherLeft);
        Assert.False(info.FeatherTop);
        Assert.False(info.FeatherRight);
        Assert.False(info.FeatherBottom);
        Assert.False(info.HasFeather);
        Assert.Equal(rect, info.InnerCoreRect);
    }

    [Theory]
    [InlineData(0.4f, 20f, 100f, 120f, false, true, true, true)]
    [InlineData(20f, 0.5f, 100f, 120f, true, false, true, true)]
    [InlineData(20f, 20f, 199.6f, 120f, true, true, false, true)]
    [InlineData(20f, 20f, 100f, 199.5f, true, true, true, false)]
    public void CalculateBlendInfo_FlushWithinEdgeTolerance_DisablesTouchingEdgeFeather(
        float left,
        float top,
        float right,
        float bottom,
        bool expectedLeft,
        bool expectedTop,
        bool expectedRight,
        bool expectedBottom)
    {
        // Arrange
        var rect = new SKRect(left, top, right, bottom);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 200f, 200f, 50d, edgeTolerance: 0.5f);

        // Assert
        Assert.Equal(expectedLeft, info.FeatherLeft);
        Assert.Equal(expectedTop, info.FeatherTop);
        Assert.Equal(expectedRight, info.FeatherRight);
        Assert.Equal(expectedBottom, info.FeatherBottom);
        Assert.True(info.HasFeather);
    }

    [Fact]
    public void CalculateBlendInfo_PartiallyOffCanvasRect_FeathersOnlyInteriorEdges()
    {
        // Arrange
        var rect = new SKRect(-10f, -5f, 90f, 120f);

        // Act
        var info = BoundingBoxBlendHelper.CalculateBlendInfo(rect, 200f, 200f, 50d);

        // Assert
        Assert.False(info.FeatherLeft);
        Assert.False(info.FeatherTop);
        Assert.True(info.FeatherRight);
        Assert.True(info.FeatherBottom);
        Assert.True(info.HasFeather);
        Assert.Equal(-10f, info.InnerCoreRect.Left, 3);
        Assert.Equal(-5f, info.InnerCoreRect.Top, 3);
        Assert.Equal(90f - info.FeatherRadius, info.InnerCoreRect.Right, 3);
        Assert.Equal(120f - info.FeatherRadius, info.InnerCoreRect.Bottom, 3);
    }

    [Theory]
    [InlineData(-5f, 10f, 0f)]
    [InlineData(0f, 10f, 0f)]
    [InlineData(5f, 10f, 0.5f)]
    [InlineData(10f, 10f, 1f)]
    [InlineData(15f, 10f, 1f)]
    [InlineData(3f, 0f, 1f)]
    public void EvaluateSmoothstep_BoundaryAndMidpointValues_ReturnsExpectedFalloff(
        float distance,
        float radius,
        float expected)
    {
        // Arrange & Act
        var result = BoundingBoxBlendHelper.EvaluateSmoothstep(distance, radius);

        // Assert
        Assert.Equal(expected, result, 4);
    }

    [Fact]
    public void EvaluateSmoothstep_IncreasingDistances_IsMonotonicallyIncreasing()
    {
        // Arrange
        const float radius = 10f;

        // Act
        var a = BoundingBoxBlendHelper.EvaluateSmoothstep(2f, radius);
        var b = BoundingBoxBlendHelper.EvaluateSmoothstep(5f, radius);
        var c = BoundingBoxBlendHelper.EvaluateSmoothstep(8f, radius);

        // Assert
        Assert.True(a > 0f && a < b);
        Assert.True(b < c && c < 1f);
    }

    [Fact]
    public void BuildAxisRamp_ZeroLength_ReturnsEmptyArray()
    {
        // Arrange & Act
        var ramp = BoundingBoxBlendHelper.BuildAxisRamp(0, 10f, true, true);

        // Assert
        Assert.Empty(ramp);
    }

    [Fact]
    public void BuildAxisRamp_NegativeLength_ThrowsArgumentOutOfRangeException()
    {
        // Arrange, Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => BoundingBoxBlendHelper.BuildAxisRamp(-1, 10f, true, true));
    }

    [Fact]
    public void BuildAxisRamp_LengthOneWithFeather_ReturnsZero()
    {
        // Arrange & Act
        var startOnly = BoundingBoxBlendHelper.BuildAxisRamp(1, 5f, true, false);
        var endOnly = BoundingBoxBlendHelper.BuildAxisRamp(1, 5f, false, true);

        // Assert
        Assert.Single(startOnly);
        Assert.Equal(0f, startOnly[0]);
        Assert.Single(endOnly);
        Assert.Equal(0f, endOnly[0]);
    }

    [Fact]
    public void BuildAxisRamp_BothSidesFeathered_IsSymmetricWithZeroEndpointsAndOpaqueCenter()
    {
        // Arrange & Act
        var ramp = BoundingBoxBlendHelper.BuildAxisRamp(11, 4f, true, true);

        // Assert
        Assert.Equal(11, ramp.Length);
        Assert.Equal(0f, ramp[0], 4);
        Assert.Equal(0f, ramp[10], 4);
        Assert.Equal(ramp[1], ramp[9], 4);
        Assert.Equal(ramp[2], ramp[8], 4);
        Assert.Equal(ramp[3], ramp[7], 4);
        Assert.Equal(1f, ramp[4], 4);
        Assert.Equal(1f, ramp[5], 4);
        Assert.Equal(1f, ramp[6], 4);
    }

    [Fact]
    public void BuildAxisRamp_OnlyStartFeathered_LeavesEndOpaque()
    {
        // Arrange & Act
        var ramp = BoundingBoxBlendHelper.BuildAxisRamp(8, 3f, true, false);

        // Assert
        Assert.Equal(0f, ramp[0], 4);
        Assert.True(ramp[1] > 0f && ramp[1] < 1f);
        Assert.Equal(1f, ramp[3], 4);
        Assert.Equal(1f, ramp[7], 4);
    }

    [Fact]
    public void BuildAxisRamp_OnlyEndFeathered_LeavesStartOpaque()
    {
        // Arrange & Act
        var ramp = BoundingBoxBlendHelper.BuildAxisRamp(8, 3f, false, true);

        // Assert
        Assert.Equal(1f, ramp[0], 4);
        Assert.Equal(1f, ramp[4], 4);
        Assert.True(ramp[6] > 0f && ramp[6] < 1f);
        Assert.Equal(0f, ramp[7], 4);
    }
}

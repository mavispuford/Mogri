using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class CanvasZoomHelperTests
{
    [Fact]
    public void CalculatePinchTransform_WhenPinchingOutward_ZoomsInCenteredOnMidpoint()
    {
        // Arrange
        var midpoint = new SKPoint(200f, 300f);

        // Act
        var (scale, tx, ty) = CanvasZoomHelper.CalculatePinchTransform(
            startMidpoint: midpoint,
            startDistance: 100f,
            startScale: 1.0,
            startTranslationX: 0.0,
            startTranslationY: 0.0,
            currentMidpoint: midpoint,
            currentDistance: 200f,
            gridWidth: 400.0,
            gridHeight: 600.0);

        // Assert
        Assert.Equal(2.0, scale, precision: 3);
        Assert.Equal(0.0, tx, precision: 3);
        Assert.Equal(0.0, ty, precision: 3);
    }

    [Fact]
    public void CalculatePinchTransform_WhenMovingMidpointAtConstantDistance_PansAndClampsToBounds()
    {
        // Arrange
        var startMidpoint = new SKPoint(200f, 300f);
        var movedMidpoint = new SKPoint(700f, 300f);

        // Act
        var (scale, tx, ty) = CanvasZoomHelper.CalculatePinchTransform(
            startMidpoint: startMidpoint,
            startDistance: 100f,
            startScale: 2.0,
            startTranslationX: 0.0,
            startTranslationY: 0.0,
            currentMidpoint: movedMidpoint,
            currentDistance: 100f,
            gridWidth: 400.0,
            gridHeight: 600.0);

        // Assert
        Assert.Equal(2.0, scale, precision: 3);
        Assert.Equal(200.0, tx, precision: 3);
        Assert.Equal(0.0, ty, precision: 3);
    }

    [Fact]
    public void CalculatePinchTransform_WhenPinchingBelowMinScale_ResetsScaleAndTranslation()
    {
        // Arrange
        var midpoint = new SKPoint(150f, 200f);

        // Act
        var (scale, tx, ty) = CanvasZoomHelper.CalculatePinchTransform(
            startMidpoint: midpoint,
            startDistance: 200f,
            startScale: 1.5,
            startTranslationX: 40.0,
            startTranslationY: -30.0,
            currentMidpoint: midpoint,
            currentDistance: 100f,
            gridWidth: 400.0,
            gridHeight: 600.0);

        // Assert
        Assert.Equal(CanvasZoomHelper.MinScale, scale);
        Assert.Equal(0.0, tx);
        Assert.Equal(0.0, ty);
    }

    [Fact]
    public void LocalToViewport_WithScaleAndTranslation_TransformsGridPointAccurately()
    {
        // Arrange
        var localPoint = new SKPoint(250f, 350f);

        // Act
        var viewportPoint = CanvasZoomHelper.LocalToViewport(
            localInGrid: localPoint,
            gridWidth: 400.0,
            gridHeight: 600.0,
            scale: 2.0,
            translationX: 10.0,
            translationY: -20.0);

        // Assert
        Assert.Equal(310f, viewportPoint.X, precision: 3);
        Assert.Equal(380f, viewportPoint.Y, precision: 3);
    }
}

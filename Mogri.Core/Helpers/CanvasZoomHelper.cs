using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Computes viewport coordinate transforms and clamped pinch-zoom/pan updates for the canvas.
/// </summary>
public static class CanvasZoomHelper
{
    public const double MinScale = 1.0;
    public const double MaxScale = 8.0;
    public const double ZoomedThreshold = 1.01;

    public static SKPoint LocalToViewport(
        SKPoint localInGrid,
        double gridWidth,
        double gridHeight,
        double scale,
        double translationX,
        double translationY)
    {
        var cx = gridWidth / 2.0;
        var cy = gridHeight / 2.0;

        var viewportX = ((localInGrid.X - cx) * scale) + cx + translationX;
        var viewportY = ((localInGrid.Y - cy) * scale) + cy + translationY;

        return new SKPoint((float)viewportX, (float)viewportY);
    }

    public static (double Scale, double TranslationX, double TranslationY) CalculatePinchTransform(
        SKPoint startMidpoint,
        float startDistance,
        double startScale,
        double startTranslationX,
        double startTranslationY,
        SKPoint currentMidpoint,
        float currentDistance,
        double gridWidth,
        double gridHeight,
        double maxScale = MaxScale)
    {
        if (gridWidth <= 0d || gridHeight <= 0d || startScale <= 0d || double.IsNaN(startScale) || double.IsInfinity(startScale))
        {
            return (MinScale, 0d, 0d);
        }

        var safeStartScale = Math.Max(MinScale, startScale);
        var scaleRatio = startDistance > 1f ? currentDistance / startDistance : 1f;
        var newScale = Math.Clamp(safeStartScale * scaleRatio, MinScale, maxScale);

        if (newScale <= ZoomedThreshold)
        {
            return (MinScale, 0d, 0d);
        }

        var cx = gridWidth / 2.0;
        var cy = gridHeight / 2.0;
        var pivotOffsetX = (startMidpoint.X - cx - startTranslationX) / safeStartScale;
        var pivotOffsetY = (startMidpoint.Y - cy - startTranslationY) / safeStartScale;

        var rawTx = currentMidpoint.X - cx - (pivotOffsetX * newScale);
        var rawTy = currentMidpoint.Y - cy - (pivotOffsetY * newScale);

        var maxTx = Math.Max(0d, ((gridWidth * newScale) - gridWidth) / 2.0);
        var maxTy = Math.Max(0d, ((gridHeight * newScale) - gridHeight) / 2.0);

        return (
            newScale,
            Math.Clamp(rawTx, -maxTx, maxTx),
            Math.Clamp(rawTy, -maxTy, maxTy));
    }
}

using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Provides dynamic canvas-bounded bounding box sizing and anchor-preserving placement geometry.
/// </summary>
public static class BoundingBoxGeometryHelper
{
    private static readonly int[] MasterPresetLadder =
    [
        64,
        128,
        256,
        512,
        768,
        1024,
        1280,
        2048,
        3072,
        4096
    ];

    /// <summary>
    /// Computes the ascending, deduplicated list of supported bounding box sizes for the given canvas dimensions.
    /// </summary>
    public static IReadOnlyList<int> GetSupportedSizes(int canvasWidth, int canvasHeight)
    {
        if (canvasWidth <= 0 || canvasHeight <= 0)
        {
            return Array.Empty<int>();
        }

        var minDim = Math.Min(canvasWidth, canvasHeight);
        var minFloor = Math.Max((int)Constants.MinimumWidthHeight, minDim / 8);

        var sizes = new List<int>();
        foreach (var preset in MasterPresetLadder)
        {
            if (preset >= minFloor && preset <= minDim)
            {
                sizes.Add(preset);
            }
        }

        var divisor = (int)Constants.ResolutionValueDivisor;
        var maxFit = minDim >= divisor
            ? (minDim / divisor) * divisor
            : minDim;

        if (sizes.Count == 0 || maxFit > sizes[^1])
        {
            sizes.Add(maxFit);
        }

        return sizes;
    }

    /// <summary>
    /// Resolves a valid bounding box size for the given canvas dimensions, either preserving/reconciling
    /// <paramref name="currentSize"/> or selecting a sensible canvas-proportional default.
    /// </summary>
    public static float ResolveSizeForCanvas(
        int canvasWidth,
        int canvasHeight,
        float currentSize,
        bool preferDefault = false)
    {
        var supported = GetSupportedSizes(canvasWidth, canvasHeight);
        if (supported.Count == 0)
        {
            return 0f;
        }

        if (preferDefault || float.IsNaN(currentSize) || float.IsInfinity(currentSize) || currentSize <= 0f)
        {
            var minDim = Math.Min(canvasWidth, canvasHeight);
            var targetCeiling = Math.Max((int)Constants.MinimumWidthHeight, minDim / 2);

            var selected = supported[0];
            foreach (var size in supported)
            {
                if (size <= targetCeiling)
                {
                    selected = size;
                }
            }

            return selected;
        }

        var rounded = (int)MathF.Round(currentSize);
        if (MathF.Abs(currentSize - rounded) < 0.001f)
        {
            foreach (var size in supported)
            {
                if (size == rounded)
                {
                    return size;
                }
            }
        }

        if (currentSize > supported[^1])
        {
            return supported[^1];
        }

        var nearest = supported[0];
        var bestDistance = MathF.Abs(currentSize - nearest);
        for (var i = 1; i < supported.Count; i++)
        {
            var distance = MathF.Abs(currentSize - supported[i]);
            if (distance < bestDistance)
            {
                bestDistance = distance;
                nearest = supported[i];
            }
        }

        return nearest;
    }

    /// <summary>
    /// Returns the next bounding box size in the canvas-supported ladder, wrapping around to the smallest size.
    /// </summary>
    public static float GetNextSize(int canvasWidth, int canvasHeight, float currentSize)
    {
        var supported = GetSupportedSizes(canvasWidth, canvasHeight);
        if (supported.Count == 0)
        {
            return 0f;
        }

        if (float.IsNaN(currentSize) || float.IsInfinity(currentSize) || currentSize < supported[0])
        {
            return supported[0];
        }

        foreach (var size in supported)
        {
            if (size > currentSize)
            {
                return size;
            }
        }

        return supported[0];
    }

    /// <summary>
    /// Calculates a canvas-clamped square bounding box centered as closely as possible to
    /// <paramref name="normalizedAnchor"/> without mutating the caller's anchor.
    /// </summary>
    public static SKRect CalculateClampedBox(
        SKPoint normalizedAnchor,
        float rectSize,
        float canvasWidth,
        float canvasHeight)
    {
        if (float.IsNaN(canvasWidth) || float.IsInfinity(canvasWidth) || canvasWidth <= 0f ||
            float.IsNaN(canvasHeight) || float.IsInfinity(canvasHeight) || canvasHeight <= 0f ||
            float.IsNaN(rectSize) || float.IsInfinity(rectSize) || rectSize <= 0f)
        {
            return SKRect.Empty;
        }

        var anchorX = float.IsNaN(normalizedAnchor.X) ? 0.5f : Math.Clamp(normalizedAnchor.X, 0f, 1f);
        var anchorY = float.IsNaN(normalizedAnchor.Y) ? 0.5f : Math.Clamp(normalizedAnchor.Y, 0f, 1f);

        var effectiveSize = MathF.Min(rectSize, MathF.Min(canvasWidth, canvasHeight));
        var centerX = anchorX * canvasWidth;
        var centerY = anchorY * canvasHeight;

        var left = Math.Clamp(centerX - (effectiveSize / 2f), 0f, MathF.Max(0f, canvasWidth - effectiveSize));
        var top = Math.Clamp(centerY - (effectiveSize / 2f), 0f, MathF.Max(0f, canvasHeight - effectiveSize));

        return SKRect.Create(left, top, effectiveSize, effectiveSize);
    }

    /// <summary>
    /// Centers <paramref name="currentBox"/> at <paramref name="touchLocation"/> and clamps it within canvas bounds.
    /// </summary>
    public static SKRect ClampDraggedBox(
        SKRect currentBox,
        SKPoint touchLocation,
        float canvasWidth,
        float canvasHeight)
    {
        if (currentBox.Width <= 0f || currentBox.Height <= 0f ||
            float.IsNaN(canvasWidth) || float.IsInfinity(canvasWidth) || canvasWidth <= 0f ||
            float.IsNaN(canvasHeight) || float.IsInfinity(canvasHeight) || canvasHeight <= 0f)
        {
            return SKRect.Empty;
        }

        var left = Math.Clamp(
            touchLocation.X - (currentBox.Width / 2f),
            0f,
            MathF.Max(0f, canvasWidth - currentBox.Width));

        var top = Math.Clamp(
            touchLocation.Y - (currentBox.Height / 2f),
            0f,
            MathF.Max(0f, canvasHeight - currentBox.Height));

        return SKRect.Create(left, top, currentBox.Width, currentBox.Height);
    }

    /// <summary>
    /// Computes the normalized <c>[0, 1]</c> center anchor of <paramref name="box"/> relative to the canvas dimensions.
    /// </summary>
    public static SKPoint GetNormalizedAnchor(SKRect box, float canvasWidth, float canvasHeight)
    {
        if (float.IsNaN(canvasWidth) || float.IsInfinity(canvasWidth) || canvasWidth <= 0f ||
            float.IsNaN(canvasHeight) || float.IsInfinity(canvasHeight) || canvasHeight <= 0f)
        {
            return new SKPoint(0.5f, 0.5f);
        }

        return new SKPoint(
            Math.Clamp(box.MidX / canvasWidth, 0f, 1f),
            Math.Clamp(box.MidY / canvasHeight, 0f, 1f));
    }
}

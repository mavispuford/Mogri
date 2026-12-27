using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Builds smoothed SkiaSharp paths for mask strokes so on-screen rendering and patch masks match.
/// </summary>
public static class MaskStrokePathHelper
{
    public static SKPath? BuildStrokePath(IReadOnlyList<SKPoint>? points)
    {
        if (points == null || points.Count == 0)
        {
            return null;
        }

        using var pathBuilder = new SKPathBuilder();
        pathBuilder.MoveTo(points[0]);

        if (points.Count > 2)
        {
            // Midpoint quadratic smoothing matches the live canvas stroke preview.
            for (var i = 1; i < points.Count - 1; i++)
            {
                var current = points[i];
                var next = points[i + 1];
                var midPoint = new SKPoint((current.X + next.X) / 2f, (current.Y + next.Y) / 2f);
                pathBuilder.QuadTo(current, midPoint);
            }

            pathBuilder.LineTo(points[^1]);
        }
        else if (points.Count == 2)
        {
            pathBuilder.LineTo(points[1]);
        }
        else
        {
            // Zero-length segment allows round stroke caps to render a visible dot for single taps.
            pathBuilder.LineTo(points[0].X, points[0].Y);
        }

        return pathBuilder.Detach();
    }
}

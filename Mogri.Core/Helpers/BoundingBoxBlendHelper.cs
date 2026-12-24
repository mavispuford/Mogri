using Mogri.Models;
using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Provides boundary-aware feather geometry and smoothstep ramp calculations for bounding-box edge blending.
/// </summary>
public static class BoundingBoxBlendHelper
{
    /// <summary>
    /// Clamps an edge blend percentage to the inclusive <c>[0, 100]</c> range, treating <see cref="double.NaN"/> as <c>0</c>.
    /// </summary>
    public static double NormalizeBlendPercent(double edgeBlendPercent)
    {
        if (double.IsNaN(edgeBlendPercent))
        {
            return 0d;
        }

        return Math.Clamp(edgeBlendPercent, 0d, 100d);
    }

    /// <summary>
    /// Computes the boundary-aware feather radius, active edge flags, and non-inverting inner core rectangle.
    /// </summary>
    public static BoundingBoxBlendInfo CalculateBlendInfo(
        SKRect targetRect,
        float canvasWidth,
        float canvasHeight,
        double edgeBlendPercent,
        float edgeTolerance = 0.5f)
    {
        var clampedPercent = NormalizeBlendPercent(edgeBlendPercent);
        if (clampedPercent <= 0d || targetRect.Width <= 0f || targetRect.Height <= 0f)
        {
            return new BoundingBoxBlendInfo(
                0f,
                false,
                false,
                false,
                false,
                targetRect);
        }

        var featherRadius = (Math.Min(targetRect.Width, targetRect.Height) / 2f) * (float)(clampedPercent / 100d);
        var featherLeft = targetRect.Left > edgeTolerance;
        var featherTop = targetRect.Top > edgeTolerance;
        var featherRight = targetRect.Right < canvasWidth - edgeTolerance;
        var featherBottom = targetRect.Bottom < canvasHeight - edgeTolerance;

        var innerLeft = featherLeft ? targetRect.Left + featherRadius : targetRect.Left;
        var innerTop = featherTop ? targetRect.Top + featherRadius : targetRect.Top;
        var innerRight = featherRight ? targetRect.Right - featherRadius : targetRect.Right;
        var innerBottom = featherBottom ? targetRect.Bottom - featherRadius : targetRect.Bottom;

        if (innerLeft > innerRight)
        {
            var midX = (innerLeft + innerRight) * 0.5f;
            innerLeft = midX;
            innerRight = midX;
        }

        if (innerTop > innerBottom)
        {
            var midY = (innerTop + innerBottom) * 0.5f;
            innerTop = midY;
            innerBottom = midY;
        }

        return new BoundingBoxBlendInfo(
            featherRadius,
            featherLeft,
            featherTop,
            featherRight,
            featherBottom,
            new SKRect(innerLeft, innerTop, innerRight, innerBottom));
    }

    /// <summary>
    /// Evaluates a cubic smoothstep falloff at <paramref name="distance"/> within <paramref name="featherRadius"/>.
    /// </summary>
    public static float EvaluateSmoothstep(float distance, float featherRadius)
    {
        if (featherRadius <= 0f || distance >= featherRadius)
        {
            return 1f;
        }

        if (distance <= 0f)
        {
            return 0f;
        }

        var t = distance / featherRadius;
        return t * t * (3f - 2f * t);
    }

    /// <summary>
    /// Builds a 1D smoothstep alpha ramp of length <paramref name="length"/> for a single axis.
    /// </summary>
    public static float[] BuildAxisRamp(int length, float featherRadius, bool featherStart, bool featherEnd)
    {
        ArgumentOutOfRangeException.ThrowIfNegative(length);

        if (length == 0)
        {
            return [];
        }

        var ramp = new float[length];
        Array.Fill(ramp, 1f);

        if (featherRadius <= 0f)
        {
            return ramp;
        }

        for (var i = 0; i < length; i++)
        {
            if (featherStart)
            {
                ramp[i] = Math.Min(ramp[i], EvaluateSmoothstep(i, featherRadius));
            }

            if (featherEnd)
            {
                var distEnd = (length - 1) - i;
                ramp[i] = Math.Min(ramp[i], EvaluateSmoothstep(distEnd, featherRadius));
            }
        }

        return ramp;
    }
}

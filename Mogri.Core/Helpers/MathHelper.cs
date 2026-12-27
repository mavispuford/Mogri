using System.Globalization;

namespace Mogri.Helpers;

/// <summary>
/// Provides aspect ratio parsing, formatting, dimension clamping, and locked-ratio resolution math helpers.
/// </summary>
public static class MathHelper
{
    public static (double AspectRatioDouble, string AspectRatioString, int Gcd, int AspectWidth, int AspectHeight) CalculateAspectRatio(double width, double height)
    {
        if (!double.IsFinite(width) || !double.IsFinite(height) ||
            width < 1 || height < 1 ||
            width > int.MaxValue || height > int.MaxValue)
        {
            return (0, string.Empty, 0, 0, 0);
        }

        var intWidth = (int)width;
        var intHeight = (int)height;
        var gcd = GreatestCommonDivisor(intWidth, intHeight);
        if (gcd <= 0)
        {
            return (0, string.Empty, 0, 0, 0);
        }

        var aspectRatioDouble = width / height;
        var aspectWidth = intWidth / gcd;
        var aspectHeight = intHeight / gcd;
        var aspectRatioString = $"{aspectWidth}:{aspectHeight}";

        return (aspectRatioDouble, aspectRatioString, gcd, aspectWidth, aspectHeight);
    }

    public static int GreatestCommonDivisor(int a, int b)
    {
        return b == 0 ? a : GreatestCommonDivisor(b, a % b);
    }

    public static double ConstrainDimensionValue(double value)
    {
        if (!double.IsFinite(value))
        {
            return Constants.MinimumWidthHeight;
        }

        return double.Clamp(Math.Round(value / Constants.ResolutionValueDivisor) * Constants.ResolutionValueDivisor, Constants.MinimumWidthHeight, Constants.MaximumWidthHeight);
    }

    /// <summary>
    /// Parses a colon-separated aspect ratio string (e.g. "16:9" or "2.39:1") using invariant or current-culture number formatting.
    /// </summary>
    public static bool TryParseAspectRatio(string? input, out double aspectWidth, out double aspectHeight)
    {
        aspectWidth = 0;
        aspectHeight = 0;

        if (string.IsNullOrWhiteSpace(input))
        {
            return false;
        }

        var parts = input.Split(':');
        if (parts.Length != 2)
        {
            return false;
        }

        if (!tryParseAspectComponent(parts[0], out var parsedWidth) ||
            !tryParseAspectComponent(parts[1], out var parsedHeight) ||
            parsedWidth <= 0 ||
            parsedHeight <= 0)
        {
            return false;
        }

        aspectWidth = parsedWidth;
        aspectHeight = parsedHeight;
        return true;
    }

    private static bool tryParseAspectComponent(string text, out double value)
    {
        var trimmed = text.Trim();
        var parsed = double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                     double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value);

        if (!parsed || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        return true;
    }

    /// <summary>
    /// Formats an aspect ratio pair, reducing whole-integer ratios by their GCD and formatting decimals invariantly.
    /// </summary>
    public static string FormatAspectRatio(double aspectWidth, double aspectHeight)
    {
        if (!double.IsFinite(aspectWidth) || !double.IsFinite(aspectHeight) ||
            aspectWidth <= 0 || aspectHeight <= 0)
        {
            return string.Empty;
        }

        var isWholeWidth = aspectWidth >= 1 && aspectWidth <= int.MaxValue && Math.Abs(aspectWidth - Math.Round(aspectWidth)) < 1e-9;
        var isWholeHeight = aspectHeight >= 1 && aspectHeight <= int.MaxValue && Math.Abs(aspectHeight - Math.Round(aspectHeight)) < 1e-9;

        if (isWholeWidth && isWholeHeight)
        {
            var intWidth = (int)Math.Round(aspectWidth);
            var intHeight = (int)Math.Round(aspectHeight);
            var gcd = GreatestCommonDivisor(intWidth, intHeight);
            if (gcd > 0)
            {
                return $"{intWidth / gcd}:{intHeight / gcd}";
            }
        }

        var formattedWidth = aspectWidth.ToString("0.####", CultureInfo.InvariantCulture);
        var formattedHeight = aspectHeight.ToString("0.####", CultureInfo.InvariantCulture);
        if (formattedWidth == "0" || formattedHeight == "0")
        {
            formattedWidth = aspectWidth.ToString("0.########", CultureInfo.InvariantCulture);
            formattedHeight = aspectHeight.ToString("0.########", CultureInfo.InvariantCulture);
        }

        return $"{formattedWidth}:{formattedHeight}";
    }

    /// <summary>
    /// Computes multiple-of-8 dimensions matching the target aspect ratio and pixel budget, bounded by app min/max limits.
    /// </summary>
    public static (double Width, double Height) GetDimensionsForAspectRatio(double aspectRatio, double targetPixelBudget)
    {
        if (!double.IsFinite(aspectRatio) || !double.IsFinite(targetPixelBudget) ||
            aspectRatio <= 0 || targetPixelBudget <= 0)
        {
            return (0, 0);
        }

        var min = Constants.MinimumWidthHeight;
        var max = Constants.MaximumWidthHeight;
        var step = Constants.ResolutionValueDivisor;
        var budget = Math.Clamp(targetPixelBudget, min * min, max * max);

        var idealWidth = Math.Sqrt(budget * aspectRatio);
        var idealHeight = Math.Sqrt(budget / aspectRatio);

        if (idealWidth > max)
        {
            idealWidth = max;
            idealHeight = idealWidth / aspectRatio;
        }

        if (idealHeight > max)
        {
            idealHeight = max;
            idealWidth = idealHeight * aspectRatio;
        }

        if (idealWidth < min)
        {
            idealWidth = min;
            idealHeight = idealWidth / aspectRatio;
        }

        if (idealHeight < min)
        {
            idealHeight = min;
            idealWidth = idealHeight * aspectRatio;
        }

        idealWidth = Math.Clamp(idealWidth, min, max);
        idealHeight = Math.Clamp(idealHeight, min, max);

        var widthCandidates = new[]
        {
            Math.Clamp(Math.Floor(idealWidth / step) * step, min, max),
            Math.Clamp(Math.Ceiling(idealWidth / step) * step, min, max)
        };
        var heightCandidates = new[]
        {
            Math.Clamp(Math.Floor(idealHeight / step) * step, min, max),
            Math.Clamp(Math.Ceiling(idealHeight / step) * step, min, max)
        };

        var bestWidth = ConstrainDimensionValue(idealWidth);
        var bestHeight = ConstrainDimensionValue(idealHeight);
        var bestRatioError = double.PositiveInfinity;
        var bestAreaError = double.PositiveInfinity;
        var bestDistance = double.PositiveInfinity;

        foreach (var candidateWidth in widthCandidates)
        {
            foreach (var candidateHeight in heightCandidates)
            {
                var ratioError = Math.Abs(Math.Log((candidateWidth / candidateHeight) / aspectRatio));
                var areaError = Math.Abs(Math.Log((candidateWidth * candidateHeight) / budget));
                var distance = Math.Abs(candidateWidth - idealWidth) + Math.Abs(candidateHeight - idealHeight);

                const double tolerance = 1e-9;
                var isBetter = ratioError < bestRatioError - tolerance ||
                    (Math.Abs(ratioError - bestRatioError) <= tolerance && areaError < bestAreaError - tolerance) ||
                    (Math.Abs(ratioError - bestRatioError) <= tolerance && Math.Abs(areaError - bestAreaError) <= tolerance && distance < bestDistance);

                if (isBetter)
                {
                    bestWidth = candidateWidth;
                    bestHeight = candidateHeight;
                    bestRatioError = ratioError;
                    bestAreaError = areaError;
                    bestDistance = distance;
                }
            }
        }

        return (bestWidth, bestHeight);
    }

    /// <summary>
    /// Snaps a requested width to the nearest valid multiple-of-8 pair while preserving the locked aspect ratio within bounds.
    /// </summary>
    public static (double Width, double Height) CalculateLockedDimensionsFromWidth(double requestedWidth, double aspectRatio)
    {
        if (!double.IsFinite(requestedWidth) || !double.IsFinite(aspectRatio) || aspectRatio <= 0)
        {
            return (0, 0);
        }

        var min = Constants.MinimumWidthHeight;
        var max = Constants.MaximumWidthHeight;

        var rawMinWidth = Math.Max(min, min * aspectRatio);
        var rawMaxWidth = Math.Min(max, max * aspectRatio);

        if (rawMinWidth > rawMaxWidth)
        {
            return aspectRatio >= 1 ? (max, min) : (min, max);
        }

        var clampedWidth = Math.Clamp(requestedWidth, rawMinWidth, rawMaxWidth);
        var snappedWidth = ConstrainDimensionValue(clampedWidth);
        var snappedHeight = ConstrainDimensionValue(snappedWidth / aspectRatio);

        return (snappedWidth, snappedHeight);
    }

    /// <summary>
    /// Snaps a requested height to the nearest valid multiple-of-8 pair while preserving the locked aspect ratio within bounds.
    /// </summary>
    public static (double Width, double Height) CalculateLockedDimensionsFromHeight(double requestedHeight, double aspectRatio)
    {
        if (!double.IsFinite(requestedHeight) || !double.IsFinite(aspectRatio) || aspectRatio <= 0)
        {
            return (0, 0);
        }

        var min = Constants.MinimumWidthHeight;
        var max = Constants.MaximumWidthHeight;

        var rawMinHeight = Math.Max(min, min / aspectRatio);
        var rawMaxHeight = Math.Min(max, max / aspectRatio);

        if (rawMinHeight > rawMaxHeight)
        {
            return aspectRatio >= 1 ? (max, min) : (min, max);
        }

        var clampedHeight = Math.Clamp(requestedHeight, rawMinHeight, rawMaxHeight);
        var snappedHeight = ConstrainDimensionValue(clampedHeight);
        var snappedWidth = ConstrainDimensionValue(snappedHeight * aspectRatio);

        return (snappedWidth, snappedHeight);
    }

    public enum DimensionConstraint
    {
        UseMinimumWidthHeight,
        UseMaximumWidthHeight,
        ClosestMatch
    }

    public static (double Width, double Height) GetAspectCorrectConstrainedDimensions(double width, double height, double aspectWidth = 0, double aspectHeight = 0, DimensionConstraint dimensionConstraint = DimensionConstraint.UseMaximumWidthHeight)
    {
        if (width < 0 || height < 0)
        {
            return (0, 0);
        }

        if (aspectWidth == 0 || aspectHeight == 0)
        {
            var aspectRatioResult = CalculateAspectRatio(width, height);

            aspectWidth = aspectRatioResult.AspectWidth;
            aspectHeight = aspectRatioResult.AspectHeight;
        }

        if (aspectWidth <= 0 || aspectHeight <= 0)
        {
            return (0, 0);
        }

        var aspectRatio = aspectWidth / aspectHeight;
        var portrait = aspectWidth < aspectHeight;

        double targetWidth = width;
        double targetHeight = height;

        switch (dimensionConstraint)
        {
            case DimensionConstraint.UseMinimumWidthHeight:
                if (portrait)
                {
                    targetWidth = Constants.MinimumWidthHeight;
                    targetHeight = targetWidth / aspectRatio;
                }
                else
                {
                    targetHeight = Constants.MinimumWidthHeight;
                    targetWidth = targetHeight * aspectRatio;
                }

                break;
            case DimensionConstraint.UseMaximumWidthHeight:
                if (portrait)
                {
                    targetHeight = Constants.MaximumWidthHeight;
                    targetWidth = targetHeight * aspectRatio;
                }
                else
                {
                    targetWidth = Constants.MaximumWidthHeight;
                    targetHeight = targetWidth / aspectRatio;
                }
                break;
            case DimensionConstraint.ClosestMatch:
                var widthWithinBounds = width >= Constants.MinimumWidthHeight && width <= Constants.MaximumWidthHeight;
                var heightWithinBounds = height >= Constants.MinimumWidthHeight && height <= Constants.MaximumWidthHeight;

                var currentAspectRatio = CalculateAspectRatio(width, height);
                if (Math.Abs(currentAspectRatio.AspectRatioDouble - aspectRatio) > .001d)
                {
                    // Different aspect ratio was requested - Calculate using existing dimensions

                    if (portrait)
                    {
                        targetWidth = targetHeight * aspectRatio;
                    }
                    else
                    {
                        targetHeight = targetWidth / aspectRatio;
                    }

                    break;
                }


                if (widthWithinBounds && heightWithinBounds)
                {
                    // Target width/height were already set above the switch statement
                    break;
                }

                if (portrait)
                {
                    // Height is taller than max - Set it to max, then calculate target width
                    if (height > Constants.MaximumWidthHeight)
                    {
                        targetHeight = Constants.MaximumWidthHeight;
                        targetWidth = targetHeight * aspectRatio;
                    }
                    else if (height < Constants.MinimumWidthHeight)
                    {
                        // Height is less than minimum, instead calculate off the width
                        if (!widthWithinBounds)
                        {
                            targetWidth = Constants.MinimumWidthHeight;
                        }
                        else
                        {
                            targetWidth = width;
                        }

                        targetHeight = targetWidth / aspectRatio;
                    }
                }
                else
                {
                    // Width is wider than max - Set it to max, then calculate target height
                    if (width > Constants.MaximumWidthHeight)
                    {
                        targetWidth = Constants.MaximumWidthHeight;
                        targetHeight = targetWidth / aspectRatio;
                    }
                    else if (width < Constants.MinimumWidthHeight)
                    {
                        // Width is less than minimum, instead calculate off the height
                        if (!heightWithinBounds)
                        {
                            targetHeight = Constants.MinimumWidthHeight;
                        }
                        else
                        {
                            targetHeight = height;
                        }

                        targetWidth = targetHeight * aspectRatio;
                    }
                }


                break;
            default:
                break;
        }

        // Make sure resulting dimensions are multiples of Constants.ResolutionValueDivisor
        var constrainedWidth = ConstrainDimensionValue(targetWidth);
        var constrainedHeight = ConstrainDimensionValue(targetHeight);

        return (constrainedWidth, constrainedHeight);
    }
}

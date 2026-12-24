namespace Mogri.Helpers;

/// <summary>
/// Calculates balanced grid dimensions for color swatches so they evenly fill the available width
/// with consistent horizontal and vertical spacing while honoring a minimum touch-target size.
/// </summary>
public static class SwatchGridLayoutHelper
{
    public const double DefaultMinSwatchSize = 44.0;
    public const double DefaultSpacing = 8.0;
    public const int FallbackColumnCount = 5;

    /// <summary>
    /// Computes the column count, row count, and square swatch size for the given container width and item count.
    /// </summary>
    public static (int Columns, int Rows, double SwatchSize) CalculateLayout(
        double containerWidth,
        int itemCount,
        double minSwatchSize = DefaultMinSwatchSize,
        double spacing = DefaultSpacing)
    {
        if (itemCount <= 0)
        {
            return (0, 0, 0);
        }

        var safeMin = double.IsNaN(minSwatchSize) || double.IsInfinity(minSwatchSize) || minSwatchSize <= 0
            ? DefaultMinSwatchSize
            : minSwatchSize;

        var safeSpacing = double.IsNaN(spacing) || double.IsInfinity(spacing) || spacing < 0
            ? 0.0
            : spacing;

        if (double.IsNaN(containerWidth) || double.IsInfinity(containerWidth) || containerWidth <= 0)
        {
            var fallbackColumns = Math.Min(itemCount, FallbackColumnCount);
            var fallbackRows = (itemCount + fallbackColumns - 1) / fallbackColumns;
            return (fallbackColumns, fallbackRows, safeMin);
        }

        var columns = Math.Max(1, (int)Math.Floor((containerWidth + safeSpacing) / (safeMin + safeSpacing)));
        var swatchSize = (containerWidth - safeSpacing * (columns - 1)) / columns;
        var rows = (itemCount + columns - 1) / columns;

        return (columns, rows, swatchSize);
    }
}

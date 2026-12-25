namespace Mogri.Helpers;

/// <summary>
/// Calculates layout dimensions for generated image result tiles.
/// </summary>
public static class ResultTileLayoutHelper
{
    public const double DefaultColumnSpacing = 12.0;
    public const double MinAspectRatio = 0.25;
    public const double MaxAspectRatio = 4.0;

    /// <summary>
    /// Computes the aspect ratio (<c>width / height</c>), defaulting to <c>1.0</c> when dimensions are unknown or invalid.
    /// </summary>
    public static double GetAspectRatio(double width, double height)
    {
        if (double.IsNaN(width) || double.IsInfinity(width) ||
            double.IsNaN(height) || double.IsInfinity(height) ||
            width <= 0 || height <= 0)
        {
            return 1.0;
        }

        return width / height;
    }

    /// <summary>
    /// Calculates the display width and height for a result tile using a 1-column layout for a single image
    /// (constrained to <paramref name="containerHeight"/> when positive while preserving aspect ratio)
    /// and a 2-column layout for two or more images (including 5+).
    /// </summary>
    public static (double Width, double Height) CalculateTileSize(
        double containerWidth,
        int itemCount,
        double aspectRatio,
        double columnSpacing = DefaultColumnSpacing,
        double containerHeight = 0)
    {
        if (double.IsNaN(containerWidth) || double.IsInfinity(containerWidth) ||
            containerWidth <= 0 || itemCount <= 0)
        {
            return (0, 0);
        }

        var safeSpacing = double.IsNaN(columnSpacing) || double.IsInfinity(columnSpacing) || columnSpacing < 0
            ? 0
            : columnSpacing;

        var tileWidth = itemCount == 1
            ? containerWidth
            : Math.Max(0, (containerWidth - safeSpacing * 2) / 2.0);

        var safeRatio = double.IsNaN(aspectRatio) || double.IsInfinity(aspectRatio) || aspectRatio <= 0
            ? 1.0
            : Math.Clamp(aspectRatio, MinAspectRatio, MaxAspectRatio);

        var tileHeight = tileWidth / safeRatio;

        if (itemCount == 1 &&
            !double.IsNaN(containerHeight) &&
            !double.IsInfinity(containerHeight) &&
            containerHeight > 0 &&
            tileHeight > containerHeight)
        {
            tileHeight = containerHeight;
            tileWidth = tileHeight * safeRatio;
        }

        return (tileWidth, tileHeight);
    }
}

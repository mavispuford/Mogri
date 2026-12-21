using SkiaSharp;

namespace Mogri.Models;

/// <summary>
/// Describes the inward feathering geometry for a bounding-box stitch region.
/// </summary>
public readonly record struct BoundingBoxBlendInfo(
    float FeatherRadius,
    bool FeatherLeft,
    bool FeatherTop,
    bool FeatherRight,
    bool FeatherBottom,
    SKRect InnerCoreRect)
{
    /// <summary>
    /// Gets a value indicating whether at least one edge has a positive feather radius.
    /// </summary>
    public bool HasFeather => FeatherRadius > 0f && (FeatherLeft || FeatherTop || FeatherRight || FeatherBottom);
}

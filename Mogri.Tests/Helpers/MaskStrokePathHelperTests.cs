using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class MaskStrokePathHelperTests
{
    [Fact]
    public void BuildStrokePath_WithNullPoints_ReturnsNull()
    {
        // Arrange
        IReadOnlyList<SKPoint>? points = null;

        // Act
        using var path = MaskStrokePathHelper.BuildStrokePath(points);

        // Assert
        Assert.Null(path);
    }

    [Fact]
    public void BuildStrokePath_WithEmptyPoints_ReturnsNull()
    {
        // Arrange
        IReadOnlyList<SKPoint> points = Array.Empty<SKPoint>();

        // Act
        using var path = MaskStrokePathHelper.BuildStrokePath(points);

        // Assert
        Assert.Null(path);
    }
}

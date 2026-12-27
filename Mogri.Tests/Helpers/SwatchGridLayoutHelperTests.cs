using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class SwatchGridLayoutHelperTests
{
    [Theory]
    [InlineData(280, 14, 5, 3)]
    [InlineData(310, 14, 6, 3)]
    [InlineData(350, 14, 6, 3)]
    [InlineData(388, 14, 7, 2)]
    [InlineData(280, 48, 5, 10)]
    [InlineData(310, 48, 6, 8)]
    [InlineData(350, 48, 6, 8)]
    [InlineData(388, 48, 7, 7)]
    public void CalculateLayout_StandardWidths_FillsWidthEvenlyWithMinimumTouchTarget(
        double containerWidth,
        int itemCount,
        int expectedColumns,
        int expectedRows)
    {
        // Arrange
        const double minSize = 44.0;
        const double spacing = 8.0;

        // Act
        var (columns, rows, swatchSize) = SwatchGridLayoutHelper.CalculateLayout(
            containerWidth,
            itemCount,
            minSize,
            spacing);

        // Assert
        Assert.Equal(expectedColumns, columns);
        Assert.Equal(expectedRows, rows);
        Assert.True(swatchSize >= minSize);
        Assert.Equal(containerWidth, columns * swatchSize + (columns - 1) * spacing, precision: 5);
    }

    [Theory]
    [InlineData(0, 14, 5, 3)]
    [InlineData(-100, 14, 5, 3)]
    [InlineData(double.NaN, 3, 3, 1)]
    public void CalculateLayout_InvalidWidth_UsesFallbackColumnCount(
        double containerWidth,
        int itemCount,
        int expectedColumns,
        int expectedRows)
    {
        // Arrange & Act
        var (columns, rows, swatchSize) = SwatchGridLayoutHelper.CalculateLayout(containerWidth, itemCount);

        // Assert
        Assert.Equal(expectedColumns, columns);
        Assert.Equal(expectedRows, rows);
        Assert.Equal(SwatchGridLayoutHelper.DefaultMinSwatchSize, swatchSize);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void CalculateLayout_EmptyItemCount_ReturnsZeros(int itemCount)
    {
        // Arrange & Act
        var result = SwatchGridLayoutHelper.CalculateLayout(310, itemCount);

        // Assert
        Assert.Equal((0, 0, 0), result);
    }
}

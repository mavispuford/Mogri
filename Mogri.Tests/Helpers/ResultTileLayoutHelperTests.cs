using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ResultTileLayoutHelperTests
{
    [Fact]
    public void CalculateTileSize_SingleImage_UsesFullContainerWidth()
    {
        // Arrange
        const double containerWidth = 400;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(containerWidth, itemCount: 1, aspectRatio: 1.0);

        // Assert
        Assert.Equal(400, width, precision: 3);
        Assert.Equal(400, height, precision: 3);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(3)]
    [InlineData(4)]
    [InlineData(5)]
    [InlineData(8)]
    public void CalculateTileSize_TwoOrMoreImages_UsesTwoColumnLayout(int itemCount)
    {
        // Arrange
        const double containerWidth = 400;
        const double spacing = 12;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(containerWidth, itemCount, aspectRatio: 1.0, spacing);

        // Assert
        Assert.Equal(188, width, precision: 3);
        Assert.Equal(188, height, precision: 3);
    }

    [Fact]
    public void CalculateTileSize_LandscapeAndPortraitAspectRatios_PreservesRatio()
    {
        // Arrange
        const double containerWidth = 400;

        // Act
        var (landscapeWidth, landscapeHeight) = ResultTileLayoutHelper.CalculateTileSize(containerWidth, itemCount: 1, aspectRatio: 2.0);
        var (portraitWidth, portraitHeight) = ResultTileLayoutHelper.CalculateTileSize(containerWidth, itemCount: 1, aspectRatio: 0.5);

        // Assert
        Assert.Equal(400, landscapeWidth, precision: 3);
        Assert.Equal(200, landscapeHeight, precision: 3);
        Assert.Equal(400, portraitWidth, precision: 3);
        Assert.Equal(800, portraitHeight, precision: 3);
    }

    [Theory]
    [InlineData(0.01, 0.25)]
    [InlineData(100.0, 4.0)]
    public void CalculateTileSize_ExtremeAspectRatio_ClampsToBounds(double rawRatio, double expectedRatio)
    {
        // Arrange
        const double containerWidth = 400;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(containerWidth, itemCount: 1, aspectRatio: rawRatio);

        // Assert
        Assert.Equal(400, width, precision: 3);
        Assert.Equal(400 / expectedRatio, height, precision: 3);
    }

    [Theory]
    [InlineData(0, 512)]
    [InlineData(512, 0)]
    [InlineData(-100, 512)]
    [InlineData(double.NaN, 512)]
    [InlineData(512, double.PositiveInfinity)]
    public void GetAspectRatio_InvalidDimensions_DefaultsToSquare(double width, double height)
    {
        // Arrange & Act
        var ratio = ResultTileLayoutHelper.GetAspectRatio(width, height);

        // Assert
        Assert.Equal(1.0, ratio);
    }

    [Fact]
    public void CalculateTileSize_SinglePortraitImageExceedingContainerHeight_ScalesDownPreservingAspectRatio()
    {
        // Arrange
        const double containerWidth = 360;
        const double containerHeight = 420;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(
            containerWidth,
            itemCount: 1,
            aspectRatio: 0.5,
            containerHeight: containerHeight);

        // Assert
        Assert.Equal(210, width, precision: 3);
        Assert.Equal(420, height, precision: 3);
    }

    [Fact]
    public void CalculateTileSize_SingleSquareImageExceedingContainerHeight_FitsWithinContainerHeight()
    {
        // Arrange
        const double containerWidth = 400;
        const double containerHeight = 320;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(
            containerWidth,
            itemCount: 1,
            aspectRatio: 1.0,
            containerHeight: containerHeight);

        // Assert
        Assert.Equal(320, width, precision: 3);
        Assert.Equal(320, height, precision: 3);
    }

    [Fact]
    public void CalculateTileSize_SingleLandscapeImageWithinContainerHeight_UsesFullWidth()
    {
        // Arrange
        const double containerWidth = 400;
        const double containerHeight = 420;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(
            containerWidth,
            itemCount: 1,
            aspectRatio: 2.0,
            containerHeight: containerHeight);

        // Assert
        Assert.Equal(400, width, precision: 3);
        Assert.Equal(200, height, precision: 3);
    }

    [Fact]
    public void CalculateTileSize_MultipleImages_IgnoresContainerHeightForScrollingGrid()
    {
        // Arrange
        const double containerWidth = 400;
        const double containerHeight = 200;

        // Act
        var (width, height) = ResultTileLayoutHelper.CalculateTileSize(
            containerWidth,
            itemCount: 4,
            aspectRatio: 0.5,
            containerHeight: containerHeight);

        // Assert
        Assert.Equal(188, width, precision: 3);
        Assert.Equal(376, height, precision: 3);
    }

    [Fact]
    public void CalculateTileSize_ZeroContainerOrItems_ReturnsZero()
    {
        // Arrange & Act
        var zeroContainer = ResultTileLayoutHelper.CalculateTileSize(0, itemCount: 2, aspectRatio: 1.0);
        var zeroItems = ResultTileLayoutHelper.CalculateTileSize(400, itemCount: 0, aspectRatio: 1.0);

        // Assert
        Assert.Equal((0, 0), zeroContainer);
        Assert.Equal((0, 0), zeroItems);
    }
}

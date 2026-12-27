using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class MathHelperTests
{
    [Theory]
    [InlineData(12, 8, 4)]
    [InlineData(1920, 1080, 120)]
    [InlineData(7, 13, 1)]
    [InlineData(0, 5, 5)]
    [InlineData(100, 100, 100)]
    public void GreatestCommonDivisor_ReturnsExpectedValues(int a, int b, int expected)
    {
        var result = MathHelper.GreatestCommonDivisor(a, b);

        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(1920, 1080, "16:9", 16, 9)]
    [InlineData(1024, 1024, "1:1", 1, 1)]
    public void CalculateAspectRatio_ValidDimensions_ReturnsExpectedValues(
        double width,
        double height,
        string expectedAspectRatio,
        int expectedAspectWidth,
        int expectedAspectHeight)
    {
        var result = MathHelper.CalculateAspectRatio(width, height);

        Assert.Equal(expectedAspectRatio, result.AspectRatioString);
        Assert.Equal(expectedAspectWidth, result.AspectWidth);
        Assert.Equal(expectedAspectHeight, result.AspectHeight);
    }

    [Fact]
    public void CalculateAspectRatio_ZeroWidth_ReturnsEmptyResult()
    {
        var result = MathHelper.CalculateAspectRatio(0, 1080);

        Assert.Equal(0, result.AspectRatioDouble);
        Assert.Equal(string.Empty, result.AspectRatioString);
        Assert.Equal(0, result.Gcd);
        Assert.Equal(0, result.AspectWidth);
        Assert.Equal(0, result.AspectHeight);
    }

    [Fact]
    public void CalculateAspectRatio_NegativeWidth_ReturnsEmptyResult()
    {
        var result = MathHelper.CalculateAspectRatio(-1, 1080);

        Assert.Equal(0, result.AspectRatioDouble);
        Assert.Equal(string.Empty, result.AspectRatioString);
        Assert.Equal(0, result.Gcd);
        Assert.Equal(0, result.AspectWidth);
        Assert.Equal(0, result.AspectHeight);
    }

    [Theory]
    [InlineData(0.5, 0.5)]
    [InlineData(0.5, 100)]
    [InlineData(100, 0.5)]
    [InlineData(double.NaN, 100)]
    [InlineData(double.PositiveInfinity, 100)]
    public void CalculateAspectRatio_FractionalOrNonFiniteDimensions_ReturnsEmptyResult(double width, double height)
    {
        // Arrange & Act
        var result = MathHelper.CalculateAspectRatio(width, height);

        // Assert
        Assert.Equal(0, result.AspectRatioDouble);
        Assert.Equal(string.Empty, result.AspectRatioString);
        Assert.Equal(0, result.Gcd);
        Assert.Equal(0, result.AspectWidth);
        Assert.Equal(0, result.AspectHeight);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_FractionalInput_ReturnsZeroesWithoutNaN()
    {
        // Arrange & Act
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(0.5, 0.5);

        // Assert
        Assert.Equal(0, result.Width);
        Assert.Equal(0, result.Height);
    }

    [Theory]
    [InlineData(1024, 1024)]
    [InlineData(1023, 1024)]
    [InlineData(50, 64)]
    [InlineData(3000, 2048)]
    [InlineData(69, 72)]
    public void ConstrainDimensionValue_ReturnsExpectedValue(double input, double expected)
    {
        var result = MathHelper.ConstrainDimensionValue(input);

        Assert.Equal(expected, result);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_UseMaximumWidthHeight_LandscapeSetsWidthToMax()
    {
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(
            1920,
            1080,
            dimensionConstraint: MathHelper.DimensionConstraint.UseMaximumWidthHeight);

        Assert.Equal(Constants.MaximumWidthHeight, result.Width);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_UseMinimumWidthHeight_PortraitSetsWidthToMin()
    {
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(
            1080,
            1920,
            dimensionConstraint: MathHelper.DimensionConstraint.UseMinimumWidthHeight);

        Assert.Equal(Constants.MinimumWidthHeight, result.Width);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_NegativeInput_ReturnsZeroes()
    {
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(
            -1,
            1080,
            dimensionConstraint: MathHelper.DimensionConstraint.ClosestMatch);

        Assert.Equal(0, result.Width);
        Assert.Equal(0, result.Height);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_ClosestMatch_InRangeDimensionsStayConstrained()
    {
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(
            1024,
            768,
            dimensionConstraint: MathHelper.DimensionConstraint.ClosestMatch);

        Assert.Equal(1024, result.Width);
        Assert.Equal(768, result.Height);
    }

    [Fact]
    public void GetAspectCorrectConstrainedDimensions_ResultAlwaysUsesResolutionDivisor()
    {
        var result = MathHelper.GetAspectCorrectConstrainedDimensions(
            1001,
            777,
            dimensionConstraint: MathHelper.DimensionConstraint.UseMaximumWidthHeight);

        Assert.Equal(0, result.Width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, result.Height % Constants.ResolutionValueDivisor);
    }

    [Theory]
    [InlineData("16:9", 16, 9)]
    [InlineData(" 3 : 4 ", 3, 4)]
    [InlineData("195:422", 195, 422)]
    [InlineData("2.39:1", 2.39, 1)]
    [InlineData("1.85:1", 1.85, 1)]
    public void TryParseAspectRatio_ValidInput_ReturnsTrueAndParsedValues(
        string input,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange & Act
        var parsed = MathHelper.TryParseAspectRatio(input, out var aspectWidth, out var aspectHeight);

        // Assert
        Assert.True(parsed);
        Assert.Equal(expectedWidth, aspectWidth, 6);
        Assert.Equal(expectedHeight, aspectHeight, 6);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("16")]
    [InlineData("16:9:1")]
    [InlineData("0:9")]
    [InlineData("-4:3")]
    [InlineData("abc:def")]
    [InlineData("NaN:1")]
    [InlineData("Infinity:1")]
    public void TryParseAspectRatio_InvalidInput_ReturnsFalse(string? input)
    {
        // Arrange & Act
        var parsed = MathHelper.TryParseAspectRatio(input, out var aspectWidth, out var aspectHeight);

        // Assert
        Assert.False(parsed);
        Assert.Equal(0, aspectWidth);
        Assert.Equal(0, aspectHeight);
    }

    [Theory]
    [InlineData(16, 9, "16:9")]
    [InlineData(1920, 1080, "16:9")]
    [InlineData(1170, 2532, "195:422")]
    [InlineData(2.39, 1, "2.39:1")]
    [InlineData(1, 2.39, "1:2.39")]
    [InlineData(0, 10, "")]
    [InlineData(double.NaN, 10, "")]
    public void FormatAspectRatio_ReturnsExpectedString(double width, double height, string expected)
    {
        // Arrange & Act
        var result = MathHelper.FormatAspectRatio(width, height);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(1.0, 1024 * 1024, 1024, 1024)]
    [InlineData(3.0 / 4.0, 1024 * 1024, 888, 1184)]
    [InlineData(4.0 / 3.0, 1024 * 1024, 1184, 888)]
    [InlineData(9.0 / 16.0, 1024 * 1024, 768, 1368)]
    [InlineData(16.0 / 9.0, 1024 * 1024, 1368, 768)]
    [InlineData(1.0, 512 * 512, 512, 512)]
    [InlineData(3.0 / 4.0, 512 * 512, 440, 584)]
    [InlineData(4.0 / 3.0, 512 * 512, 584, 440)]
    [InlineData(9.0 / 16.0, 512 * 512, 384, 680)]
    [InlineData(16.0 / 9.0, 512 * 512, 680, 384)]
    public void GetDimensionsForAspectRatio_PresetBudgets_ReturnsSymmetricMultipleOfEightDimensions(
        double aspectRatio,
        double budget,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange & Act
        var (width, height) = MathHelper.GetDimensionsForAspectRatio(aspectRatio, budget);

        // Assert
        Assert.Equal(expectedWidth, width);
        Assert.Equal(expectedHeight, height);
        Assert.Equal(0, width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, height % Constants.ResolutionValueDivisor);
    }

    [Theory]
    [InlineData(100.0, 1024 * 1024)]
    [InlineData(0.01, 1024 * 1024)]
    [InlineData(1170.0 / 2532.0, 1024 * 1024)]
    [InlineData(2.39, 1024 * 1024)]
    public void GetDimensionsForAspectRatio_ArbitraryAndExtremeRatios_StayWithinBoundsAndDivisibleByEight(
        double aspectRatio,
        double budget)
    {
        // Arrange & Act
        var (width, height) = MathHelper.GetDimensionsForAspectRatio(aspectRatio, budget);

        // Assert
        Assert.InRange(width, Constants.MinimumWidthHeight, Constants.MaximumWidthHeight);
        Assert.InRange(height, Constants.MinimumWidthHeight, Constants.MaximumWidthHeight);
        Assert.Equal(0, width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, height % Constants.ResolutionValueDivisor);
    }

    [Fact]
    public void GetDimensionsForAspectRatio_InvalidInputs_ReturnsZeroes()
    {
        // Arrange & Act
        var zeroRatio = MathHelper.GetDimensionsForAspectRatio(0, 1024 * 1024);
        var zeroBudget = MathHelper.GetDimensionsForAspectRatio(16.0 / 9.0, 0);

        // Assert
        Assert.Equal((0, 0), zeroRatio);
        Assert.Equal((0, 0), zeroBudget);
    }

    [Theory]
    [InlineData(1024, 1.0, 1024, 1024)]
    [InlineData(1024, 16.0 / 9.0, 1024, 576)]
    [InlineData(800, 4.0 / 3.0, 800, 600)]
    [InlineData(5000, 16.0 / 9.0, 2048, 1152)]
    [InlineData(10, 16.0 / 9.0, 112, 64)]
    [InlineData(1000, 1170.0 / 2532.0, 944, 2040)]
    public void CalculateLockedDimensionsFromWidth_ReturnsSnappedInBoundsPair(
        double requestedWidth,
        double aspectRatio,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange & Act
        var (width, height) = MathHelper.CalculateLockedDimensionsFromWidth(requestedWidth, aspectRatio);

        // Assert
        Assert.Equal(expectedWidth, width);
        Assert.Equal(expectedHeight, height);
        Assert.Equal(0, width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, height % Constants.ResolutionValueDivisor);
    }

    [Theory]
    [InlineData(1024, 1.0, 1024, 1024)]
    [InlineData(576, 16.0 / 9.0, 1024, 576)]
    [InlineData(600, 4.0 / 3.0, 800, 600)]
    [InlineData(5000, 16.0 / 9.0, 2048, 1152)]
    [InlineData(10, 16.0 / 9.0, 112, 64)]
    [InlineData(1000, 1170.0 / 2532.0, 464, 1000)]
    public void CalculateLockedDimensionsFromHeight_ReturnsSnappedInBoundsPair(
        double requestedHeight,
        double aspectRatio,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange & Act
        var (width, height) = MathHelper.CalculateLockedDimensionsFromHeight(requestedHeight, aspectRatio);

        // Assert
        Assert.Equal(expectedWidth, width);
        Assert.Equal(expectedHeight, height);
        Assert.Equal(0, width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, height % Constants.ResolutionValueDivisor);
    }

    [Fact]
    public void CalculateLockedDimensions_ExtremeRatio_ClampsToOpposingBounds()
    {
        // Arrange & Act
        var wideFromWidth = MathHelper.CalculateLockedDimensionsFromWidth(1024, 100);
        var tallFromHeight = MathHelper.CalculateLockedDimensionsFromHeight(1024, 0.01);

        // Assert
        Assert.Equal((Constants.MaximumWidthHeight, Constants.MinimumWidthHeight), wideFromWidth);
        Assert.Equal((Constants.MinimumWidthHeight, Constants.MaximumWidthHeight), tallFromHeight);
    }
}

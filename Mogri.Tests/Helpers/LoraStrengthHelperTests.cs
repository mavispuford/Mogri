using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class LoraStrengthHelperTests
{
    [Theory]
    [InlineData(-1.0, 0.0)]
    [InlineData(-0.001, 0.0)]
    [InlineData(0.0, 0.0)]
    [InlineData(0.02, 0.0)]
    [InlineData(0.025, 0.05)]
    [InlineData(0.73, 0.75)]
    [InlineData(1.0, 1.0)]
    [InlineData(1.98, 2.0)]
    [InlineData(3.5, 2.0)]
    [InlineData(double.NaN, 0.0)]
    [InlineData(double.PositiveInfinity, 0.0)]
    public void SnapToSliderStep_VariousValues_SnapsToStepAndClamps(double input, double expected)
    {
        // Arrange
        var value = input;

        // Act
        var result = LoraStrengthHelper.SnapToSliderStep(value);

        // Assert
        Assert.Equal(expected, result, precision: 6);
    }

    [Theory]
    [InlineData(0.0, "0.0")]
    [InlineData(1.0, "1.0")]
    [InlineData(0.75, "0.75")]
    [InlineData(0.734, "0.734")]
    [InlineData(0.125, "0.125")]
    [InlineData(0.004, "0.004")]
    [InlineData(-0.5, "-0.5")]
    [InlineData(3.5, "3.5")]
    public void FormatStrength_VariousValues_FormatsConcisely(double input, string expected)
    {
        // Arrange & Act
        var result = LoraStrengthHelper.FormatStrength(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatStrength_NegativeZero_NormalizesToZero()
    {
        // Arrange & Act
        var result = LoraStrengthHelper.FormatStrength(-0.0);

        // Assert
        Assert.Equal("0.0", result);
    }

    [Theory]
    [InlineData("0", true, 0.0)]
    [InlineData("-0.0", true, 0.0)]
    [InlineData("1.25", true, 1.25)]
    [InlineData("-0.5", true, -0.5)]
    [InlineData("3.5", true, 3.5)]
    [InlineData("  0.8  ", true, 0.8)]
    [InlineData("2e100", false, 0.0)]
    [InlineData("1e5", false, 0.0)]
    [InlineData("", false, 0.0)]
    [InlineData("   ", false, 0.0)]
    [InlineData("-", false, 0.0)]
    [InlineData("abc", false, 0.0)]
    [InlineData("NaN", false, 0.0)]
    [InlineData("Infinity", false, 0.0)]
    public void TryParseStrength_VariousInputs_ReturnsExpectedResult(
        string? input,
        bool expectedSuccess,
        double expectedValue)
    {
        // Arrange
        var text = input;

        // Act
        var success = LoraStrengthHelper.TryParseStrength(text, out var value);

        // Assert
        Assert.Equal(expectedSuccess, success);
        Assert.Equal(expectedValue, value, precision: 6);
        Assert.False(double.IsNegative(value) && value == 0.0);
    }
}

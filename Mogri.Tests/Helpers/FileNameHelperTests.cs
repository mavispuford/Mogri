using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class FileNameHelperTests
{
    [Theory]
    [InlineData("Lone Tree on a Hill", "lone_tree_on_a_hill")]
    [InlineData("test", "test")]
    [InlineData("day/night", "daynight")]
    [InlineData("50/50 split", "5050_split")]
    [InlineData("path\\to:file?name*\"<>|", "pathtofilename")]
    [InlineData("line1\r\nline2\t  line3", "line1_line2_line3")]
    [InlineData("  ___hello___world___  ", "hello_world")]
    [InlineData("..leading and trailing..", "leading_and_trailing")]
    public void SanitizePrompt_WithVariousPrompts_ReturnsSafeLowercaseSlug(string prompt, string expected)
    {
        // Arrange & Act
        var actual = FileNameHelper.SanitizePrompt(prompt);

        // Assert
        Assert.Equal(expected, actual);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   \r\n\t  ")]
    [InlineData("///\\:*?\"<>|")]
    [InlineData("...___...")]
    public void SanitizePrompt_WhenEmptyOrOnlyInvalidCharacters_ReturnsFallbackName(string? prompt)
    {
        // Arrange & Act
        var actual = FileNameHelper.SanitizePrompt(prompt);

        // Assert
        Assert.Equal(FileNameHelper.DefaultFallbackFileName, actual);
    }

    [Fact]
    public void SanitizePrompt_WhenExceedingMaxLength_TruncatesAndTrimsTrailingSeparators()
    {
        // Arrange
        var prompt = "alpha beta gamma delta";

        // Act
        var actual = FileNameHelper.SanitizePrompt(prompt, maxLength: 11);

        // Assert
        Assert.Equal("alpha_beta", actual);
    }

    [Fact]
    public void SanitizePrompt_WhenBoundaryHitsSurrogatePair_DoesNotSplitEmoji()
    {
        // Arrange
        var prompt = "ab😀cd";

        // Act
        var actual = FileNameHelper.SanitizePrompt(prompt, maxLength: 3);

        // Assert
        Assert.Equal("ab", actual);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-5)]
    public void SanitizePrompt_WhenMaxLengthNotPositive_ThrowsArgumentOutOfRangeException(int maxLength)
    {
        // Arrange & Act & Assert
        Assert.Throws<ArgumentOutOfRangeException>(() => FileNameHelper.SanitizePrompt("prompt", maxLength));
    }
}

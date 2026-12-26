using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class SearchableOptionHelperTests
{
    [Theory]
    [InlineData(null, "", null)]
    [InlineData("", "", null)]
    [InlineData("   ", "", null)]
    [InlineData("juggernautXL.safetensors", "juggernautXL.safetensors", null)]
    [InlineData("SDXL\\realistic\\juggernautXL.safetensors", "juggernautXL.safetensors", "SDXL / realistic")]
    [InlineData("loras/styles/watercolor.safetensors", "watercolor.safetensors", "loras / styles")]
    [InlineData("  /folder\\sub/  model.safetensors  ", "model.safetensors", "folder / sub")]
    public void SplitDisplayPath_VariousInputs_SplitsLeafAndFolderSubtitle(
        string? input,
        string expectedTitle,
        string? expectedSubtitle)
    {
        // Arrange & Act
        var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(input);

        // Assert
        Assert.Equal(expectedTitle, title);
        Assert.Equal(expectedSubtitle, subtitle);
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData("", true)]
    [InlineData("   ", true)]
    [InlineData("jug", true)]
    [InlineData("SDXL realistic", true)]
    [InlineData("realistic JUGGERNAUT", true)]
    [InlineData("sdxl anime", false)]
    [InlineData("missing", false)]
    public void MatchesQuery_MultiTokenSearch_MatchesAllTokensAcrossFields(
        string? query,
        bool expectedMatch)
    {
        // Arrange
        var folder = "SDXL / realistic";
        var title = "juggernautXL_ragnarok.safetensors";

        // Act
        var matched = SearchableOptionHelper.MatchesQuery(query, folder, title);

        // Assert
        Assert.Equal(expectedMatch, matched);
    }

    [Fact]
    public void MatchesQuery_EmptyFieldsWithNonEmptyQuery_ReturnsFalse()
    {
        // Arrange & Act
        var matched = SearchableOptionHelper.MatchesQuery("flux");

        // Assert
        Assert.False(matched);
    }
}

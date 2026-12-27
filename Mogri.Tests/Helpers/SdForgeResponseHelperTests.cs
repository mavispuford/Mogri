using System.Text;
using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class SdForgeResponseHelperTests
{
    [Fact]
    public void ParseSeedsFromInfo_WithAllSeedsArray_ReturnsAllSeeds()
    {
        // Arrange
        const string info = """{"all_seeds":[101,102,103],"seed":999}""";

        // Act
        var result = SdForgeResponseHelper.ParseSeedsFromInfo(info);

        // Assert
        Assert.Equal([101L, 102L, 103L], result);
    }

    [Fact]
    public void ParseSeedsFromInfo_WithSingleSeed_ReturnsSingleSeedList()
    {
        // Arrange
        const string info = """{"seed":424242}""";

        // Act
        var result = SdForgeResponseHelper.ParseSeedsFromInfo(info);

        // Assert
        Assert.Equal([424242L], result);
    }

    [Fact]
    public void ParseSeedsFromInfo_WithRawNumericString_ReturnsParsedSeed()
    {
        // Arrange
        const string info = "9876543210";

        // Act
        var result = SdForgeResponseHelper.ParseSeedsFromInfo(info);

        // Assert
        Assert.Equal([9876543210L], result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-seed")]
    [InlineData("{invalid")]
    [InlineData("{}")]
    public void ParseSeedsFromInfo_WithMissingOrInvalidPayload_ReturnsNull(string? info)
    {
        // Arrange

        // Act
        var result = SdForgeResponseHelper.ParseSeedsFromInfo(info);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ParseModulesAsync_WithVaeAndEncoderEntries_SeparatesCorrectly()
    {
        // Arrange
        const string json = """
            [
              { "model_name": "ae", "filename": "/models/VAE/ae.safetensors" },
              { "model_name": "sdxl_vae", "filename": "C:\\models\\vae\\sdxl_vae.safetensors" },
              { "model_name": "t5xxl", "filename": "/models/text_encoder/t5xxl.safetensors" },
              { "model_name": "", "filename": "/models/VAE/ignored.safetensors" },
              { "model_name": "missing_path" }
            ]
            """;
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        // Act
        var (vaes, textEncoders) = await SdForgeResponseHelper.ParseModulesAsync(stream);

        // Assert
        Assert.Equal(["ae", "sdxl_vae"], vaes);
        Assert.Equal(["t5xxl"], textEncoders);
    }

    [Theory]
    [InlineData("{invalid")]
    [InlineData("{}")]
    public async Task ParseModulesAsync_WithMalformedOrNonArrayJson_ReturnsEmptyLists(string json)
    {
        // Arrange
        using var stream = new MemoryStream(Encoding.UTF8.GetBytes(json));

        // Act
        var (vaes, textEncoders) = await SdForgeResponseHelper.ParseModulesAsync(stream);

        // Assert
        Assert.Empty(vaes);
        Assert.Empty(textEncoders);
    }
}

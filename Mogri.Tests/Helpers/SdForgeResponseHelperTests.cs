using System.Text;
using Mogri.Enums;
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

    [Theory]
    [InlineData("/Users/me/flux-work/sd-webui-forge-neo/models/Stable-diffusion/Krea2/custom.safetensors", "Krea2/custom.safetensors")]
    [InlineData("C:\\flux\\models\\checkpoints\\SDXL\\merge.safetensors", "SDXL\\merge.safetensors")]
    [InlineData("/Users/me/flux-dir/custom_model.safetensors", "custom_model.safetensors")]
    [InlineData("", null)]
    [InlineData(null, null)]
    public void ExtractRelativeModelPathHint_StripsAncestorOsDirectories(string? filename, string? expected)
    {
        // Arrange

        // Act
        var result = SdForgeResponseHelper.ExtractRelativeModelPathHint(filename);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TryParseCheckpointMetadataModelType_WithStringifiedMetadataProperty_ReturnsDetectedType()
    {
        // Arrange
        const string json = """{"metadata":"{\"modelspec.architecture\":\"krea-2\",\"modelspec.title\":\"OpaqueModel Turbo\"}"}""";

        // Act
        var parsed = SdForgeResponseHelper.TryParseCheckpointMetadataModelType(json, "opaque.safetensors", "opaque", out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryParseCheckpointMetadataModelType_WithObjectMetadataProperty_ReturnsDetectedType()
    {
        // Arrange
        const string json = """{"metadata":{"modelspec.architecture":"stable-diffusion-xl-v1-base"}}""";

        // Act
        var parsed = SdForgeResponseHelper.TryParseCheckpointMetadataModelType(json, "opaque.safetensors", "opaque", out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Equal(ModelType.SDXL, modelType);
    }

    [Fact]
    public void TryParseCheckpointMetadataModelType_WithNullMetadata_FallsBackToIdentity()
    {
        // Arrange
        const string json = """{"metadata":null}""";

        // Act
        var parsed = SdForgeResponseHelper.TryParseCheckpointMetadataModelType(json, "flux1-dev.safetensors", "flux1-dev", out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Equal(ModelType.Flux, modelType);
    }

    [Fact]
    public void TryParseCheckpointMetadataOnly_WithEmptyMetadata_ReturnsNullWithoutFilenameFallback()
    {
        // Arrange
        const string json = """{"metadata":{}}""";

        // Act
        var parsed = SdForgeResponseHelper.TryParseCheckpointMetadataOnly(json, out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Null(modelType);
    }
}

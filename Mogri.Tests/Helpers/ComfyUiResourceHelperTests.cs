using Mogri.Enums;
using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ComfyUiResourceHelperTests
{
    [Fact]
    public void ParseUpscalerModelNames_WithComboOptions_ReturnsNamesInServerOrder()
    {
        // Arrange
        var objectInfoJson = """
            {
              "UpscaleModelLoader": {
                "input": {
                  "required": {
                    "model_name": [
                      "COMBO",
                      {
                        "multiselect": false,
                        "options": [
                          "4x-UltraSharp.pth",
                          "4x_NMKD-Siax_200k.pth",
                          "4x-AnimeSharp.pth",
                          "4x_foolhardy_Remacri.pth",
                          "4x_RealisticRescaler_100000_G.pth",
                          "8x_NMKD-Superscale_150000_G.pth",
                          "ESRGAN_4x.pth",
                          "RealESRGAN_x4plus.pth",
                          "RealESRGAN_x4plus_anime_6B.pth"
                        ]
                      }
                    ]
                  }
                }
              }
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Equal(
        [
            "4x-UltraSharp.pth",
            "4x_NMKD-Siax_200k.pth",
            "4x-AnimeSharp.pth",
            "4x_foolhardy_Remacri.pth",
            "4x_RealisticRescaler_100000_G.pth",
            "8x_NMKD-Superscale_150000_G.pth",
            "ESRGAN_4x.pth",
            "RealESRGAN_x4plus.pth",
            "RealESRGAN_x4plus_anime_6B.pth"
        ], result);
    }

    [Fact]
    public void ParseUpscalerModelNames_WithMissingNode_ReturnsEmpty()
    {
        // Arrange
        var objectInfoJson = "{}";

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void ParseUpscalerModelNames_WithMalformedJson_ReturnsEmpty()
    {
        // Arrange
        var objectInfoJson = "{\"UpscaleModelLoader\":";

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void ParseUpscalerModelNames_WithMalformedModelName_ReturnsEmpty()
    {
        // Arrange
        var objectInfoJson = """
            {
              "UpscaleModelLoader": {
                "input": {
                  "required": {
                    "model_name": ["COMBO", {"options": "not-an-array"}]
                  }
                }
              }
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void ParseUpscalerModelNames_WithBlankAndDuplicateOptions_PreservesFirstValidNames()
    {
        // Arrange
        var objectInfoJson = """
            {
              "UpscaleModelLoader": {
                "input": {
                  "required": {
                    "model_name": [
                      "COMBO",
                      {
                        "options": ["first.pth", " ", "FIRST.PTH", "", null, "second.pth"]
                      }
                    ]
                  }
                }
              }
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Equal(["first.pth", "second.pth"], result);
    }

    [Fact]
    public void ParseUpscalerModelNames_WithDirectStringArray_UsesFallback()
    {
        // Arrange
        var objectInfoJson = """
            {
              "UpscaleModelLoader": {
                "input": {
                  "required": {
                    "model_name": ["first.pth", "second.pth", "first.pth"]
                  }
                }
              }
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseUpscalerModelNames(objectInfoJson);

        // Assert
        Assert.Equal(["first.pth", "second.pth"], result);
    }

    [Fact]
    public void FindUpscalerModelName_WithCaseDifference_ReturnsServerName()
    {
        // Arrange
        var availableNames = new[] { "4x-UltraSharp.pth", "RealESRGAN_x4plus.pth" };

        // Act
        var result = ComfyUiResourceHelper.FindUpscalerModelName(availableNames, "4X-ULTRASHARP.PTH");

        // Assert
        Assert.Equal("4x-UltraSharp.pth", result);
    }

    [Fact]
    public void FindUpscalerModelName_WithUnavailableName_ReturnsNull()
    {
        // Arrange
        var availableNames = new[] { "4x-UltraSharp.pth" };

        // Act
        var result = ComfyUiResourceHelper.FindUpscalerModelName(availableNames, "unknown.pth");

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public void BuildLoraMetadataEndpoint_WithPlainFilename_ReturnsExpectedEndpoint()
    {
        // Arrange
        const string loraName = "blake.ross_lora_1.safetensors";

        // Act
        var result = ComfyUiResourceHelper.BuildLoraMetadataEndpoint(loraName);

        // Assert
        Assert.Equal("/api/view_metadata/loras?filename=blake.ross_lora_1.safetensors", result);
    }

    [Theory]
    [InlineData("krea2/my lora.safetensors", "/api/view_metadata/loras?filename=krea2%2Fmy%20lora.safetensors")]
    [InlineData(@"sdxl\a&b+c#1.safetensors", "/api/view_metadata/loras?filename=sdxl%5Ca%26b%2Bc%231.safetensors")]
    [InlineData("folder/name%20test.safetensors", "/api/view_metadata/loras?filename=folder%2Fname%2520test.safetensors")]
    public void BuildLoraMetadataEndpoint_WithSubfolderSpacesAndSpecialCharacters_EscapesFilename(
        string loraName,
        string expectedEndpoint)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.BuildLoraMetadataEndpoint(loraName);

        // Assert
        Assert.Equal(expectedEndpoint, result);
    }

    [Fact]
    public void ParseLoraBaseModel_WithAiToolkitKrea2Json_ReturnsKrea2()
    {
        // Arrange
        const string metadataJson = """
            {
              "ss_base_model_version": "krea2",
              "ss_output_name": "blake.ross_lora_1"
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseLoraBaseModel(metadataJson, "blake.ross_lora_1.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Fact]
    public void ParseLoraBaseModel_WithMetadataConflictingWithFilename_PrefersMetadata()
    {
        // Arrange
        const string metadataJson = """
            {
              "ss_base_model_version": "krea2"
            }
            """;

        // Act
        var result = ComfyUiResourceHelper.ParseLoraBaseModel(metadataJson, "sdxl/blake.ross_lora_1.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{invalid")]
    [InlineData("{}")]
    public void ParseLoraBaseModel_WithMissingEmptyOrMalformedJson_FallsBackToFilenameHint(string? metadataJson)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.ParseLoraBaseModel(metadataJson, "sdxl/style.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.SDXL, result);
    }

    [Fact]
    public void ParseLoraBaseModel_WithUnrecognizedMetadataAndAmbiguousFilename_ReturnsUnknown()
    {
        // Arrange
        const string metadataJson = "{}";

        // Act
        var result = ComfyUiResourceHelper.ParseLoraBaseModel(metadataJson, "BlakeRoss-V1.0.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Theory]
    [InlineData("{}", "sdxl/style.safetensors", LoraBaseModel.SDXL)]
    [InlineData("""{"ss_base_model_version":"krea2"}""", "sdxl/blake.ross_lora_1.safetensors", LoraBaseModel.Krea2)]
    public void TryParseLoraBaseModel_WithValidJsonObject_ReturnsTrueAndExpectedBaseModel(
        string metadataJson,
        string loraName,
        LoraBaseModel expected)
    {
        // Arrange

        // Act
        var success = ComfyUiResourceHelper.TryParseLoraBaseModel(metadataJson, loraName, out var result);

        // Assert
        Assert.True(success);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{invalid")]
    [InlineData("[]")]
    public void TryParseLoraBaseModel_WithBlankMalformedOrNonObjectJson_ReturnsFalseWithPathFallback(string? metadataJson)
    {
        // Arrange

        // Act
        var success = ComfyUiResourceHelper.TryParseLoraBaseModel(metadataJson, "sdxl/style.safetensors", out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(LoraBaseModel.SDXL, result);
    }
}
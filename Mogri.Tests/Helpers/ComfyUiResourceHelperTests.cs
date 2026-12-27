using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Models;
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

    [Theory]
    [InlineData("my image #1 %20&+.png", "", "output", "/api/view?filename=my%20image%20%231%20%2520%26%2B.png&type=output")]
    [InlineData("café.png", "dir a/b#c", "temp", "/api/view?filename=caf%C3%A9.png&subfolder=dir%20a%2Fb%23c&type=temp")]
    [InlineData("out.png", null, null, "/api/view?filename=out.png&type=output")]
    [InlineData("out.png", "", "  ", "/api/view?filename=out.png&type=output")]
    public void BuildViewImageEndpoint_WithSpecialCharactersAndOptionalFields_ReturnsEncodedEndpoint(
        string filename,
        string? subfolder,
        string? type,
        string expected)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.BuildViewImageEndpoint(filename, subfolder, type);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void BuildViewImageEndpoint_WithOutputImageRecord_UsesRecordProperties()
    {
        // Arrange
        var image = new ComfyUiOutputImage("result 1.png", "batch/sub", "temp");

        // Act
        var result = ComfyUiResourceHelper.BuildViewImageEndpoint(image);

        // Assert
        Assert.Equal("/api/view?filename=result%201.png&subfolder=batch%2Fsub&type=temp", result);
    }

    [Theory]
    [InlineData(false, Constants.PreferenceKeys.ComfyUiModelType)]
    [InlineData(true, Constants.PreferenceKeys.ComfyCloudModelType)]
    public void GetModelTypePreferenceKey_ByBackend_ReturnsIsolatedPreferenceKey(bool isComfyCloud, string expectedKey)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.GetModelTypePreferenceKey(isComfyCloud);

        // Assert
        Assert.Equal(expectedKey, result);
    }

    [Theory]
    [InlineData(false, Constants.PreferenceKeys.ComfyUiSelectedModel)]
    [InlineData(true, Constants.PreferenceKeys.ComfyCloudSelectedModel)]
    public void GetSelectedModelPreferenceKey_ByBackend_ReturnsIsolatedPreferenceKey(bool isComfyCloud, string expectedKey)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.GetSelectedModelPreferenceKey(isComfyCloud);

        // Assert
        Assert.Equal(expectedKey, result);
    }

    [Theory]
    [InlineData("CheckpointLoaderSimple", "/api/object_info/CheckpointLoaderSimple")]
    [InlineData("KSampler", "/api/object_info/KSampler")]
    [InlineData("My Node/1", "/api/object_info/My%20Node%2F1")]
    public void BuildNodeObjectInfoEndpoint_WithNodeClass_ReturnsEscapedEndpoint(string nodeClass, string expected)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.BuildNodeObjectInfoEndpoint(nodeClass);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void ParseNodeInputOptions_WithClassicNestedArray_ReturnsDeduplicatedNamesInOrder()
    {
        // Arrange
        const string json = """
            {
              "CheckpointLoaderSimple": {
                "input": {
                  "required": {
                    "ckpt_name": [["modelA.safetensors", " ", "MODELA.SAFETENSORS", "modelB.safetensors"], {}]
                  }
                }
              }
            }
            """;
        using var document = System.Text.Json.JsonDocument.Parse(json);

        // Act
        var result = ComfyUiResourceHelper.ParseNodeInputOptions(document.RootElement, "CheckpointLoaderSimple", "ckpt_name");

        // Assert
        Assert.Equal(["modelA.safetensors", "modelB.safetensors"], result);
    }

    [Fact]
    public void ParseNodeInputOptions_WithMalformedComboSchema_ReturnsEmpty()
    {
        // Arrange
        const string json = """
            {
              "KSampler": {
                "input": {
                  "required": {
                    "sampler_name": ["COMBO", { "options": "invalid" }]
                  }
                }
              }
            }
            """;
        using var document = System.Text.Json.JsonDocument.Parse(json);

        // Act
        var result = ComfyUiResourceHelper.ParseNodeInputOptions(document.RootElement, "KSampler", "sampler_name");

        // Assert
        Assert.Empty(result);
    }

    [Fact]
    public void ParseNodeInputOptions_WithDirectStringArray_ReturnsNames()
    {
        // Arrange
        const string json = """
            {
              "VAELoader": {
                "input": {
                  "required": {
                    "vae_name": ["ae.safetensors", "sdxl_vae.safetensors"]
                  }
                }
              }
            }
            """;
        using var document = System.Text.Json.JsonDocument.Parse(json);

        // Act
        var result = ComfyUiResourceHelper.ParseNodeInputOptions(document.RootElement, "VAELoader", "vae_name");

        // Assert
        Assert.Equal(["ae.safetensors", "sdxl_vae.safetensors"], result);
    }

    [Fact]
    public void ParseObjectInfo_WithAllSupportedNodes_ExtractsAllResourceListsInSinglePass()
    {
        // Arrange
        const string json = """
            {
              "CheckpointLoaderSimple": { "input": { "required": { "ckpt_name": [["sdxl.safetensors"]] } } },
              "UNETLoader": { "input": { "required": { "unet_name": [["flux.safetensors"]] } } },
              "KSampler": {
                "input": {
                  "required": {
                    "sampler_name": [["euler", "dpmpp_2m"]],
                    "scheduler": ["COMBO", { "options": ["normal", "karras"] }]
                  }
                }
              },
              "VAELoader": { "input": { "required": { "vae_name": [["ae.safetensors"]] } } },
              "CLIPLoader": { "input": { "required": { "clip_name": [["t5xxl.safetensors"]] } } },
              "UpscaleModelLoader": { "input": { "required": { "model_name": ["COMBO", { "options": ["4x-UltraSharp.pth"] }] } } },
              "LoraLoader": { "input": { "required": { "lora_name": [["style.safetensors"]] } } }
            }
            """;
        using var document = System.Text.Json.JsonDocument.Parse(json);

        // Act
        var resources = ComfyUiResourceHelper.ParseObjectInfo(document.RootElement);

        // Assert
        Assert.Equal(["sdxl.safetensors"], resources.CheckpointModels);
        Assert.Equal(["flux.safetensors"], resources.DiffusionModels);
        Assert.Equal(["euler", "dpmpp_2m"], resources.Samplers);
        Assert.Equal(["normal", "karras"], resources.Schedulers);
        Assert.Equal(["ae.safetensors"], resources.Vaes);
        Assert.Equal(["t5xxl.safetensors"], resources.TextEncoders);
        Assert.Equal(["4x-UltraSharp.pth"], resources.UpscalerModels);
        Assert.Equal(["style.safetensors"], resources.LoraNames);
    }

    [Theory]
    [InlineData("""{"message":"bad request"}""", "bad request")]
    [InlineData("""{"other":"value"}""", null)]
    [InlineData("not-json", null)]
    [InlineData(null, null)]
    public void TryExtractErrorMessage_VariousPayloads_ReturnsExpectedMessage(string? json, string? expected)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.TryExtractErrorMessage(json);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("""{"name":"upload_123.png","subfolder":"","type":"input"}""", "upload_123.png")]
    [InlineData("""{"subfolder":""}""", null)]
    [InlineData("{invalid", null)]
    [InlineData("", null)]
    public void TryExtractUploadedImageName_VariousPayloads_ReturnsExpectedName(string? json, string? expected)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.TryExtractUploadedImageName(json);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("checkpoints", "finepornV6TurboNSFW_v10.safetensors", "/api/view_metadata/checkpoints?filename=finepornV6TurboNSFW_v10.safetensors")]
    [InlineData("diffusion_models", "Krea 2/model.safetensors", "/api/view_metadata/diffusion_models?filename=Krea%202%2Fmodel.safetensors")]
    public void BuildModelMetadataEndpoint_EscapesFolderAndFilename(string folder, string modelName, string expected)
    {
        // Arrange

        // Act
        var result = ComfyUiResourceHelper.BuildModelMetadataEndpoint(folder, modelName);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TryParseModelType_WithMetadata_ReturnsDetectedModelType()
    {
        // Arrange
        const string json = """{"modelspec.architecture":"krea-2","modelspec.title":"Custom Turbo"}""";

        // Act
        var parsed = ComfyUiResourceHelper.TryParseModelType(json, "opaque_file.safetensors", out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryParseModelType_WithEmptyObject_FallsBackToFilename()
    {
        // Arrange
        const string json = "{}";

        // Act
        var parsed = ComfyUiResourceHelper.TryParseModelType(json, "Krea2Turbo.safetensors", out var modelType);

        // Assert
        Assert.True(parsed);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryParseModelType_WithMalformedJson_ReturnsFalseWithFilenameFallback()
    {
        // Arrange
        const string json = "{invalid";

        // Act
        var parsed = ComfyUiResourceHelper.TryParseModelType(json, "juggernautXL.safetensors", out var modelType);

        // Assert
        Assert.False(parsed);
        Assert.Equal(ModelType.SDXL, modelType);
    }
}
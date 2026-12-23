using System.Text.Json;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.Helpers;

public class LoraBaseModelHelperTests
{
    [Fact]
    public void DetectFromMetadata_AiToolkitKrea2Snippet_ReturnsKrea2()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_base_model_version"] = "krea2",
            ["ss_output_name"] = "blake.ross_lora_1",
            ["ss_network_module"] = "networks.lora"
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Theory]
    [InlineData("krea2", LoraBaseModel.Krea2)]
    [InlineData("sdxl_base_v1-0", LoraBaseModel.SDXL)]
    [InlineData("sd_v1", LoraBaseModel.SD15)]
    [InlineData("flux1", LoraBaseModel.Flux)]
    [InlineData("z_image_turbo", LoraBaseModel.ZImage)]
    [InlineData("custom_unknown_arch", LoraBaseModel.Unknown)]
    public void DetectFromMetadata_KohyaBaseModelVersion_ReturnsExpectedBaseModel(
        string version,
        LoraBaseModel expected)
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_base_model_version"] = version
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("stable-diffusion-xl-v1-base", LoraBaseModel.SDXL)]
    [InlineData("stable-diffusion-v1", LoraBaseModel.SD15)]
    [InlineData("stable-diffusion-v1-5", LoraBaseModel.SD15)]
    [InlineData("flux-1-dev", LoraBaseModel.Flux)]
    [InlineData("krea-2", LoraBaseModel.Krea2)]
    [InlineData("z-image-turbo", LoraBaseModel.ZImage)]
    public void DetectFromMetadata_ModelSpecArchitecture_ReturnsExpectedBaseModel(
        string architecture,
        LoraBaseModel expected)
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["modelspec.architecture"] = architecture
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("modelspec.sai_model_spec", "sdxl_v1", LoraBaseModel.SDXL)]
    [InlineData("base_model", "flux-1-dev", LoraBaseModel.Flux)]
    [InlineData("model_type", "krea_2", LoraBaseModel.Krea2)]
    [InlineData("ss_sd_model_name", "v1-5-pruned-emaonly.safetensors", LoraBaseModel.SD15)]
    [InlineData("ss_sd_model_name", "ponyDiffusionV6XL.safetensors", LoraBaseModel.SDXL)]
    [InlineData("ss_sd_model_name", "illustrious_xl_v1.safetensors", LoraBaseModel.SDXL)]
    [InlineData("ss_sd_model_name", "noobai_xl_v1.safetensors", LoraBaseModel.SDXL)]
    [InlineData("ss_sd_model_name", "lumina2_base.safetensors", LoraBaseModel.ZImage)]
    public void DetectFromMetadata_SecondaryMetadataKeys_ReturnsExpectedBaseModel(
        string key,
        string value,
        LoraBaseModel expected)
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            [key] = value
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("networks.lora_flux", LoraBaseModel.Flux)]
    [InlineData("flux_lora", LoraBaseModel.Flux)]
    [InlineData("networks.lora_krea2", LoraBaseModel.Krea2)]
    [InlineData("networks.lora_sdxl", LoraBaseModel.SDXL)]
    [InlineData("networks.lora_sd15", LoraBaseModel.SD15)]
    [InlineData("networks.lora_zimage", LoraBaseModel.ZImage)]
    [InlineData("networks.lora", LoraBaseModel.Unknown)]
    [InlineData("lycoris.kohya", LoraBaseModel.Unknown)]
    public void DetectFromMetadata_NetworkModule_ReturnsExpectedBaseModel(
        string moduleName,
        LoraBaseModel expected)
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_network_module"] = moduleName
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void DetectFromMetadata_CaseSensitiveDictionaryWithUppercaseKey_MatchesCaseInsensitively()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>(StringComparer.Ordinal)
        {
            ["SS_BASE_MODEL_VERSION"] = "KREA2"
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Fact]
    public void DetectFromMetadata_BaseModelVersionTakesPriorityOverOtherKeys()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_base_model_version"] = "krea2",
            ["modelspec.architecture"] = "stable-diffusion-xl-v1-base",
            ["ss_sd_model_name"] = "v1-5-pruned.safetensors",
            ["ss_network_module"] = "networks.lora_flux"
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Fact]
    public void DetectFromMetadata_ModelSpecArchitectureTakesPriorityOverSdModelName()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["modelspec.architecture"] = "flux-1-dev",
            ["ss_sd_model_name"] = "sdxl_base_v1-0.safetensors"
        };

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Flux, result);
    }

    [Fact]
    public void DetectFromMetadata_NullDictionary_ReturnsUnknown()
    {
        // Arrange
        IReadOnlyDictionary<string, string?>? metadata = null;

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Fact]
    public void DetectFromMetadata_EmptyDictionary_ReturnsUnknown()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>();

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadata(metadata);

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Fact]
    public void DetectFromMetadataJson_ValidAiToolkitJsonWithMixedValueTypes_ReturnsKrea2()
    {
        // Arrange
        const string json = """
            {
              "ss_base_model_version": "krea2",
              "ss_output_name": "blake.ross_lora_1",
              "ss_network_module": "networks.lora",
              "ss_steps": 1500,
              "ss_clip_skip": 2,
              "ss_cache_latents": true,
              "nested": { "ignored": "sdxl" },
              "tags": ["flux", "sd15"]
            }
            """;

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadataJson(json);

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Theory]
    [InlineData("{}", LoraBaseModel.Unknown)]
    [InlineData("""{"ss_base_model_version":"krea2"}""", LoraBaseModel.Krea2)]
    public void TryDetectFromMetadataJson_ValidJsonObject_ReturnsTrueWithExpectedBaseModel(
        string json,
        LoraBaseModel expected)
    {
        // Arrange

        // Act
        var success = LoraBaseModelHelper.TryDetectFromMetadataJson(json, out var result);

        // Assert
        Assert.True(success);
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not valid json")]
    [InlineData("[]")]
    [InlineData("\"krea2\"")]
    [InlineData("42")]
    public void TryDetectFromMetadataJson_BlankMalformedOrNonObjectJson_ReturnsFalseAndUnknown(string? json)
    {
        // Arrange

        // Act
        var success = LoraBaseModelHelper.TryDetectFromMetadataJson(json, out var result);

        // Assert
        Assert.False(success);
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("{not valid json")]
    [InlineData("[]")]
    [InlineData("\"krea2\"")]
    [InlineData("42")]
    [InlineData("{}")]
    public void DetectFromMetadataJson_InvalidOrEmptyJson_ReturnsUnknown(string? json)
    {
        // Arrange

        // Act
        var result = LoraBaseModelHelper.DetectFromMetadataJson(json);

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Theory]
    [InlineData("krea2/blake.ross_lora_1.safetensors", LoraBaseModel.Krea2)]
    [InlineData(@"krea2\blake.ross_lora_1.safetensors", LoraBaseModel.Krea2)]
    [InlineData("krea2_identity_edit_v1_2.safetensors", LoraBaseModel.Krea2)]
    [InlineData("sdxl/style.safetensors", LoraBaseModel.SDXL)]
    [InlineData("AR-SDXL.safetensors", LoraBaseModel.SDXL)]
    [InlineData("flux-krea-dev.safetensors", LoraBaseModel.Flux)]
    [InlineData("FLUX.1 Krea dev", LoraBaseModel.Flux)]
    [InlineData("z-image-turbo/portrait.safetensors", LoraBaseModel.ZImage)]
    [InlineData("sd15/detail.safetensors", LoraBaseModel.SD15)]
    [InlineData("v1-5/detail.safetensors", LoraBaseModel.SD15)]
    public void DetectFromPathOrName_KnownHints_ReturnsExpectedBaseModel(
        string candidate,
        LoraBaseModel expected)
    {
        // Arrange

        // Act
        var result = LoraBaseModelHelper.DetectFromPathOrName(candidate);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("BlakeRoss-V1.0.safetensors")]
    [InlineData("AnaliaRoss-V1.0.safetensors")]
    [InlineData("identity_edit_v1_2.safetensors")]
    [InlineData("pixel_style.safetensors")]
    [InlineData("blake.ross_lora_1.safetensors")]
    [InlineData("ponytail_style.safetensors")]
    [InlineData("influx_lighting.safetensors")]
    [InlineData(null)]
    [InlineData("")]
    public void DetectFromPathOrName_FalsePositiveAndUnknownCandidates_ReturnsUnknown(string? candidate)
    {
        // Arrange

        // Act
        var result = LoraBaseModelHelper.DetectFromPathOrName(candidate);

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Fact]
    public void ResolveBaseModel_MetadataConflictsWithFilename_PrefersMetadata()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_base_model_version"] = "krea2"
        };

        // Act
        var result = LoraBaseModelHelper.ResolveBaseModel(metadata, "sdxl/blake.ross_lora_1.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.Krea2, result);
    }

    [Fact]
    public void ResolveBaseModel_MissingMetadata_FallsBackToPathOrName()
    {
        // Arrange
        IReadOnlyDictionary<string, string?>? metadata = null;

        // Act
        var result = LoraBaseModelHelper.ResolveBaseModel(metadata, "sdxl/style.safetensors", "style");

        // Assert
        Assert.Equal(LoraBaseModel.SDXL, result);
    }

    [Fact]
    public void ResolveBaseModel_UnrecognizedMetadataAndAmbiguousName_ReturnsUnknown()
    {
        // Arrange
        var metadata = new Dictionary<string, string?>
        {
            ["ss_network_module"] = "networks.lora"
        };

        // Act
        var result = LoraBaseModelHelper.ResolveBaseModel(metadata, "BlakeRoss-V1.0.safetensors");

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, result);
    }

    [Theory]
    [InlineData(LoraBaseModel.Unknown, ModelType.SD15, true)]
    [InlineData(LoraBaseModel.Unknown, ModelType.SDXL, true)]
    [InlineData(LoraBaseModel.Unknown, ModelType.ZImageTurbo, true)]
    [InlineData(LoraBaseModel.Unknown, ModelType.Flux, true)]
    [InlineData(LoraBaseModel.Unknown, ModelType.Krea2Turbo, true)]
    [InlineData(LoraBaseModel.Unknown, ModelType.Krea2Raw, true)]
    [InlineData(LoraBaseModel.SD15, ModelType.SD15, true)]
    [InlineData(LoraBaseModel.SD15, ModelType.SDXL, false)]
    [InlineData(LoraBaseModel.SD15, ModelType.ZImageTurbo, false)]
    [InlineData(LoraBaseModel.SD15, ModelType.Flux, false)]
    [InlineData(LoraBaseModel.SD15, ModelType.Krea2Turbo, false)]
    [InlineData(LoraBaseModel.SD15, ModelType.Krea2Raw, false)]
    [InlineData(LoraBaseModel.SDXL, ModelType.SD15, false)]
    [InlineData(LoraBaseModel.SDXL, ModelType.SDXL, true)]
    [InlineData(LoraBaseModel.SDXL, ModelType.ZImageTurbo, false)]
    [InlineData(LoraBaseModel.SDXL, ModelType.Flux, false)]
    [InlineData(LoraBaseModel.SDXL, ModelType.Krea2Turbo, false)]
    [InlineData(LoraBaseModel.SDXL, ModelType.Krea2Raw, false)]
    [InlineData(LoraBaseModel.ZImage, ModelType.SD15, false)]
    [InlineData(LoraBaseModel.ZImage, ModelType.SDXL, false)]
    [InlineData(LoraBaseModel.ZImage, ModelType.ZImageTurbo, true)]
    [InlineData(LoraBaseModel.ZImage, ModelType.Flux, false)]
    [InlineData(LoraBaseModel.ZImage, ModelType.Krea2Turbo, false)]
    [InlineData(LoraBaseModel.ZImage, ModelType.Krea2Raw, false)]
    [InlineData(LoraBaseModel.Flux, ModelType.SD15, false)]
    [InlineData(LoraBaseModel.Flux, ModelType.SDXL, false)]
    [InlineData(LoraBaseModel.Flux, ModelType.ZImageTurbo, false)]
    [InlineData(LoraBaseModel.Flux, ModelType.Flux, true)]
    [InlineData(LoraBaseModel.Flux, ModelType.Krea2Turbo, false)]
    [InlineData(LoraBaseModel.Flux, ModelType.Krea2Raw, false)]
    [InlineData(LoraBaseModel.Krea2, ModelType.SD15, false)]
    [InlineData(LoraBaseModel.Krea2, ModelType.SDXL, false)]
    [InlineData(LoraBaseModel.Krea2, ModelType.ZImageTurbo, false)]
    [InlineData(LoraBaseModel.Krea2, ModelType.Flux, false)]
    [InlineData(LoraBaseModel.Krea2, ModelType.Krea2Turbo, true)]
    [InlineData(LoraBaseModel.Krea2, ModelType.Krea2Raw, true)]
    public void IsCompatible_BaseModelAndModelType_ReturnsExpectedResult(
        LoraBaseModel baseModel,
        ModelType modelType,
        bool expected)
    {
        // Arrange

        // Act
        var result = LoraBaseModelHelper.IsCompatible(baseModel, modelType);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void IsCompatible_UnrecognizedModelType_FailsOpen()
    {
        // Arrange
        var unrecognizedModelType = (ModelType)999;

        // Act
        var result = LoraBaseModelHelper.IsCompatible(LoraBaseModel.Krea2, unrecognizedModelType);

        // Assert
        Assert.True(result);
    }

    [Fact]
    public void LoraViewModel_DefaultsToUnknownAndOmitsBaseModelWhenSerialized()
    {
        // Arrange
        var defaultLora = new LoraViewModel();
        var lora = new LoraViewModel
        {
            Name = "blake.ross_lora_1.safetensors",
            Alias = "Blake Ross",
            Strength = 0.85,
            BaseModel = LoraBaseModel.Krea2
        };

        // Act
        var json = JsonSerializer.Serialize(lora);
        using var document = JsonDocument.Parse(json);

        // Assert
        Assert.Equal(LoraBaseModel.Unknown, defaultLora.BaseModel);
        Assert.False(document.RootElement.TryGetProperty("BaseModel", out _));
        Assert.False(document.RootElement.TryGetProperty("PickerDisplayName", out _));
        Assert.Equal("blake.ross_lora_1.safetensors", document.RootElement.GetProperty("Name").GetString());
        Assert.Equal("Blake Ross", document.RootElement.GetProperty("Alias").GetString());
        Assert.Equal(0.85, document.RootElement.GetProperty("Strength").GetDouble());
    }

    [Theory]
    [InlineData(LoraBaseModel.Unknown, "MyLora (Unknown)")]
    [InlineData(LoraBaseModel.SD15, "MyLora")]
    [InlineData(LoraBaseModel.SDXL, "MyLora")]
    [InlineData(LoraBaseModel.ZImage, "MyLora")]
    [InlineData(LoraBaseModel.Flux, "MyLora")]
    [InlineData(LoraBaseModel.Krea2, "MyLora")]
    public void LoraViewModel_PickerDisplayName_AppendsUnknownSuffixOnlyForUnknown(
        LoraBaseModel baseModel,
        string expectedDisplayName)
    {
        // Arrange
        var lora = new LoraViewModel
        {
            Name = "my_lora.safetensors",
            Alias = "MyLora",
            BaseModel = baseModel
        };

        // Act
        var displayName = lora.PickerDisplayName;

        // Assert
        Assert.Equal(expectedDisplayName, displayName);
    }
}

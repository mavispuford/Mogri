using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Models;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ModelTypeHelperTests
{
    [Theory]
    [InlineData(ModelType.SD15, "SD 1.5")]
    [InlineData(ModelType.SDXL, "SDXL")]
    [InlineData(ModelType.ZImageTurbo, "Z-Image Turbo")]
    [InlineData(ModelType.Flux, "FLUX")]
    [InlineData(ModelType.Krea2Turbo, "Krea 2 Turbo")]
    [InlineData(ModelType.Krea2Raw, "Krea 2 Raw")]
    public void GetDisplayName_AllModelTypes_ReturnsFriendlyLabel(ModelType modelType, string expected)
    {
        // Act
        var result = ModelTypeHelper.GetDisplayName(modelType);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("v1-5-pruned-emaonly.safetensors", "v1-5-pruned-emaonly", ModelType.SD15)]
    [InlineData("sd15_base.safetensors", "sd15_base", ModelType.SD15)]
    [InlineData("sd1.5-inpainting.safetensors", "sd1.5-inpainting", ModelType.SD15)]
    [InlineData("sd_xl_base_1.0.safetensors", "sd_xl_base_1.0", ModelType.SDXL)]
    [InlineData("juggernautXL_ragnarokBy.safetensors", "juggernautXL_ragnarokBy", ModelType.SDXL)]
    [InlineData("ponyDiffusionV6XL.safetensors", "ponyDiffusionV6XL", ModelType.SDXL)]
    [InlineData("realvisxlV50_v50Bakedvae.safetensors", "realvisxlV50_v50Bakedvae", ModelType.SDXL)]
    [InlineData("illustrious_v1.safetensors", "illustrious_v1", ModelType.SDXL)]
    [InlineData("z_image_turbo_bf16.safetensors", "z_image_turbo_bf16", ModelType.ZImageTurbo)]
    [InlineData("z-image-turbo.safetensors", "z-image-turbo", ModelType.ZImageTurbo)]
    [InlineData("flux1-dev-fp8.safetensors", "flux1-dev-fp8", ModelType.Flux)]
    [InlineData("krea2_turbo_fp8.safetensors", "krea2_turbo_fp8", ModelType.Krea2Turbo)]
    [InlineData("krea2_raw_bf16.safetensors", "krea2_raw_bf16", ModelType.Krea2Raw)]
    public void TryInferFromModelIdentity_RecognizedNames_ReturnsExpectedType(string key, string displayName, ModelType expected)
    {
        // Act
        var inferred = ModelTypeHelper.TryInferFromModelIdentity(key, displayName, out var modelType);

        // Assert
        Assert.True(inferred);
        Assert.Equal(expected, modelType);
    }

    [Theory]
    [InlineData("dreamshaper_8.safetensors", "dreamshaper_8")]
    [InlineData("realisticVision.safetensors", "realisticVision")]
    [InlineData("", "")]
    [InlineData(null, null)]
    public void TryInferFromModelIdentity_AmbiguousOrEmptyNames_ReturnsFalse(string? key, string? displayName)
    {
        // Act
        var inferred = ModelTypeHelper.TryInferFromModelIdentity(key, displayName, out _);

        // Assert
        Assert.False(inferred);
    }

    [Theory]
    [InlineData(ModelType.Flux, false, "Distilled CFG:")]
    [InlineData(ModelType.ZImageTurbo, false, "Distilled CFG:")]
    [InlineData(ModelType.Krea2Turbo, false, "Distilled CFG:")]
    [InlineData(ModelType.Flux, true, "Flux Guidance:")]
    [InlineData(ModelType.ZImageTurbo, true, "Shift:")]
    [InlineData(ModelType.Krea2Turbo, true, "Shift:")]
    [InlineData(ModelType.SDXL, true, "Distilled CFG:")]
    public void GetDistilledCfgLabel_BackendAndModelType_ReturnsExpectedLabel(
        ModelType modelType,
        bool usesModelSamplingShift,
        string expected)
    {
        // Arrange
        var capabilities = new BackendCapabilities
        {
            UsesModelSamplingShift = usesModelSamplingShift
        };

        // Act
        var result = ModelTypeHelper.GetDistilledCfgLabel(modelType, capabilities);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(true, false, "Hires Fix pass")]
    [InlineData(true, true, "Pixel upscale model")]
    [InlineData(false, false, "Pixel upscale model")]
    [InlineData(false, true, "Pixel upscale model")]
    public void GetUpscalingSubtitle_BackendAndMode_ReturnsExpectedText(
        bool supportsHiresFix,
        bool hasInitImage,
        string expected)
    {
        // Arrange
        var capabilities = new BackendCapabilities
        {
            SupportsHiresFix = supportsHiresFix
        };

        // Act
        var result = ModelTypeHelper.GetUpscalingSubtitle(capabilities, hasInitImage);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void BuildAdvancedSummary_IncludesActiveSupportedParts()
    {
        // Arrange
        var capabilities = new BackendCapabilities
        {
            UsesModelSamplingShift = true,
            SupportsSamplerList = true,
            SupportsSchedulers = true
        };

        // Act
        var summary = ModelTypeHelper.BuildAdvancedSummary(
            ModelType.Flux,
            capabilities,
            "Euler",
            "beta",
            isDistilledCfgVisible: true,
            distilledCfg: "3.5",
            isSeamlessVisible: true,
            enableTiling: true);

        // Assert
        Assert.Equal("FLUX · Flux Guidance 3.5 · Euler · beta · Tiled", summary);
    }

    [Fact]
    public void BuildAdvancedSummary_OmitsUnsupportedAndHiddenFields()
    {
        // Arrange
        var capabilities = BackendCapabilities.None;

        // Act
        var summary = ModelTypeHelper.BuildAdvancedSummary(
            ModelType.SDXL,
            capabilities,
            "DPM++ 2M",
            "karras",
            isDistilledCfgVisible: true,
            distilledCfg: "3.5",
            isSeamlessVisible: false,
            enableTiling: true);

        // Assert
        Assert.Equal("SDXL · Distilled CFG 3.5", summary);
    }

    [Theory]
    [InlineData(4, 1, true, true, "4")]
    [InlineData(2, 3, true, true, "6 (2×3)")]
    [InlineData(4, 4, true, true, "16 (4×4)")]
    [InlineData(3, 2, false, true, "2")]
    [InlineData(3, 2, true, false, "3")]
    public void FormatImagesSummary_FormatsTotalAndBreakdown(
        int batchCount,
        int batchSize,
        bool supportsBatchCount,
        bool supportsBatchSize,
        string expected)
    {
        // Act
        var result = ModelTypeHelper.FormatImagesSummary(batchCount, batchSize, supportsBatchCount, supportsBatchSize);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("flux1-krea-dev.safetensors", ModelType.Flux)]
    [InlineData("flux/flux1-krea-dev.safetensors", ModelType.Flux)]
    [InlineData("krea2-turbo.safetensors", ModelType.Krea2Turbo)]
    [InlineData("krea2-raw.safetensors", ModelType.Krea2Raw)]
    [InlineData("Krea2Raw.safetensors", ModelType.Krea2Raw)]
    [InlineData("krea2_draw_v1.safetensors", ModelType.Krea2Turbo)]
    [InlineData("krea2_crawl_merge.safetensors", ModelType.Krea2Turbo)]
    public void TryInferFromModelIdentity_KreaVariants_DistinguishesFluxKreaFromKrea2(string key, ModelType expected)
    {
        // Arrange
        var displayName = key;

        // Act
        var matched = ModelTypeHelper.TryInferFromModelIdentity(key, displayName, out var actual);

        // Assert
        Assert.True(matched);
        Assert.Equal(expected, actual);
    }

    [Fact]
    public void TryDetectFromMetadataJson_CustomMergeModelSpec_ReturnsSdxl()
    {
        // Arrange
        const string metadata = """
            {
              "modelspec.title": "customMerge1.6 1",
              "modelspec.sai_model_spec": "1.0.0",
              "modelspec.architecture": "stable-diffusion-xl-v1-base"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(metadata, out var modelType, "customMerge_v16.safetensors", "customMerge_v16.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.SDXL, modelType);
    }

    [Fact]
    public void TryDetectFromMetadataJson_PrimeMergeKrea2WithXlInTitle_ReturnsKrea2Turbo()
    {
        // Arrange
        const string metadata = """
            {
              "modelspec.sai_model_spec": "1.0.0",
              "modelspec.title": "PrimeMergeXL_v1_Krea2_Turbo_fp16_mine",
              "modelspec.architecture": "krea-2",
              "merge_engine": "swarm-exact-krea2-turbo-bf16-native-lazy-namespace-audit-preserve-failures"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(
            metadata,
            out var modelType,
            "primeMerge_krea2V10Max_fp16.safetensors",
            "primeMerge_krea2V10Max_fp16.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryDetectFromMetadataJson_OpaqueModelEmbeddedComfyPrompt_ReturnsKrea2Turbo()
    {
        // Arrange
        const string metadata = """
            {
              "prompt": "{\"1\": {\"inputs\": {\"unet_name\": \"Krea 2\\\\INT8\\\\Krea2_Turbo_convrot_int8mixed.safetensors\", \"weight_dtype\": \"default\"}, \"class_type\": \"UNETLoader\"}, \"2\": {\"inputs\": {\"model_type\": \"auto\", \"model\": [\"9\", 0]}, \"class_type\": \"INT8ModelAdapter\"}, \"3\": {\"inputs\": {\"filename_prefix\": \"INT8/Krea2_OpaqueModel_INT8+Convrot_TURBO\", \"model\": [\"2\", 0]}, \"class_type\": \"INT8ModelSave\"}, \"9\": {\"inputs\": {\"lora_1\": \"Krea 2\\\\realism_engine_krea2_v2.safetensors\", \"strength_1\": 0.9, \"model\": [\"1\", 0]}, \"class_type\": \"INT8GroupedLora\"}}",
              "workflow": "{}"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(
            metadata,
            out var modelType,
            "opaqueV6Turbo_v10.safetensors",
            "opaqueV6Turbo_v10.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryDetectFromMetadataJson_EmbeddedPromptCheckpointLoader_ReturnsSdxl()
    {
        // Arrange
        const string metadata = """
            {
              "prompt": "{\"41\": {\"inputs\": {\"ckpt_name\": \"synthSDXL_v40.safetensors\"}, \"class_type\": \"CheckpointLoaderSimple\"}}"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(metadata, out var modelType, "opaque.safetensors", "opaque.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.SDXL, modelType);
    }

    [Fact]
    public void TryDetectFromMetadataJson_EmbeddedPromptLoraOnly_ReturnsKrea2Turbo()
    {
        // Arrange
        const string metadata = """
            {
              "prompt": "{\"9\": {\"inputs\": {\"lora_1\": \"Krea 2\\\\realism_engine_krea2_v2.safetensors\", \"strength_1\": 0.9}, \"class_type\": \"INT8GroupedLora\"}}"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(metadata, out var modelType, "opaque.safetensors", "opaque.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.Krea2Turbo, modelType);
    }

    [Fact]
    public void TryDetectFromMetadataJson_WorkflowNotesAndTextEncodeMentions_DoNotTriggerFalsePositive()
    {
        // Arrange
        const string metadata = """
            {
              "prompt": "{\"6\": {\"inputs\": {\"text\": \"flux krea2 turbo style portrait\"}, \"class_type\": \"CLIPTextEncode\"}, \"1\": {\"inputs\": {\"unet_name\": \"mystery_model.safetensors\"}, \"class_type\": \"UNETLoader\"}}",
              "workflow": "{\"nodes\": [{\"type\": \"Note\", \"widgets_values\": [\"Use with flux or krea2\"]}]}",
              "model_type": "auto"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(metadata, out _, "mystery_model.safetensors", "mystery_model.safetensors");

        // Assert
        Assert.False(detected);
    }

    [Fact]
    public void TryDetectFromMetadataJson_Krea2ArchitectureWithRawFallbackTitle_ReturnsKrea2Raw()
    {
        // Arrange
        const string metadata = """
            {
              "modelspec.architecture": "krea-2",
              "modelspec.title": "Custom Krea 2 Raw Build"
            }
            """;

        // Act
        var detected = ModelTypeHelper.TryDetectFromMetadataJson(metadata, out var modelType, "custom.safetensors", "custom.safetensors");

        // Assert
        Assert.True(detected);
        Assert.Equal(ModelType.Krea2Raw, modelType);
    }

    [Theory]
    [InlineData("Krea2RawV2.safetensors", ModelType.Krea2Raw)]
    [InlineData("Krea2TurboV2.safetensors", ModelType.Krea2Turbo)]
    public void TryInferFromModelIdentity_Krea2VariantWithVersionSuffix_ReturnsExpectedVariant(
        string modelName,
        ModelType expected)
    {
        // Act
        var detected = ModelTypeHelper.TryInferFromModelIdentity(modelName, modelName, out var modelType);

        // Assert
        Assert.True(detected);
        Assert.Equal(expected, modelType);
    }
}

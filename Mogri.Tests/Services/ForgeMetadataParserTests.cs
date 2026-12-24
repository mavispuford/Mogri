using System.Globalization;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public class ForgeMetadataParserTests
{
    [Fact]
    public void Parse_NullInput_ReturnsDefaultPromptSettings()
    {
        var result = ForgeMetadataParser.Parse(null!);

        Assert.NotNull(result);
        Assert.Equal(string.Empty, result.Prompt);
        Assert.Equal(string.Empty, result.NegativePrompt);
        Assert.Equal(30, result.Steps);
    }

    [Fact]
    public void Parse_EmptyInput_ReturnsDefaultPromptSettings()
    {
        var result = ForgeMetadataParser.Parse(string.Empty);

        Assert.NotNull(result);
        Assert.Equal(string.Empty, result.Prompt);
        Assert.Equal(string.Empty, result.NegativePrompt);
    }

    [Fact]
    public void Parse_SingleLineOnly_ReturnsNull()
    {
        var result = ForgeMetadataParser.Parse("single line only");

        Assert.Null(result);
    }

    [Fact]
    public void Parse_FullMetadata_ExtractsAllFields()
    {
        const string info = "a photo of a cat, detailed fur\n" +
            "Negative prompt: blur, noise\n" +
            "Steps: 30, Sampler: DPM++ 2M, CFG scale: 7.0, Seed: 12345, Size: 1024x1024, Denoising strength: 0.5";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal("a photo of a cat, detailed fur", result.Prompt);
        Assert.Equal("blur, noise", result.NegativePrompt);
        Assert.Equal(30, result.Steps);
        Assert.Equal("DPM++ 2M", result.Sampler);
        Assert.Equal(7.0, result.GuidanceScale);
        Assert.Equal(12345, result.Seed);
        Assert.Equal(1024, result.Width);
        Assert.Equal(1024, result.Height);
        Assert.Equal(0.5, result.DenoisingStrength);
    }

    [Fact]
    public void Parse_WithUpscaleInfo_ExtractsUpscaleFields()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Seed: 1, Hires upscaler: R-ESRGAN 4x+, Hires upscale: 2, Hires steps: 15";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.True(result.EnableUpscaling);
        Assert.Equal("R-ESRGAN 4x+", result.Upscaler);
        Assert.Equal(2, result.UpscaleLevel);
        Assert.Equal(15, result.UpscaleSteps);
    }

    [Fact]
    public void Parse_WithScheduler_ExtractsScheduler()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Schedule type: karras";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal("karras", result.Scheduler);
    }

    [Fact]
    public void Parse_WithDistilledCfg_ExtractsDistilledCfg()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Distilled CFG Scale: 3.5";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal(3.5, result.DistilledCfgScale);
    }

    [Fact]
    public void Parse_WithModelAndModelHash_ExtractsModelIdentity()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Model: juggernautXL.safetensors, Model hash: abc123";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.NotNull(result.Model);
        Assert.Equal("juggernautXL.safetensors", result.Model.DisplayName);
        Assert.Equal("abc123", result.Model.Key);
    }

    [Fact]
    public void Parse_WithOnlyModel_UsesModelAsFallbackKey()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Model: dreamshaper.safetensors";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.NotNull(result.Model);
        Assert.Equal("dreamshaper.safetensors", result.Model.DisplayName);
        Assert.Equal("dreamshaper.safetensors", result.Model.Key);
    }

    [Fact]
    public void Parse_PromptWithLoras_ExtractsLorasAndCleansPrompt()
    {
        const string info = "a cat <lora:myLora:0.8>, cinematic\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Seed: 1";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Single(result.Loras);
        Assert.Equal("myLora", result.Loras[0].Name);
        Assert.Equal(0.8, result.Loras[0].Strength, 3);
        Assert.DoesNotContain("<lora:", result.Prompt);
    }

    [Fact]
    public void Parse_MultipleLorasInPrompt_ExtractsAll()
    {
        const string info = "<lora:first:0.5> a cat <lora:second:1.1> <lora:first:0.7>\n" +
            "Negative prompt: blur\n" +
            "Steps: 20, Seed: 1";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal(2, result.Loras.Count);
        Assert.Equal("first", result.Loras[0].Name);
        Assert.Equal("second", result.Loras[1].Name);
    }

    [Fact]
    public void Parse_MissingFields_SetsDefaults()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 45, Seed: 321";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal(45, result.Steps);
        Assert.Equal(321, result.Seed);
        Assert.Equal(7.5, result.GuidanceScale);
        Assert.Equal(1024, result.Width);
        Assert.Equal(1024, result.Height);
        Assert.Null(result.Sampler);
    }

    [Fact]
    public void Parse_MalformedPropertyValue_SkipsGracefully()
    {
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: abc, CFG scale: invalid, Seed: nope, Size: badxdata";

        var result = ForgeMetadataParser.Parse(info);

        Assert.NotNull(result);
        Assert.Equal(30, result.Steps);
        Assert.Equal(7.5, result.GuidanceScale);
        Assert.Equal(-1, result.Seed);
        Assert.Equal(1024, result.Width);
        Assert.Equal(1024, result.Height);
    }

    [Fact]
    public void Parse_UnderGermanCulture_MatchesEnglishCulture()
    {
        // Arrange
        const string info = "a photo of a cat <lora:myLora:0.8>\n" +
            "Negative prompt: blur\n" +
            "Steps: 30, CFG scale: 7.5, Seed: 12345, Size: 1024x768, Denoising strength: 0.45, Distilled CFG Scale: 3.5";
        var originalCulture = CultureInfo.CurrentCulture;

        // Act
        Mogri.Models.PromptSettings? enResult;
        Mogri.Models.PromptSettings? deResult;
        try
        {
            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("en-US");
            enResult = ForgeMetadataParser.Parse(info);

            CultureInfo.CurrentCulture = CultureInfo.GetCultureInfo("de-DE");
            deResult = ForgeMetadataParser.Parse(info);
        }
        finally
        {
            CultureInfo.CurrentCulture = originalCulture;
        }

        // Assert
        Assert.NotNull(enResult);
        Assert.NotNull(deResult);
        Assert.Equal(enResult.GuidanceScale, deResult.GuidanceScale);
        Assert.Equal(7.5, deResult.GuidanceScale);
        Assert.Equal(enResult.DenoisingStrength, deResult.DenoisingStrength);
        Assert.Equal(0.45, deResult.DenoisingStrength);
        Assert.Equal(enResult.DistilledCfgScale, deResult.DistilledCfgScale);
        Assert.Equal(3.5, deResult.DistilledCfgScale);
        Assert.Equal(enResult.Width, deResult.Width);
        Assert.Equal(enResult.Height, deResult.Height);
        Assert.Single(deResult.Loras);
        Assert.Equal(enResult.Loras[0].Strength, deResult.Loras[0].Strength);
        Assert.Equal(0.8, deResult.Loras[0].Strength, 3);
    }

    [Theory]
    [InlineData("a cat\r\nNegative prompt: blur\r\nSteps: 20, Seed: 42\r\n\r\n")]
    [InlineData("a cat\rNegative prompt: blur\rSteps: 20, Seed: 42\r   \r")]
    [InlineData("a cat\nNegative prompt: blur\nSteps: 20, Seed: 42\n\n   \n")]
    public void Parse_WithCrLfCrAndTrailingBlankLines_ParsesCorrectly(string info)
    {
        // Arrange & Act
        var result = ForgeMetadataParser.Parse(info);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("a cat", result.Prompt);
        Assert.Equal("blur", result.NegativePrompt);
        Assert.Equal(20, result.Steps);
        Assert.Equal(42, result.Seed);
    }

    [Fact]
    public void Parse_MultilinePromptWithoutNegativePrompt_PreservesAllPromptLines()
    {
        // Arrange
        const string info = "line one\n" +
            "line two\n" +
            "Steps: 25, Seed: 7";

        // Act
        var result = ForgeMetadataParser.Parse(info);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("line one\nline two", result.Prompt);
        Assert.Equal(string.Empty, result.NegativePrompt);
        Assert.Equal(25, result.Steps);
        Assert.Equal(7, result.Seed);
    }

    [Fact]
    public void Parse_MultilinePromptsWithColonSpaceInNegative_PreservesContent()
    {
        // Arrange
        const string info = "subject: portrait\n" +
            "lighting: golden hour\n" +
            "Negative prompt: quality: low, artifacts: jpeg\n" +
            "style: cartoon\n" +
            "Steps: 30, CFG scale: 6.5, Seed: 99";

        // Act
        var result = ForgeMetadataParser.Parse(info);

        // Assert
        Assert.NotNull(result);
        Assert.Equal("subject: portrait\nlighting: golden hour", result.Prompt);
        Assert.Equal("quality: low, artifacts: jpeg\nstyle: cartoon", result.NegativePrompt);
        Assert.Equal(30, result.Steps);
        Assert.Equal(6.5, result.GuidanceScale);
        Assert.Equal(99, result.Seed);
    }

    [Fact]
    public void Parse_QuotedParameterValuesWithCommasAndColons_ParsesSurroundingFields()
    {
        // Arrange
        const string info = "a cat\n" +
            "Negative prompt: blur\n" +
            "Steps: 28, Lora hashes: \"a: 1, b: 2\", Hires upscaler: \"R-ESRGAN, 4x+\", Seed: 555, CFG scale: 7.5";

        // Act
        var result = ForgeMetadataParser.Parse(info);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(28, result.Steps);
        Assert.True(result.EnableUpscaling);
        Assert.Equal("R-ESRGAN, 4x+", result.Upscaler);
        Assert.Equal(555, result.Seed);
        Assert.Equal(7.5, result.GuidanceScale);
    }
}

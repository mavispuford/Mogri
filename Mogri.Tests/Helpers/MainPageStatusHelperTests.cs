using Mogri.Helpers;
using Mogri.Models;
using Xunit;

namespace Mogri.Tests.Helpers;

public class MainPageStatusHelperTests
{
    [Theory]
    [InlineData("checkpoints/sdxl/juggernautXL.safetensors", null, "juggernautXL")]
    [InlineData("models\\flux1-dev.ckpt", null, "flux1-dev")]
    [InlineData(null, "loras/krea2_turbo.pt", "krea2_turbo")]
    [InlineData("model.pth", null, "model")]
    [InlineData("model.gguf", null, "model")]
    [InlineData("model.bin", null, "model")]
    [InlineData("Juggernaut XL [abc123]", null, "Juggernaut XL [abc123]")]
    [InlineData(".safetensors", null, ".safetensors")]
    [InlineData("", "  ", "")]
    [InlineData(null, null, "")]
    public void FormatModelChipName_FormatsAndStripsPathAndExtensions(string? displayName, string? key, string expected)
    {
        // Arrange
        var inputDisplayName = displayName;
        var inputKey = key;

        // Act
        var result = MainPageStatusHelper.FormatModelChipName(inputDisplayName, inputKey);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(1024, 1024, "1024×1024")]
    [InlineData(832.4, 1216.6, "832×1217")]
    [InlineData(0, 1024, "")]
    [InlineData(1024, -1, "")]
    [InlineData(double.NaN, 1024, "")]
    [InlineData(1024, double.PositiveInfinity, "")]
    public void FormatSizeChip_ValidAndInvalidDimensions_ReturnsExpectedLabel(double width, double height, string expected)
    {
        // Arrange
        var inputWidth = width;
        var inputHeight = height;

        // Act
        var result = MainPageStatusHelper.FormatSizeChip(inputWidth, inputHeight);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(false, false, "")]
    [InlineData(true, false, "Source")]
    [InlineData(false, true, "Mask")]
    [InlineData(true, true, "Source + Mask")]
    public void FormatSourceChip_Combinations_ReturnsExpectedLabel(bool hasInit, bool hasMask, string expected)
    {
        // Arrange
        var init = hasInit;
        var mask = hasMask;

        // Act
        var result = MainPageStatusHelper.FormatSourceChip(init, mask);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "")]
    [InlineData(1, "1 Style")]
    [InlineData(3, "3 Styles")]
    public void FormatStylesChip_Counts_ReturnsExpectedLabel(int count, string expected)
    {
        // Arrange
        var input = count;

        // Act
        var result = MainPageStatusHelper.FormatStylesChip(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "")]
    [InlineData(1, "1 LoRA")]
    [InlineData(2, "2 LoRAs")]
    public void FormatLorasChip_Counts_ReturnsExpectedLabel(int count, string expected)
    {
        // Arrange
        var input = count;

        // Act
        var result = MainPageStatusHelper.FormatLorasChip(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(-1, "")]
    [InlineData(0, "Seed: 0")]
    [InlineData(123456, "Seed: 123456")]
    public void FormatSeedChip_RandomAndLocked_ReturnsExpectedLabel(long seed, string expected)
    {
        // Arrange
        var input = seed;

        // Act
        var result = MainPageStatusHelper.FormatSeedChip(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void FormatUpscaleChip_ReturnsExpectedLabelForCapabilities()
    {
        // Arrange
        var configurable = new BackendCapabilities { SupportsUpscaling = true, SupportsConfigurableUpscaleScale = true };
        var native = new BackendCapabilities { SupportsUpscaling = true, SupportsConfigurableUpscaleScale = false };
        var unsupported = new BackendCapabilities { SupportsUpscaling = false };

        // Act
        var disabledResult = MainPageStatusHelper.FormatUpscaleChip(false, configurable, 2);
        var nullCapResult = MainPageStatusHelper.FormatUpscaleChip(true, null, 2);
        var unsupportedResult = MainPageStatusHelper.FormatUpscaleChip(true, unsupported, 2);
        var configurableWithLevel = MainPageStatusHelper.FormatUpscaleChip(true, configurable, 2);
        var configurableWithoutLevel = MainPageStatusHelper.FormatUpscaleChip(true, configurable, 0);
        var nativeResult = MainPageStatusHelper.FormatUpscaleChip(true, native, 4);

        // Assert
        Assert.Equal(string.Empty, disabledResult);
        Assert.Equal(string.Empty, nullCapResult);
        Assert.Equal(string.Empty, unsupportedResult);
        Assert.Equal("Upscale 2×", configurableWithLevel);
        Assert.Equal("Upscale", configurableWithoutLevel);
        Assert.Equal("Upscale", nativeResult);
    }
}

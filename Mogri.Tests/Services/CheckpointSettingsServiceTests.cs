using Mogri.Enums;
using Mogri.Models;
using Mogri.Services;
using Mogri.Tests.TestSupport;
using Xunit;

namespace Mogri.Tests.Services;

public class CheckpointSettingsServiceTests
{
    [Fact]
    public void SaveAndLoad_WithValidKey_RoundTripsSettings()
    {
        // Arrange
        var preferences = new InMemoryPreferences();
        var service = new CheckpointSettingsService(preferences);
        var settings = new CheckpointSettings
        {
            ModelType = ModelType.Flux,
            Steps = 24,
            GuidanceScale = 1.5,
            DistilledCfgScale = 3.5,
            Width = 832,
            Height = 1216,
            Sampler = "euler",
            Scheduler = "simple",
            Vae = "ae.safetensors",
            TextEncoder = "t5xxl.safetensors",
            TextEncoderSecondary = "clip_l.safetensors",
            BatchCount = 2,
            BatchSize = 1,
            EnableTiling = true
        };

        // Act
        service.Save("flux1-dev.safetensors", settings);
        var loaded = service.Load("flux1-dev.safetensors");

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal(ModelType.Flux, loaded!.ModelType);
        Assert.Equal(24, loaded.Steps);
        Assert.Equal(1.5, loaded.GuidanceScale);
        Assert.Equal(3.5, loaded.DistilledCfgScale);
        Assert.Equal(832, loaded.Width);
        Assert.Equal(1216, loaded.Height);
        Assert.Equal("euler", loaded.Sampler);
        Assert.Equal("simple", loaded.Scheduler);
        Assert.Equal("ae.safetensors", loaded.Vae);
        Assert.Equal("t5xxl.safetensors", loaded.TextEncoder);
        Assert.Equal("clip_l.safetensors", loaded.TextEncoderSecondary);
        Assert.Equal(2, loaded.BatchCount);
        Assert.Equal(1, loaded.BatchSize);
        Assert.True(loaded.EnableTiling);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void SaveAndLoad_WithBlankKey_NoOpsAndReturnsNull(string checkpointKey)
    {
        // Arrange
        var preferences = new InMemoryPreferences();
        var service = new CheckpointSettingsService(preferences);

        // Act
        service.Save(checkpointKey, new CheckpointSettings { Steps = 15 });
        var loaded = service.Load(checkpointKey);

        // Assert
        Assert.Null(loaded);
        Assert.False(preferences.ContainsKey($"CheckpointSettings:{checkpointKey}"));
    }

    [Fact]
    public void Load_WithCorruptJson_ReturnsNull()
    {
        // Arrange
        var preferences = new InMemoryPreferences();
        preferences.Set("CheckpointSettings:broken.safetensors", "{not-valid-json");
        var service = new CheckpointSettingsService(preferences);

        // Act
        var loaded = service.Load("broken.safetensors");

        // Assert
        Assert.Null(loaded);
    }
}

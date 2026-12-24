using System.Text.Json;
using System.Text.Json.Serialization;
using Mogri.Json;
using Mogri.Models;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public sealed class PresetServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _presetsFilePath;

    public PresetServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "mogri-preset-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _presetsFilePath = Path.Combine(_tempDirectory, "presets.json");
    }

    [Fact]
    public async Task SaveLoadListDeleteAsync_PersistsAcrossInstancesAndStripsTransientImageFields()
    {
        // Arrange
        var service = CreateService(_presetsFilePath);
        var settings = new PromptSettings
        {
            Prompt = "a starry night",
            NegativePrompt = "clouds",
            Steps = 32,
            InitImage = "data:image/png;base64,abc",
            InitImageThumbnail = "data:image/png;base64,def",
            Mask = "data:image/png;base64,ghi"
        };

        // Act
        await service.SavePresetAsync("Night", settings);
        var reloadedService = CreateService(_presetsFilePath);
        var loaded = await reloadedService.LoadPresetAsync("Night");
        var namesBeforeDelete = await reloadedService.GetPresetsAsync();
        await reloadedService.DeletePresetAsync("Night");
        var namesAfterDelete = await reloadedService.GetPresetsAsync();

        // Assert
        Assert.NotNull(loaded);
        Assert.Equal("a starry night", loaded!.Prompt);
        Assert.Equal("clouds", loaded.NegativePrompt);
        Assert.Equal(32, loaded.Steps);
        Assert.Equal(string.Empty, loaded.InitImage);
        Assert.Equal(string.Empty, loaded.InitImageThumbnail);
        Assert.Equal(string.Empty, loaded.Mask);
        Assert.Equal(["Night"], namesBeforeDelete);
        Assert.Empty(namesAfterDelete);
    }

    [Fact]
    public async Task SavePresetAsync_ConcurrentSaves_ProducesValidJsonContainingAllPresetsWithNoTempFile()
    {
        // Arrange
        var service = CreateService(_presetsFilePath);
        var tasks = Enumerable.Range(0, 12)
            .Select(i => service.SavePresetAsync($"Preset-{i:D2}", new PromptSettings { Prompt = $"prompt-{i}", Steps = 20 + i }))
            .ToArray();

        // Act
        await Task.WhenAll(tasks);
        var names = await service.GetPresetsAsync();
        var reloadedService = CreateService(_presetsFilePath);
        var reloadedNames = await reloadedService.GetPresetsAsync();

        // Assert
        Assert.Equal(12, names.Count);
        Assert.Equal(names, reloadedNames);
        Assert.False(File.Exists($"{_presetsFilePath}.tmp"));
    }

    [Fact]
    public async Task SavePresetAsync_WhenSerializationThrows_PreservesExistingFileRollsBackMemoryAndCleansTempFile()
    {
        // Arrange
        var seedService = CreateService(_presetsFilePath);
        await seedService.SavePresetAsync("Original", new PromptSettings { Prompt = "keep me", Steps = 25 });
        var originalJson = await File.ReadAllTextAsync(_presetsFilePath);

        var failingOptions = new JsonSerializerOptions(MogriJsonSerializer.Options);
        failingOptions.Converters.Add(new ThrowingPromptSettingsConverter());
        var failingService = new PresetService(_presetsFilePath, failingOptions);

        // Act
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            failingService.SavePresetAsync("Broken", new PromptSettings { Prompt = "should fail" }));
        var jsonAfterFailure = await File.ReadAllTextAsync(_presetsFilePath);
        var namesAfterFailure = await failingService.GetPresetsAsync();

        // Assert
        Assert.Equal(originalJson, jsonAfterFailure);
        Assert.Equal(["Original"], namesAfterFailure);
        Assert.False(File.Exists($"{_presetsFilePath}.tmp"));
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static PresetService CreateService(string filePath)
    {
        return new PresetService(filePath, MogriJsonSerializer.Options);
    }

    private sealed class ThrowingPromptSettingsConverter : JsonConverter<PromptSettings>
    {
        public override PromptSettings? Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
        {
            var innerOptions = new JsonSerializerOptions(MogriJsonSerializer.Options);
            return JsonSerializer.Deserialize<PromptSettings>(ref reader, innerOptions);
        }

        public override void Write(Utf8JsonWriter writer, PromptSettings value, JsonSerializerOptions options)
        {
            throw new InvalidOperationException("Simulated serialization failure.");
        }
    }
}

using Mogri.Enums;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public sealed class LoraMetadataCacheServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _cacheFilePath;

    public LoraMetadataCacheServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "mogri-lora-cache-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _cacheFilePath = Path.Combine(_tempDirectory, "lora_metadata_cache.json");
    }

    [Fact]
    public async Task SaveAndLoadAsync_PersistsAndRestoresEntriesForServer()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, LoraBaseModel>
        {
            ["blake.ross_lora_1.safetensors"] = LoraBaseModel.Krea2,
            ["style_xl.safetensors"] = LoraBaseModel.SDXL,
            ["mystery.safetensors"] = LoraBaseModel.Unknown
        };

        // Act
        await service.SaveAsync("http://192.168.1.10:8188", entries);
        var loaded = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Equal(3, loaded.Count);
        Assert.Equal(LoraBaseModel.Krea2, loaded["blake.ross_lora_1.safetensors"]);
        Assert.Equal(LoraBaseModel.SDXL, loaded["style_xl.safetensors"]);
        Assert.Equal(LoraBaseModel.Unknown, loaded["mystery.safetensors"]);
    }

    [Fact]
    public async Task SaveAndLoadAsync_NormalizesServerUrlCaseAndTrailingSlash()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, LoraBaseModel>
        {
            ["blake.ross_lora_1.safetensors"] = LoraBaseModel.Krea2
        };

        // Act
        await service.SaveAsync("HTTP://LocalHost:8188/", entries);
        var loaded = await service.LoadAsync("http://localhost:8188");

        // Assert
        Assert.Single(loaded);
        Assert.Equal(LoraBaseModel.Krea2, loaded["BLAKE.ROSS_LORA_1.SAFETENSORS"]);
    }

    [Fact]
    public async Task SaveAndLoadAsync_IsolatesEntriesAcrossDifferentServers()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);

        // Act
        await service.SaveAsync("http://server-a:8188", new Dictionary<string, LoraBaseModel>
        {
            ["lora_a.safetensors"] = LoraBaseModel.Krea2
        });
        await service.SaveAsync("http://server-b:8188", new Dictionary<string, LoraBaseModel>
        {
            ["lora_b.safetensors"] = LoraBaseModel.Flux
        });

        var loadedA = await service.LoadAsync("http://server-a:8188");
        var loadedB = await service.LoadAsync("http://server-b:8188");

        // Assert
        Assert.Single(loadedA);
        Assert.Equal(LoraBaseModel.Krea2, loadedA["lora_a.safetensors"]);
        Assert.Single(loadedB);
        Assert.Equal(LoraBaseModel.Flux, loadedB["lora_b.safetensors"]);
    }

    [Fact]
    public async Task SaveAsync_ReplacesPreviousEntriesForServerAndPrunesRemovedLoras()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        await service.SaveAsync("http://192.168.1.10:8188", new Dictionary<string, LoraBaseModel>
        {
            ["kept.safetensors"] = LoraBaseModel.SDXL,
            ["removed.safetensors"] = LoraBaseModel.Krea2
        });

        // Act
        await service.SaveAsync("http://192.168.1.10:8188", new Dictionary<string, LoraBaseModel>
        {
            ["kept.safetensors"] = LoraBaseModel.SDXL
        });
        var loaded = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Single(loaded);
        Assert.True(loaded.ContainsKey("kept.safetensors"));
        Assert.False(loaded.ContainsKey("removed.safetensors"));
    }

    [Fact]
    public async Task LoadAsync_MissingOrCorruptFile_ReturnsEmptyDictionary()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var missingResult = await service.LoadAsync("http://192.168.1.10:8188");
        await File.WriteAllTextAsync(_cacheFilePath, "{corrupt json");

        // Act
        var corruptResult = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Empty(missingResult);
        Assert.Empty(corruptResult);
    }

    [Fact]
    public async Task SaveAsync_WritesVersionedSchemaWithStringEnumNames()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, LoraBaseModel>
        {
            ["blake.ross_lora_1.safetensors"] = LoraBaseModel.Krea2,
            ["style_xl.safetensors"] = LoraBaseModel.SDXL,
            ["mystery.safetensors"] = LoraBaseModel.Unknown
        };

        // Act
        await service.SaveAsync("http://192.168.1.10:8188", entries);
        var json = await File.ReadAllTextAsync(_cacheFilePath);

        // Assert
        Assert.Contains("\"Version\":1", json);
        Assert.Contains("\"Krea2\"", json);
        Assert.Contains("\"SDXL\"", json);
        Assert.Contains("\"Unknown\"", json);
    }

    [Theory]
    [InlineData("""{"http://192.168.1.10:8188":{"legacy.safetensors":5}}""")]
    [InlineData("""{"Version":999,"Servers":{"http://192.168.1.10:8188":{"future.safetensors":"Krea2"}}}""")]
    public async Task LoadAsync_LegacyOrMismatchedVersion_ReturnsEmptyDictionary(string json)
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        await File.WriteAllTextAsync(_cacheFilePath, json);

        // Act
        var loaded = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Empty(loaded);
    }

    [Fact]
    public async Task SaveAndLoadAsync_ServesFromInMemoryCacheAndIsolatesCallerMutations()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        await service.SaveAsync("http://192.168.1.10:8188", new Dictionary<string, LoraBaseModel>
        {
            ["kept.safetensors"] = LoraBaseModel.SDXL
        });

        // Corrupt on-disk file after initial save to prove subsequent reads/writes use the in-memory cache.
        await File.WriteAllTextAsync(_cacheFilePath, "{corrupt json");

        // Act
        var firstLoad = await service.LoadAsync("http://192.168.1.10:8188");
        firstLoad["mutated.safetensors"] = LoraBaseModel.Flux;
        await service.SaveAsync("http://192.168.1.10:8188", new Dictionary<string, LoraBaseModel>
        {
            ["kept.safetensors"] = LoraBaseModel.SDXL,
            ["added.safetensors"] = LoraBaseModel.Krea2
        });
        var secondLoad = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.False(secondLoad.ContainsKey("mutated.safetensors"));
        Assert.Equal(2, secondLoad.Count);
        Assert.Equal(LoraBaseModel.SDXL, secondLoad["kept.safetensors"]);
        Assert.Equal(LoraBaseModel.Krea2, secondLoad["added.safetensors"]);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static LoraMetadataCacheService CreateService(string filePath)
    {
        return new LoraMetadataCacheService(filePath);
    }
}

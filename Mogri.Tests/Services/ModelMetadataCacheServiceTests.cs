using Mogri.Enums;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public sealed class ModelMetadataCacheServiceTests : IDisposable
{
    private readonly string _tempDirectory;
    private readonly string _cacheFilePath;

    public ModelMetadataCacheServiceTests()
    {
        _tempDirectory = Path.Combine(Path.GetTempPath(), "mogri-model-cache-tests-" + Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(_tempDirectory);
        _cacheFilePath = Path.Combine(_tempDirectory, "model_metadata_cache.json");
    }

    [Fact]
    public async Task SaveAndLoadAsync_PersistsAndRestoresEntriesIncludingNullEntries()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, ModelType?>
        {
            ["finepornV6TurboNSFW_v10.safetensors"] = ModelType.Krea2Turbo,
            ["bigLust_v16.safetensors"] = ModelType.SDXL,
            ["unknown_merge.safetensors"] = null
        };

        // Act
        await service.SaveAsync("http://192.168.1.10:8188", entries);
        var loaded = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Equal(3, loaded.Count);
        Assert.Equal(ModelType.Krea2Turbo, loaded["finepornV6TurboNSFW_v10.safetensors"]);
        Assert.Equal(ModelType.SDXL, loaded["bigLust_v16.safetensors"]);
        Assert.True(loaded.ContainsKey("unknown_merge.safetensors"));
        Assert.Null(loaded["unknown_merge.safetensors"]);
    }

    [Fact]
    public async Task SaveAndLoadAsync_NormalizesServerUrlCaseAndTrailingSlash()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, ModelType?>
        {
            ["finepornV6TurboNSFW_v10.safetensors"] = ModelType.Krea2Turbo
        };

        // Act
        await service.SaveAsync("HTTP://LocalHost:8188/", entries);
        var loaded = await service.LoadAsync("http://localhost:8188");

        // Assert
        Assert.Single(loaded);
        Assert.Equal(ModelType.Krea2Turbo, loaded["FINEPORNV6TURBONSFW_V10.SAFETENSORS"]);
    }

    [Fact]
    public async Task SaveAndLoadAsync_IsolatesEntriesAcrossDifferentServers()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);

        // Act
        await service.SaveAsync("http://server-a:8188", new Dictionary<string, ModelType?>
        {
            ["model_a.safetensors"] = ModelType.Krea2Turbo
        });
        await service.SaveAsync("http://server-b:8188", new Dictionary<string, ModelType?>
        {
            ["model_b.safetensors"] = ModelType.Flux
        });

        var loadedA = await service.LoadAsync("http://server-a:8188");
        var loadedB = await service.LoadAsync("http://server-b:8188");

        // Assert
        Assert.Single(loadedA);
        Assert.Equal(ModelType.Krea2Turbo, loadedA["model_a.safetensors"]);
        Assert.Single(loadedB);
        Assert.Equal(ModelType.Flux, loadedB["model_b.safetensors"]);
    }

    [Fact]
    public async Task SaveAsync_WritesVersionedSchemaWithStringEnumNames()
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        var entries = new Dictionary<string, ModelType?>
        {
            ["fineporn.safetensors"] = ModelType.Krea2Turbo,
            ["biglust.safetensors"] = ModelType.SDXL,
            ["mystery.safetensors"] = null
        };

        // Act
        await service.SaveAsync("http://192.168.1.10:8188", entries);
        var json = await File.ReadAllTextAsync(_cacheFilePath);

        // Assert
        Assert.Contains("\"Version\":1", json);
        Assert.Contains("\"Krea2Turbo\"", json);
        Assert.Contains("\"SDXL\"", json);
        Assert.Contains("null", json);
    }

    [Theory]
    [InlineData("{corrupt json")]
    [InlineData("""{"Version":999,"Servers":{"http://192.168.1.10:8188":{"future.safetensors":"Krea2Turbo"}}}""")]
    public async Task LoadAsync_CorruptOrMismatchedVersion_ReturnsEmptyDictionary(string json)
    {
        // Arrange
        var service = CreateService(_cacheFilePath);
        await File.WriteAllTextAsync(_cacheFilePath, json);

        // Act
        var loaded = await service.LoadAsync("http://192.168.1.10:8188");

        // Assert
        Assert.Empty(loaded);
    }

    public void Dispose()
    {
        if (Directory.Exists(_tempDirectory))
        {
            Directory.Delete(_tempDirectory, recursive: true);
        }
    }

    private static ModelMetadataCacheService CreateService(string filePath)
    {
        return new ModelMetadataCacheService(filePath);
    }
}

using Microsoft.Maui.Storage;
using Mogri.Models;
using Mogri.Services;
using Xunit;

namespace Mogri.Tests.Services;

public class BackendConnectionSettingsServiceTests
{
    [Fact]
    public async Task GetSettingsAsync_WithLegacyPreferences_MigratesSecretsAndDeletesPlaintextKeys()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        preferences.Set(Constants.PreferenceKeys.SelectedBackend, Constants.BackendNames.SdForgeNeo);
        preferences.Set(Constants.PreferenceKeys.ServerUrl, "http://192.168.1.20:7860");
        preferences.Set(Constants.PreferenceKeys.AuthHeaderName, "Authorization");
        preferences.Set(Constants.PreferenceKeys.AuthHeaderValue, "Bearer forge-secret");
        preferences.Set(Constants.PreferenceKeys.ComfyCloudApiKey, "cloud-api-key");

        var service = CreateService(preferences, secureStorage);

        // Act
        var forgeSettings = await service.GetSettingsAsync(Constants.BackendNames.SdForgeNeo);
        var comfyCloudSettings = await service.GetSettingsAsync(Constants.BackendNames.ComfyCloud);
        var comfyUiSettings = await service.GetSettingsAsync(Constants.BackendNames.ComfyUi);

        // Assert
        Assert.Equal("http://192.168.1.20:7860", forgeSettings.ServerUrl);
        Assert.Equal("Authorization", forgeSettings.AuthHeaderName);
        Assert.Equal("Bearer forge-secret", forgeSettings.AuthHeaderValue);
        Assert.Equal(string.Empty, forgeSettings.ComfyCloudApiKey);

        Assert.Equal("cloud-api-key", comfyCloudSettings.ComfyCloudApiKey);
        Assert.Equal(string.Empty, comfyCloudSettings.ServerUrl);
        Assert.Equal(string.Empty, comfyCloudSettings.AuthHeaderName);
        Assert.Equal(string.Empty, comfyCloudSettings.AuthHeaderValue);

        Assert.Equal(string.Empty, comfyUiSettings.ServerUrl);
        Assert.Equal(string.Empty, comfyUiSettings.AuthHeaderValue);
        Assert.Equal(string.Empty, comfyUiSettings.ComfyCloudApiKey);

        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.ServerUrl));
        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderName));
        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderValue));
        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.ComfyCloudApiKey));
    }

    [Fact]
    public async Task GetSettingsAsync_LegacyComfyCloudSelectedWithPort8188_RoutesSelfHostedSettingsToComfyUi()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        preferences.Set(Constants.PreferenceKeys.SelectedBackend, Constants.BackendNames.ComfyCloud);
        preferences.Set(Constants.PreferenceKeys.ServerUrl, "http://192.168.1.30:8188");
        preferences.Set(Constants.PreferenceKeys.AuthHeaderName, "X-Comfy-Auth");
        preferences.Set(Constants.PreferenceKeys.AuthHeaderValue, "comfy-secret");
        preferences.Set(Constants.PreferenceKeys.ComfyCloudApiKey, "cloud-key");

        var service = CreateService(preferences, secureStorage);

        // Act
        var comfyUiSettings = await service.GetSettingsAsync(Constants.BackendNames.ComfyUi);
        var forgeSettings = await service.GetSettingsAsync(Constants.BackendNames.SdForgeNeo);
        var comfyCloudSettings = await service.GetSettingsAsync(Constants.BackendNames.ComfyCloud);

        // Assert
        Assert.Equal("http://192.168.1.30:8188", comfyUiSettings.ServerUrl);
        Assert.Equal("X-Comfy-Auth", comfyUiSettings.AuthHeaderName);
        Assert.Equal("comfy-secret", comfyUiSettings.AuthHeaderValue);
        Assert.Equal(string.Empty, forgeSettings.ServerUrl);
        Assert.Equal("cloud-key", comfyCloudSettings.ComfyCloudApiKey);
    }

    [Fact]
    public async Task GetSettingsAsync_WhenSecureStorageWriteFails_PreservesLegacyPlaintextSecret()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage { ThrowOnSet = true };
        preferences.Set(Constants.PreferenceKeys.ComfyCloudApiKey, "cloud-secret");

        var service = CreateService(preferences, secureStorage);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.GetSettingsAsync(Constants.BackendNames.ComfyCloud));
        Assert.True(preferences.ContainsKey(Constants.PreferenceKeys.ComfyCloudApiKey));
        Assert.Equal("cloud-secret", preferences.Get(Constants.PreferenceKeys.ComfyCloudApiKey, string.Empty));
    }

    [Fact]
    public async Task GetSettingsAsync_WhenSecureStorageAlreadyHasValue_DoesNotOverwriteIt()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        preferences.Set(Constants.PreferenceKeys.ComfyCloudApiKey, "legacy-key");
        await secureStorage.SetAsync("BackendSettings.comfy_cloud.ComfyCloudApiKey", "new-secure-key");

        var service = CreateService(preferences, secureStorage);

        // Act
        var settings = await service.GetSettingsAsync(Constants.BackendNames.ComfyCloud);

        // Assert
        Assert.Equal("new-secure-key", settings.ComfyCloudApiKey);
        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.ComfyCloudApiKey));
    }

    [Fact]
    public async Task SaveSettingsAsync_IsolatesCredentialsPerBackend()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        var service = CreateService(preferences, secureStorage);

        // Act
        await service.SaveSettingsAsync(Constants.BackendNames.SdForgeNeo, new BackendConnectionSettings
        {
            ServerUrl = "  http://forge.local:7860  ",
            AuthHeaderName = "Authorization",
            AuthHeaderValue = "Bearer forge-token",
            ComfyCloudApiKey = "should-not-persist"
        });
        await service.SaveSettingsAsync(Constants.BackendNames.ComfyUi, new BackendConnectionSettings
        {
            ServerUrl = "http://comfy.local:8188",
            AuthHeaderName = "X-Comfy",
            AuthHeaderValue = "comfy-token"
        });
        await service.SaveSettingsAsync(Constants.BackendNames.ComfyCloud, new BackendConnectionSettings
        {
            ServerUrl = "http://ignored.local",
            AuthHeaderName = "Ignored",
            AuthHeaderValue = "ignored-token",
            ComfyCloudApiKey = "  cloud-token  "
        });

        var forge = await service.GetSettingsAsync(Constants.BackendNames.SdForgeNeo);
        var comfyUi = await service.GetSettingsAsync(Constants.BackendNames.ComfyUi);
        var comfyCloud = await service.GetSettingsAsync(Constants.BackendNames.ComfyCloud);

        // Assert
        Assert.Equal("http://forge.local:7860", forge.ServerUrl);
        Assert.Equal("Authorization", forge.AuthHeaderName);
        Assert.Equal("Bearer forge-token", forge.AuthHeaderValue);
        Assert.Equal(string.Empty, forge.ComfyCloudApiKey);

        Assert.Equal("http://comfy.local:8188", comfyUi.ServerUrl);
        Assert.Equal("X-Comfy", comfyUi.AuthHeaderName);
        Assert.Equal("comfy-token", comfyUi.AuthHeaderValue);
        Assert.Equal(string.Empty, comfyUi.ComfyCloudApiKey);

        Assert.Equal("cloud-token", comfyCloud.ComfyCloudApiKey);
        Assert.Equal(string.Empty, comfyCloud.ServerUrl);
        Assert.Equal(string.Empty, comfyCloud.AuthHeaderName);
        Assert.Equal(string.Empty, comfyCloud.AuthHeaderValue);
    }

    [Fact]
    public async Task SaveSettingsAsync_WhenSecretCleared_RemovesEntryFromSecureStorage()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        var service = CreateService(preferences, secureStorage);
        await service.SaveSettingsAsync(Constants.BackendNames.ComfyCloud, new BackendConnectionSettings
        {
            ComfyCloudApiKey = "secret-key"
        });

        // Act
        await service.SaveSettingsAsync(Constants.BackendNames.ComfyCloud, new BackendConnectionSettings
        {
            ComfyCloudApiKey = "   "
        });

        // Assert
        var loaded = await service.GetSettingsAsync(Constants.BackendNames.ComfyCloud);
        Assert.Equal(string.Empty, loaded.ComfyCloudApiKey);
        Assert.Equal(0, secureStorage.Count);
    }

    [Fact]
    public async Task SaveSettingsAsync_WhenSecureStorageWriteFails_DoesNotMutatePreferences()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        var service = CreateService(preferences, secureStorage);
        await service.SaveSettingsAsync(Constants.BackendNames.SdForgeNeo, new BackendConnectionSettings
        {
            ServerUrl = "http://original.local:7860",
            AuthHeaderName = "X-Original",
            AuthHeaderValue = "original-secret"
        });
        secureStorage.ThrowOnSet = true;

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            service.SaveSettingsAsync(Constants.BackendNames.SdForgeNeo, new BackendConnectionSettings
            {
                ServerUrl = "http://updated.local:7860",
                AuthHeaderName = "X-Updated",
                AuthHeaderValue = "updated-secret"
            }));

        secureStorage.ThrowOnSet = false;
        var loaded = await service.GetSettingsAsync(Constants.BackendNames.SdForgeNeo);
        Assert.Equal("http://original.local:7860", loaded.ServerUrl);
        Assert.Equal("X-Original", loaded.AuthHeaderName);
        Assert.Equal("original-secret", loaded.AuthHeaderValue);
    }

    [Fact]
    public async Task HasConfiguredConnectionAsync_ChecksApiKeyForComfyCloudAndUrlForSelfHosted()
    {
        // Arrange
        var preferences = new FakePreferences();
        var secureStorage = new FakeSecureStorage();
        var service = CreateService(preferences, secureStorage);

        // Act
        var initialForge = await service.HasConfiguredConnectionAsync(Constants.BackendNames.SdForgeNeo);
        var initialCloud = await service.HasConfiguredConnectionAsync(Constants.BackendNames.ComfyCloud);

        await service.SaveSettingsAsync(Constants.BackendNames.SdForgeNeo, new BackendConnectionSettings { ServerUrl = "http://192.168.1.5:7860" });
        await service.SaveSettingsAsync(Constants.BackendNames.ComfyCloud, new BackendConnectionSettings { ComfyCloudApiKey = "my-key" });

        var configuredForge = await service.HasConfiguredConnectionAsync(Constants.BackendNames.SdForgeNeo);
        var configuredCloud = await service.HasConfiguredConnectionAsync(Constants.BackendNames.ComfyCloud);

        // Assert
        Assert.False(initialForge);
        Assert.False(initialCloud);
        Assert.True(configuredForge);
        Assert.True(configuredCloud);
    }

    private static BackendConnectionSettingsService CreateService(IPreferences preferences, ISecureStorage secureStorage)
    {
        return new BackendConnectionSettingsService(preferences, secureStorage);
    }

    private sealed class FakePreferences : IPreferences
    {
        private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);

        public bool ContainsKey(string key, string? sharedName = null) => _values.ContainsKey(key);

        public void Remove(string key, string? sharedName = null) => _values.Remove(key);

        public void Clear(string? sharedName = null) => _values.Clear();

        public void Set<T>(string key, T value, string? sharedName = null)
        {
            if (value == null)
            {
                _values.Remove(key);
                return;
            }

            _values[key] = value;
        }

        public T Get<T>(string key, T defaultValue, string? sharedName = null)
        {
            return _values.TryGetValue(key, out var value) && value is T typed
                ? typed
                : defaultValue;
        }
    }

    private sealed class FakeSecureStorage : ISecureStorage
    {
        private readonly Dictionary<string, string> _values = new(StringComparer.Ordinal);

        public bool ThrowOnSet { get; set; }

        public int Count => _values.Count;

        public Task<string?> GetAsync(string key)
        {
            return Task.FromResult(_values.TryGetValue(key, out var value) ? value : null);
        }

        public Task SetAsync(string key, string value)
        {
            if (ThrowOnSet)
            {
                throw new InvalidOperationException("Simulated SecureStorage write failure.");
            }

            _values[key] = value;
            return Task.CompletedTask;
        }

        public bool Remove(string key) => _values.Remove(key);

        public void RemoveAll() => _values.Clear();
    }
}

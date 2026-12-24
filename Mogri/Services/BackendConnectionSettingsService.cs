using Microsoft.Maui.Storage;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Services;

/// <summary>
/// Stores per-backend connection URLs and header names in preferences while keeping secrets in secure storage.
/// Performs a one-time migration from legacy plaintext preferences on first async access.
/// </summary>
public class BackendConnectionSettingsService : IBackendConnectionSettingsService
{
    private const string KeyPrefix = "BackendSettings.";
    private const int DefaultComfyUiPort = 8188;

    private readonly IPreferences _preferences;
    private readonly ISecureStorage _secureStorage;
    private readonly SemaphoreSlim _migrationLock = new(1, 1);
    private bool _migrationCompleted;

    public BackendConnectionSettingsService()
        : this(Preferences.Default, SecureStorage.Default)
    {
    }

    public BackendConnectionSettingsService(IPreferences preferences, ISecureStorage secureStorage)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _secureStorage = secureStorage ?? throw new ArgumentNullException(nameof(secureStorage));
    }

    public string GetSelectedBackend(string defaultBackend)
    {
        return _preferences.Get(Constants.PreferenceKeys.SelectedBackend, defaultBackend);
    }

    public void SetSelectedBackend(string backendName)
    {
        if (string.IsNullOrWhiteSpace(backendName))
        {
            return;
        }

        _preferences.Set(Constants.PreferenceKeys.SelectedBackend, backendName);
    }

    public async Task<BackendConnectionSettings> GetSettingsAsync(string backendName, CancellationToken cancellationToken = default)
    {
        await ensureMigratedAsync(cancellationToken).ConfigureAwait(false);

        var key = BackendConnectionHelper.NormalizeBackendKey(backendName);
        if (BackendConnectionHelper.IsComfyCloudBackend(backendName))
        {
            var apiKey = await _secureStorage.GetAsync(getComfyCloudApiKeyStorageKey(key)).ConfigureAwait(false);
            return new BackendConnectionSettings
            {
                ComfyCloudApiKey = apiKey ?? string.Empty
            };
        }

        var serverUrl = _preferences.Get(getServerUrlPreferenceKey(key), string.Empty);
        var authHeaderName = _preferences.Get(getAuthHeaderNamePreferenceKey(key), string.Empty);
        var authHeaderValue = await _secureStorage.GetAsync(getAuthHeaderValueStorageKey(key)).ConfigureAwait(false);

        return new BackendConnectionSettings
        {
            ServerUrl = serverUrl,
            AuthHeaderName = authHeaderName,
            AuthHeaderValue = authHeaderValue ?? string.Empty
        };
    }

    public async Task SaveSettingsAsync(string backendName, BackendConnectionSettings settings, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);
        await ensureMigratedAsync(cancellationToken).ConfigureAwait(false);

        var key = BackendConnectionHelper.NormalizeBackendKey(backendName);
        if (BackendConnectionHelper.IsComfyCloudBackend(backendName))
        {
            await setOrRemoveSecureValueAsync(getComfyCloudApiKeyStorageKey(key), (settings.ComfyCloudApiKey ?? string.Empty).Trim()).ConfigureAwait(false);
            return;
        }

        // Write the secret before updating Preferences so a secure storage failure leaves Preferences untouched.
        await setOrRemoveSecureValueAsync(getAuthHeaderValueStorageKey(key), (settings.AuthHeaderValue ?? string.Empty).Trim()).ConfigureAwait(false);
        setOrRemovePreferenceValue(getServerUrlPreferenceKey(key), (settings.ServerUrl ?? string.Empty).Trim());
        setOrRemovePreferenceValue(getAuthHeaderNamePreferenceKey(key), (settings.AuthHeaderName ?? string.Empty).Trim());
    }

    public async Task<bool> HasConfiguredConnectionAsync(string backendName, CancellationToken cancellationToken = default)
    {
        var settings = await GetSettingsAsync(backendName, cancellationToken).ConfigureAwait(false);
        return BackendConnectionHelper.IsComfyCloudBackend(backendName)
            ? !string.IsNullOrWhiteSpace(settings.ComfyCloudApiKey)
            : !string.IsNullOrWhiteSpace(settings.ServerUrl);
    }

    private async Task ensureMigratedAsync(CancellationToken cancellationToken)
    {
        if (_migrationCompleted || !hasAnyLegacyKey())
        {
            return;
        }

        await _migrationLock.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            if (_migrationCompleted || !hasAnyLegacyKey())
            {
                _migrationCompleted = true;
                return;
            }

            // 1. Migrate legacy Comfy Cloud API key to secure storage.
            if (_preferences.ContainsKey(Constants.PreferenceKeys.ComfyCloudApiKey))
            {
                var legacyApiKey = _preferences.Get(Constants.PreferenceKeys.ComfyCloudApiKey, string.Empty).Trim();
                if (!string.IsNullOrEmpty(legacyApiKey))
                {
                    var comfyCloudKey = BackendConnectionHelper.NormalizeBackendKey(Constants.BackendNames.ComfyCloud);
                    var apiKeyStorageKey = getComfyCloudApiKeyStorageKey(comfyCloudKey);
                    var existingApiKey = await _secureStorage.GetAsync(apiKeyStorageKey).ConfigureAwait(false);
                    if (string.IsNullOrWhiteSpace(existingApiKey))
                    {
                        await _secureStorage.SetAsync(apiKeyStorageKey, legacyApiKey).ConfigureAwait(false);
                    }
                }

                // Only delete plaintext legacy key after secure write completes (or when empty).
                _preferences.Remove(Constants.PreferenceKeys.ComfyCloudApiKey);
            }

            // 2. Migrate legacy self-hosted URL and custom auth header.
            var hasLegacyServerUrl = _preferences.ContainsKey(Constants.PreferenceKeys.ServerUrl);
            var hasLegacyAuthHeaderName = _preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderName);
            var hasLegacyAuthHeaderValue = _preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderValue);

            if (hasLegacyServerUrl || hasLegacyAuthHeaderName || hasLegacyAuthHeaderValue)
            {
                var legacyServerUrl = hasLegacyServerUrl
                    ? _preferences.Get(Constants.PreferenceKeys.ServerUrl, string.Empty).Trim()
                    : string.Empty;
                var targetBackend = resolveLegacySelfHostedBackend(legacyServerUrl);
                var targetKey = BackendConnectionHelper.NormalizeBackendKey(targetBackend);

                if (hasLegacyAuthHeaderValue)
                {
                    var legacyAuthHeaderValue = _preferences.Get(Constants.PreferenceKeys.AuthHeaderValue, string.Empty).Trim();
                    if (!string.IsNullOrEmpty(legacyAuthHeaderValue))
                    {
                        var authValueStorageKey = getAuthHeaderValueStorageKey(targetKey);
                        var existingAuthValue = await _secureStorage.GetAsync(authValueStorageKey).ConfigureAwait(false);
                        if (string.IsNullOrWhiteSpace(existingAuthValue))
                        {
                            await _secureStorage.SetAsync(authValueStorageKey, legacyAuthHeaderValue).ConfigureAwait(false);
                        }
                    }

                    // Only delete plaintext legacy secret after secure write completes (or when empty).
                    _preferences.Remove(Constants.PreferenceKeys.AuthHeaderValue);
                }

                if (hasLegacyServerUrl)
                {
                    var serverUrlKey = getServerUrlPreferenceKey(targetKey);
                    if (!string.IsNullOrEmpty(legacyServerUrl) && string.IsNullOrWhiteSpace(_preferences.Get(serverUrlKey, string.Empty)))
                    {
                        _preferences.Set(serverUrlKey, legacyServerUrl);
                    }

                    _preferences.Remove(Constants.PreferenceKeys.ServerUrl);
                }

                if (hasLegacyAuthHeaderName)
                {
                    var legacyAuthHeaderName = _preferences.Get(Constants.PreferenceKeys.AuthHeaderName, string.Empty).Trim();
                    var authHeaderNameKey = getAuthHeaderNamePreferenceKey(targetKey);
                    if (!string.IsNullOrEmpty(legacyAuthHeaderName) && string.IsNullOrWhiteSpace(_preferences.Get(authHeaderNameKey, string.Empty)))
                    {
                        _preferences.Set(authHeaderNameKey, legacyAuthHeaderName);
                    }

                    _preferences.Remove(Constants.PreferenceKeys.AuthHeaderName);
                }
            }

            _migrationCompleted = true;
        }
        finally
        {
            _migrationLock.Release();
        }
    }

    private bool hasAnyLegacyKey()
    {
        return _preferences.ContainsKey(Constants.PreferenceKeys.ServerUrl)
            || _preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderName)
            || _preferences.ContainsKey(Constants.PreferenceKeys.AuthHeaderValue)
            || _preferences.ContainsKey(Constants.PreferenceKeys.ComfyCloudApiKey);
    }

    private string resolveLegacySelfHostedBackend(string legacyServerUrl)
    {
        var selectedBackend = _preferences.Get(Constants.PreferenceKeys.SelectedBackend, Constants.BackendNames.SdForgeNeo);
        if (string.Equals(selectedBackend, Constants.BackendNames.ComfyUi, StringComparison.Ordinal))
        {
            return Constants.BackendNames.ComfyUi;
        }

        if (BackendConnectionHelper.IsComfyCloudBackend(selectedBackend))
        {
            if (Uri.TryCreate(legacyServerUrl, UriKind.Absolute, out var parsedUri) && parsedUri.Port == DefaultComfyUiPort)
            {
                return Constants.BackendNames.ComfyUi;
            }

            return Constants.BackendNames.SdForgeNeo;
        }

        return !string.IsNullOrWhiteSpace(selectedBackend)
            ? selectedBackend
            : Constants.BackendNames.SdForgeNeo;
    }

    private void setOrRemovePreferenceValue(string key, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            _preferences.Remove(key);
            return;
        }

        _preferences.Set(key, value);
    }

    private async Task setOrRemoveSecureValueAsync(string key, string value)
    {
        if (string.IsNullOrEmpty(value))
        {
            _secureStorage.Remove(key);
            return;
        }

        await _secureStorage.SetAsync(key, value).ConfigureAwait(false);
    }

    private static string getServerUrlPreferenceKey(string normalizedBackendKey)
        => $"{KeyPrefix}{normalizedBackendKey}.ServerUrl";

    private static string getAuthHeaderNamePreferenceKey(string normalizedBackendKey)
        => $"{KeyPrefix}{normalizedBackendKey}.AuthHeaderName";

    private static string getAuthHeaderValueStorageKey(string normalizedBackendKey)
        => $"{KeyPrefix}{normalizedBackendKey}.AuthHeaderValue";

    private static string getComfyCloudApiKeyStorageKey(string normalizedBackendKey)
        => $"{KeyPrefix}{normalizedBackendKey}.ComfyCloudApiKey";
}

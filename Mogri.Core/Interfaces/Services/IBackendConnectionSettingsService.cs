using Mogri.Models;

namespace Mogri.Interfaces.Services;

/// <summary>
/// Persists per-backend connection settings and stores sensitive credentials in platform secure storage.
/// </summary>
public interface IBackendConnectionSettingsService
{
    string GetSelectedBackend(string defaultBackend);

    void SetSelectedBackend(string backendName);

    Task<BackendConnectionSettings> GetSettingsAsync(string backendName, CancellationToken cancellationToken = default);

    Task SaveSettingsAsync(string backendName, BackendConnectionSettings settings, CancellationToken cancellationToken = default);

    Task<bool> HasConfiguredConnectionAsync(string backendName, CancellationToken cancellationToken = default);
}

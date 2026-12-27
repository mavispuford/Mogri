using Mogri.Enums;

namespace Mogri.Interfaces.Services;

/// <summary>
/// Persists resolved model type classifications per backend server URL.
/// </summary>
public interface IModelMetadataCacheService
{
    /// <summary>
    /// Loads cached model type classifications for the given server key.
    /// A <see langword="null"/> value indicates metadata was checked and no model type was detected.
    /// </summary>
    Task<Dictionary<string, ModelType?>> LoadAsync(string serverKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces and persists cached model type classifications for the given server key.
    /// </summary>
    Task SaveAsync(string serverKey, IReadOnlyDictionary<string, ModelType?> entries, CancellationToken cancellationToken = default);
}

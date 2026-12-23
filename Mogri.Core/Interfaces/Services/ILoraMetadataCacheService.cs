using Mogri.Enums;

namespace Mogri.Interfaces.Services;

/// <summary>
/// Persists resolved LoRA base-model classifications per backend server URL.
/// </summary>
public interface ILoraMetadataCacheService
{
    /// <summary>
    /// Loads cached LoRA base-model classifications for the given server key.
    /// </summary>
    Task<Dictionary<string, LoraBaseModel>> LoadAsync(string serverKey, CancellationToken cancellationToken = default);

    /// <summary>
    /// Replaces and persists cached LoRA base-model classifications for the given server key.
    /// </summary>
    Task SaveAsync(string serverKey, IReadOnlyDictionary<string, LoraBaseModel> entries, CancellationToken cancellationToken = default);
}

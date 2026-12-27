using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Versioned persistent cache envelope storing resolved model type classifications per server URL.
/// A <see langword="null"/> entry indicates metadata was checked and no model type was detected.
/// </summary>
public sealed class ModelMetadataCacheDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public Dictionary<string, Dictionary<string, ModelType?>> Servers { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

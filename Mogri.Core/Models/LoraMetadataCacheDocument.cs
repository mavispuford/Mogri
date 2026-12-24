using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Versioned persistent cache envelope storing LoRA base-model classifications per server URL.
/// </summary>
public sealed class LoraMetadataCacheDocument
{
    public const int CurrentVersion = 1;

    public int Version { get; set; } = CurrentVersion;

    public Dictionary<string, Dictionary<string, LoraBaseModel>> Servers { get; set; } =
        new(StringComparer.OrdinalIgnoreCase);
}

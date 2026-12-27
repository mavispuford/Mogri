using System.Text.RegularExpressions;
using Mogri.Enums;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Provides friendly display labels, inference rules, and summary formatting helpers for <see cref="ModelType"/> and generation settings.
/// </summary>
public static partial class ModelTypeHelper
{
    /// <summary>
    /// Returns the user-facing display name for a <see cref="ModelType"/>.
    /// </summary>
    public static string GetDisplayName(ModelType modelType)
    {
        return modelType switch
        {
            ModelType.SD15 => "SD 1.5",
            ModelType.SDXL => "SDXL",
            ModelType.ZImageTurbo => "Z-Image Turbo",
            ModelType.Flux => "FLUX",
            ModelType.Krea2Turbo => "Krea 2 Turbo",
            ModelType.Krea2Raw => "Krea 2 Raw",
            _ => modelType.ToString()
        };
    }

    /// <summary>
    /// Creates the ordered list of selectable model type options with friendly labels.
    /// </summary>
    public static List<ModelTypeOption> CreateOptions()
    {
        return Enum.GetValues<ModelType>()
            .Select(modelType => new ModelTypeOption(modelType, GetDisplayName(modelType)))
            .ToList();
    }

    /// <summary>
    /// Attempts to infer a <see cref="ModelType"/> from a model key and display name.
    /// Returns <see langword="false"/> when the name is ambiguous.
    /// </summary>
    public static bool TryInferFromModelIdentity(string? key, string? displayName, out ModelType modelType)
    {
        var identity = $"{key} {displayName}";
        if (string.IsNullOrWhiteSpace(identity))
        {
            modelType = default;
            return false;
        }

        if (containsAny(identity, "zimage", "z_image", "z-image"))
        {
            modelType = ModelType.ZImageTurbo;
            return true;
        }

        var isExplicitKrea2 = containsAny(identity, "krea2", "krea_2", "krea-2", "krea 2");
        if (isExplicitKrea2 ||
            (identity.Contains("krea", StringComparison.OrdinalIgnoreCase) &&
             !identity.Contains("flux", StringComparison.OrdinalIgnoreCase)))
        {
            modelType = identity.Contains("raw", StringComparison.OrdinalIgnoreCase)
                ? ModelType.Krea2Raw
                : ModelType.Krea2Turbo;
            return true;
        }

        if (identity.Contains("flux", StringComparison.OrdinalIgnoreCase))
        {
            modelType = ModelType.Flux;
            return true;
        }

        if (containsAny(identity, "sd15", "sd1.5", "sd_15", "sd-15", "sd_1.5", "sd-1.5", "v1-5", "v1_5"))
        {
            modelType = ModelType.SD15;
            return true;
        }

        if (containsAny(identity, "sdxl", "sd_xl", "sd-xl", "pony", "illustrious", "noobai") ||
            SdxlTokenRegex().IsMatch(identity))
        {
            modelType = ModelType.SDXL;
            return true;
        }

        modelType = default;
        return false;
    }

    /// <summary>
    /// Determines whether a model key and display name match the specified <see cref="ModelType"/>.
    /// </summary>
    public static bool MatchesModelType(string? key, string? displayName, ModelType modelType)
    {
        return TryInferFromModelIdentity(key, displayName, out var inferred) && inferred == modelType;
    }

    /// <summary>
    /// Returns the backend-appropriate label for the distilled CFG / guidance / shift setting.
    /// </summary>
    public static string GetDistilledCfgLabel(ModelType modelType, BackendCapabilities capabilities)
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        if (!capabilities.UsesModelSamplingShift)
        {
            return "Distilled CFG:";
        }

        if (modelType == ModelType.Flux)
        {
            return "Flux Guidance:";
        }

        if (modelType is ModelType.ZImageTurbo or ModelType.Krea2Turbo)
        {
            return "Shift:";
        }

        return "Distilled CFG:";
    }

    /// <summary>
    /// Returns a short subtitle describing how upscaling behaves on the active backend.
    /// </summary>
    public static string GetUpscalingSubtitle(BackendCapabilities capabilities, bool hasInitImage)
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        return capabilities.SupportsHiresFix && !hasInitImage
            ? "Hires Fix pass"
            : "Pixel upscale model";
    }

    /// <summary>
    /// Builds a compact one-line summary of the active advanced generation settings.
    /// </summary>
    public static string BuildAdvancedSummary(
        ModelType modelType,
        BackendCapabilities capabilities,
        string? sampler,
        string? scheduler,
        bool isDistilledCfgVisible,
        string? distilledCfg,
        bool isSeamlessVisible,
        bool enableTiling)
    {
        ArgumentNullException.ThrowIfNull(capabilities);

        var parts = new List<string> { GetDisplayName(modelType) };

        if (isDistilledCfgVisible && !string.IsNullOrWhiteSpace(distilledCfg))
        {
            var label = GetDistilledCfgLabel(modelType, capabilities).TrimEnd(':');
            parts.Add($"{label} {distilledCfg.Trim()}");
        }

        if (capabilities.SupportsSamplerList && !string.IsNullOrWhiteSpace(sampler))
        {
            parts.Add(sampler.Trim());
        }

        if (capabilities.SupportsSchedulers && !string.IsNullOrWhiteSpace(scheduler))
        {
            parts.Add(scheduler.Trim());
        }

        if (isSeamlessVisible && enableTiling)
        {
            parts.Add("Tiled");
        }

        return string.Join(" · ", parts);
    }

    /// <summary>
    /// Formats the compact image count label, showing the breakdown when parallel batch size exceeds 1.
    /// </summary>
    public static string FormatImagesSummary(
        int batchCount,
        int batchSize,
        bool supportsBatchCount,
        bool supportsBatchSize)
    {
        var effectiveBatchCount = supportsBatchCount ? Math.Clamp(batchCount, 1, 9) : 1;
        var effectiveBatchSize = supportsBatchSize ? Math.Clamp(batchSize, 1, 9) : 1;
        var total = effectiveBatchCount * effectiveBatchSize;

        return supportsBatchCount && effectiveBatchSize > 1
            ? $"{total} ({effectiveBatchCount}×{effectiveBatchSize})"
            : total.ToString();
    }

    private static bool containsAny(string value, params string[] candidates)
    {
        return candidates.Any(candidate => value.Contains(candidate, StringComparison.OrdinalIgnoreCase));
    }

    [GeneratedRegex(@"xl(?=$|[^a-z]|v\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdxlTokenRegex();
}

using System.Text.Json;
using System.Text.RegularExpressions;
using Mogri.Enums;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Provides friendly display labels, metadata/name inference rules, and summary formatting helpers for <see cref="ModelType"/> and generation settings.
/// </summary>
public static partial class ModelTypeHelper
{
    private static readonly string[] AuthoritativeMetadataKeys =
    [
        "modelspec.architecture",
        "ss_base_model_version",
        "base_model",
        "model_type"
    ];

    private static readonly string[] SecondaryMetadataKeys =
    [
        "modelspec.title",
        "merge_engine",
        "ss_sd_model_name",
        "modelspec.sai_model_spec"
    ];

    private static readonly string[] KreaVariantMetadataKeys =
    [
        "modelspec.title",
        "merge_engine",
        "ss_sd_model_name"
    ];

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
        return TryInferFromModelIdentity(out modelType, key, displayName);
    }

    /// <summary>
    /// Attempts to infer a <see cref="ModelType"/> from one or more identity candidate strings.
    /// Returns <see langword="false"/> when no candidate matches a known architecture.
    /// </summary>
    public static bool TryInferFromModelIdentity(out ModelType modelType, params string?[] candidates)
    {
        if (candidates is null || candidates.Length == 0)
        {
            modelType = default;
            return false;
        }

        var nonEmptyCandidates = candidates.Where(c => !string.IsNullOrWhiteSpace(c)).Select(c => c!).ToArray();
        if (nonEmptyCandidates.Length == 0)
        {
            modelType = default;
            return false;
        }

        foreach (var candidate in nonEmptyCandidates)
        {
            if (tryClassifyText(candidate, out var classified))
            {
                if (classified is ModelType.Krea2Turbo or ModelType.Krea2Raw)
                {
                    modelType = resolveKreaVariant(nonEmptyCandidates);
                }
                else
                {
                    modelType = classified;
                }

                return true;
            }
        }

        modelType = default;
        return false;
    }

    /// <summary>
    /// Attempts to detect a <see cref="ModelType"/> from a safetensors/checkpoint JSON metadata payload.
    /// Checks authoritative spec keys first, then structured embedded ComfyUI <c>prompt</c> loader/saver/LoRA inputs,
    /// then secondary metadata keys. Does not scan freeform <c>workflow</c> notes or prompt text.
    /// </summary>
    public static bool TryDetectFromMetadataJson(
        string? metadataJson,
        out ModelType modelType,
        string? fallbackKey = null,
        string? fallbackDisplayName = null)
    {
        modelType = default;

        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return false;
            }

            return TryDetectFromMetadataElement(document.RootElement, out modelType, fallbackKey, fallbackDisplayName);
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Attempts to detect a <see cref="ModelType"/> from a parsed JSON metadata object element.
    /// </summary>
    public static bool TryDetectFromMetadataElement(
        JsonElement root,
        out ModelType modelType,
        string? fallbackKey = null,
        string? fallbackDisplayName = null)
    {
        modelType = default;

        if (root.ValueKind != JsonValueKind.Object)
        {
            return false;
        }

        var scalars = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);
        JsonElement? promptElement = null;

        foreach (var property in root.EnumerateObject())
        {
            if (string.Equals(property.Name, "prompt", StringComparison.OrdinalIgnoreCase))
            {
                promptElement = property.Value;
                continue;
            }

            switch (property.Value.ValueKind)
            {
                case JsonValueKind.String:
                {
                    var value = property.Value.GetString();
                    if (!string.IsNullOrWhiteSpace(value))
                    {
                        scalars[property.Name] = value;
                    }

                    break;
                }
                case JsonValueKind.Number:
                    scalars[property.Name] = property.Value.GetRawText();
                    break;
                case JsonValueKind.True:
                    scalars[property.Name] = "true";
                    break;
                case JsonValueKind.False:
                    scalars[property.Name] = "false";
                    break;
            }
        }

        var loaderCandidates = new List<string>();
        var saverCandidates = new List<string>();
        var loraCandidates = new List<string>();

        if (promptElement.HasValue)
        {
            extractComfyPromptCandidates(promptElement.Value, loaderCandidates, saverCandidates, loraCandidates);
        }

        // Tier 1: Authoritative spec / training keys
        foreach (var key in AuthoritativeMetadataKeys)
        {
            if (!scalars.TryGetValue(key, out var value) ||
                string.Equals(value.Trim(), "auto", StringComparison.OrdinalIgnoreCase))
            {
                continue;
            }

            if (tryClassifyText(value, out var classified))
            {
                modelType = classified is ModelType.Krea2Turbo or ModelType.Krea2Raw
                    ? resolveKreaVariant(buildKreaVariantHints(value, scalars, loaderCandidates, saverCandidates, fallbackKey, fallbackDisplayName))
                    : classified;
                return true;
            }
        }

        // Tier 2: Structured ComfyUI embedded "prompt" graph (loader -> saver -> lora inputs)
        if (tryClassifyOrderedCandidates(loaderCandidates, out var loaderType))
        {
            modelType = loaderType is ModelType.Krea2Turbo or ModelType.Krea2Raw
                ? resolveKreaVariant(buildKreaVariantHints(null, scalars, loaderCandidates, saverCandidates, fallbackKey, fallbackDisplayName))
                : loaderType;
            return true;
        }

        if (tryClassifyOrderedCandidates(saverCandidates, out var saverType))
        {
            modelType = saverType is ModelType.Krea2Turbo or ModelType.Krea2Raw
                ? resolveKreaVariant(buildKreaVariantHints(null, scalars, loaderCandidates, saverCandidates, fallbackKey, fallbackDisplayName))
                : saverType;
            return true;
        }

        if (tryClassifyOrderedCandidates(loraCandidates, out var loraType))
        {
            modelType = loraType is ModelType.Krea2Turbo or ModelType.Krea2Raw
                ? resolveKreaVariant(buildKreaVariantHints(null, scalars, loaderCandidates, saverCandidates, fallbackKey, fallbackDisplayName))
                : loraType;
            return true;
        }

        // Tier 3: Secondary metadata keys
        foreach (var key in SecondaryMetadataKeys)
        {
            if (!scalars.TryGetValue(key, out var value))
            {
                continue;
            }

            if (tryClassifyText(value, out var classified))
            {
                modelType = classified is ModelType.Krea2Turbo or ModelType.Krea2Raw
                    ? resolveKreaVariant(buildKreaVariantHints(value, scalars, loaderCandidates, saverCandidates, fallbackKey, fallbackDisplayName))
                    : classified;
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Resolves a <see cref="ModelType"/> by inspecting metadata JSON first and falling back to key and display name inference.
    /// </summary>
    public static bool TryResolveModelType(
        string? metadataJson,
        string? key,
        string? displayName,
        out ModelType modelType)
    {
        if (TryDetectFromMetadataJson(metadataJson, out modelType, key, displayName))
        {
            return true;
        }

        return TryInferFromModelIdentity(key, displayName, out modelType);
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

    private static bool tryClassifyOrderedCandidates(IReadOnlyList<string> candidates, out ModelType modelType)
    {
        for (var i = 0; i < candidates.Count; i++)
        {
            if (tryClassifyText(candidates[i], out modelType))
            {
                return true;
            }
        }

        modelType = default;
        return false;
    }

    private static bool tryClassifyText(string value, out ModelType modelType)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            modelType = default;
            return false;
        }

        // Strict ordering: explicit Krea 2 before Flux/SDXL (e.g. PrimeLustXL_v1_Krea2_...),
        // Flux before bare Krea (e.g. flux1-krea-dev), then Z-Image, SDXL, SD 1.5.
        if (ExplicitKrea2Regex().IsMatch(value))
        {
            modelType = resolveKreaVariant([value]);
            return true;
        }

        if (FluxRegex().IsMatch(value))
        {
            modelType = ModelType.Flux;
            return true;
        }

        if (BareKreaRegex().IsMatch(value))
        {
            modelType = resolveKreaVariant([value]);
            return true;
        }

        if (ZImageRegex().IsMatch(value))
        {
            modelType = ModelType.ZImageTurbo;
            return true;
        }

        if (SdxlRegex().IsMatch(value) || SdxlTokenRegex().IsMatch(value))
        {
            modelType = ModelType.SDXL;
            return true;
        }

        if (Sd15Regex().IsMatch(value))
        {
            modelType = ModelType.SD15;
            return true;
        }

        modelType = default;
        return false;
    }

    private static IEnumerable<string?> buildKreaVariantHints(
        string? primaryValue,
        IReadOnlyDictionary<string, string> scalars,
        IReadOnlyList<string> loaderCandidates,
        IReadOnlyList<string> saverCandidates,
        string? fallbackKey,
        string? fallbackDisplayName)
    {
        if (!string.IsNullOrWhiteSpace(primaryValue))
        {
            yield return primaryValue;
        }

        foreach (var key in KreaVariantMetadataKeys)
        {
            if (scalars.TryGetValue(key, out var val))
            {
                yield return val;
            }
        }

        for (var i = 0; i < loaderCandidates.Count; i++)
        {
            yield return loaderCandidates[i];
        }

        for (var i = 0; i < saverCandidates.Count; i++)
        {
            yield return saverCandidates[i];
        }

        yield return fallbackKey;
        yield return fallbackDisplayName;
    }

    private static ModelType resolveKreaVariant(IEnumerable<string?> hints)
    {
        var hasRaw = false;
        var hasTurbo = false;

        foreach (var hint in hints)
        {
            if (string.IsNullOrWhiteSpace(hint))
            {
                continue;
            }

            if (TurboTokenRegex().IsMatch(hint))
            {
                hasTurbo = true;
            }

            if (RawTokenRegex().IsMatch(hint))
            {
                hasRaw = true;
            }
        }

        return hasRaw && !hasTurbo ? ModelType.Krea2Raw : ModelType.Krea2Turbo;
    }

    private static void extractComfyPromptCandidates(
        JsonElement promptElement,
        List<string> loaderCandidates,
        List<string> saverCandidates,
        List<string> loraCandidates)
    {
        if (promptElement.ValueKind == JsonValueKind.String)
        {
            var rawJson = promptElement.GetString();
            if (string.IsNullOrWhiteSpace(rawJson))
            {
                return;
            }

            try
            {
                using var promptDocument = JsonDocument.Parse(rawJson);
                if (promptDocument.RootElement.ValueKind == JsonValueKind.Object)
                {
                    collectComfyPromptNodeCandidates(promptDocument.RootElement, loaderCandidates, saverCandidates, loraCandidates);
                }
            }
            catch (Exception ex) when (ex is JsonException or InvalidOperationException)
            {
                // Ignore malformed embedded prompt JSON.
            }

            return;
        }

        if (promptElement.ValueKind == JsonValueKind.Object)
        {
            collectComfyPromptNodeCandidates(promptElement, loaderCandidates, saverCandidates, loraCandidates);
        }
    }

    private static void collectComfyPromptNodeCandidates(
        JsonElement promptObject,
        List<string> loaderCandidates,
        List<string> saverCandidates,
        List<string> loraCandidates)
    {
        foreach (var nodeProperty in promptObject.EnumerateObject())
        {
            var node = nodeProperty.Value;
            if (node.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var classType = node.TryGetProperty("class_type", out var classTypeElement) &&
                classTypeElement.ValueKind == JsonValueKind.String
                    ? classTypeElement.GetString() ?? string.Empty
                    : string.Empty;

            if (!node.TryGetProperty("inputs", out var inputs) || inputs.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var isUpscaleNode = classType.Contains("Upscale", StringComparison.OrdinalIgnoreCase);
            var isModelLoaderClass = !isUpscaleNode && (
                classType.Contains("Loader", StringComparison.OrdinalIgnoreCase) ||
                classType.Contains("Checkpoint", StringComparison.OrdinalIgnoreCase) ||
                classType.Contains("UNET", StringComparison.OrdinalIgnoreCase) ||
                classType.Contains("Diffusion", StringComparison.OrdinalIgnoreCase));
            var isModelSaverClass =
                classType.Contains("Save", StringComparison.OrdinalIgnoreCase) &&
                !classType.Contains("Image", StringComparison.OrdinalIgnoreCase) &&
                !classType.Contains("Preview", StringComparison.OrdinalIgnoreCase) &&
                !classType.Contains("Video", StringComparison.OrdinalIgnoreCase);

            foreach (var input in inputs.EnumerateObject())
            {
                if (input.Value.ValueKind != JsonValueKind.String)
                {
                    continue;
                }

                var value = input.Value.GetString();
                if (string.IsNullOrWhiteSpace(value) ||
                    string.Equals(value.Trim(), "None", StringComparison.OrdinalIgnoreCase))
                {
                    continue;
                }

                var inputName = input.Name;
                if (inputName.Equals("unet_name", StringComparison.OrdinalIgnoreCase) ||
                    inputName.Equals("ckpt_name", StringComparison.OrdinalIgnoreCase) ||
                    inputName.Equals("checkpoint_name", StringComparison.OrdinalIgnoreCase) ||
                    (isModelLoaderClass && inputName.Equals("model_name", StringComparison.OrdinalIgnoreCase)))
                {
                    loaderCandidates.Add(value);
                }
                else if (isModelSaverClass && inputName.Equals("filename_prefix", StringComparison.OrdinalIgnoreCase))
                {
                    saverCandidates.Add(value);
                }
                else if (isLoraInputName(inputName))
                {
                    loraCandidates.Add(value);
                }
            }
        }
    }

    private static bool isLoraInputName(string inputName)
    {
        if (inputName.Equals("lora_name", StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        if (!inputName.StartsWith("lora_", StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        return !inputName.Contains("strength", StringComparison.OrdinalIgnoreCase) &&
               !inputName.Contains("weight", StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"(?<![a-z0-9])krea[\s._-]*2(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ExplicitKrea2Regex();

    [GeneratedRegex(@"(?<![a-z0-9])krea(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex BareKreaRegex();

    [GeneratedRegex(@"(?<![a-z0-9])flux", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FluxRegex();

    [GeneratedRegex(@"(?<![a-z0-9])(?:z[\s._-]*image|zimage|lumina[\s._-]*2)(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ZImageRegex();

    [GeneratedRegex(@"sdxl|(?<![a-z0-9])(?:sd[\s._-]+xl|stable[\s._-]*diffusion[\s._-]*xl|pony(?:$|[\s._/\\-]|diffusion|xl|v\d)|illustrious|noob[\s._-]*ai)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdxlRegex();

    [GeneratedRegex(@"xl(?=$|[^a-z]|v\d)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdxlTokenRegex();

    [GeneratedRegex(@"(?<![a-z0-9])(?:sd[\s._-]*1[\s._-]*5|sd[\s._-]*v1|v1[_-]5|stable[\s._-]*diffusion[\s._-]*(?:v1|1[\s._-]*5))(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sd15Regex();

    [GeneratedRegex(@"(?<![a-z])raw(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex RawTokenRegex();

    [GeneratedRegex(@"(?<![a-z])turbo(?![a-z])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex TurboTokenRegex();
}

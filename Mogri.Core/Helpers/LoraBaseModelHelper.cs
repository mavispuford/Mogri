using System.Text.Json;
using System.Text.RegularExpressions;
using Mogri.Enums;

namespace Mogri.Helpers;

/// <summary>
/// Classifies LoRA base models from safetensors metadata, paths, and filenames,
/// and evaluates compatibility with selected <see cref="ModelType"/> values.
/// </summary>
public static partial class LoraBaseModelHelper
{
    /// <summary>
    /// Returns the user-facing display name for a <see cref="LoraBaseModel"/>.
    /// </summary>
    public static string GetDisplayName(LoraBaseModel baseModel)
    {
        return baseModel switch
        {
            LoraBaseModel.SD15 => "SD 1.5",
            LoraBaseModel.SDXL => "SDXL",
            LoraBaseModel.ZImage => "Z-Image",
            LoraBaseModel.Flux => "FLUX",
            LoraBaseModel.Krea2 => "Krea 2",
            LoraBaseModel.Unknown => "Unknown",
            _ => baseModel.ToString()
        };
    }

    /// <summary>
    /// Detects a LoRA base model from metadata entries using case-insensitive keys in priority order.
    /// </summary>
    public static LoraBaseModel DetectFromMetadata(IReadOnlyDictionary<string, string?>? metadata)
    {
        if (metadata is null || metadata.Count == 0)
        {
            return LoraBaseModel.Unknown;
        }

        var result = detectFromKey(metadata, "ss_base_model_version", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        result = detectFromKey(metadata, "modelspec.architecture", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        result = detectFromKey(metadata, "modelspec.sai_model_spec", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        result = detectFromKey(metadata, "base_model", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        result = detectFromKey(metadata, "model_type", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        result = detectFromKey(metadata, "ss_sd_model_name", classifyValue);
        if (result != LoraBaseModel.Unknown)
        {
            return result;
        }

        return detectFromKey(metadata, "ss_network_module", classifyNetworkModule);
    }

    /// <summary>
    /// Safely parses a JSON metadata object and detects the LoRA base model from its scalar properties.
    /// </summary>
    public static LoraBaseModel DetectFromMetadataJson(string? metadataJson)
    {
        return TryDetectFromMetadataJson(metadataJson, out var baseModel)
            ? baseModel
            : LoraBaseModel.Unknown;
    }

    /// <summary>
    /// Attempts to parse a JSON metadata object and detect the LoRA base model from its scalar properties.
    /// Returns <see langword="false"/> when <paramref name="metadataJson"/> is blank, malformed, or not a JSON object.
    /// </summary>
    public static bool TryDetectFromMetadataJson(string? metadataJson, out LoraBaseModel baseModel)
    {
        baseModel = LoraBaseModel.Unknown;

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

            var metadata = new Dictionary<string, string?>(StringComparer.OrdinalIgnoreCase);
            foreach (var property in document.RootElement.EnumerateObject())
            {
                switch (property.Value.ValueKind)
                {
                    case JsonValueKind.String:
                        metadata[property.Name] = property.Value.GetString();
                        break;
                    case JsonValueKind.Number:
                        metadata[property.Name] = property.Value.GetRawText();
                        break;
                    case JsonValueKind.True:
                        metadata[property.Name] = "true";
                        break;
                    case JsonValueKind.False:
                        metadata[property.Name] = "false";
                        break;
                    default:
                        break;
                }
            }

            baseModel = DetectFromMetadata(metadata);
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            return false;
        }
    }

    /// <summary>
    /// Detects a LoRA base model from one or more file paths, subfolder names, or display names.
    /// </summary>
    public static LoraBaseModel DetectFromPathOrName(params string?[] candidates)
    {
        if (candidates is null || candidates.Length == 0)
        {
            return LoraBaseModel.Unknown;
        }

        foreach (var candidate in candidates)
        {
            if (string.IsNullOrWhiteSpace(candidate))
            {
                continue;
            }

            var detected = classifyValue(candidate);
            if (detected != LoraBaseModel.Unknown)
            {
                return detected;
            }
        }

        return LoraBaseModel.Unknown;
    }

    /// <summary>
    /// Resolves a LoRA base model by inspecting authoritative metadata first and falling back to path/name hints.
    /// </summary>
    public static LoraBaseModel ResolveBaseModel(
        IReadOnlyDictionary<string, string?>? metadata,
        params string?[] pathOrNameCandidates)
    {
        var fromMetadata = DetectFromMetadata(metadata);
        if (fromMetadata != LoraBaseModel.Unknown)
        {
            return fromMetadata;
        }

        return DetectFromPathOrName(pathOrNameCandidates);
    }

    /// <summary>
    /// Determines whether a LoRA with the given <paramref name="baseModel"/> is compatible with <paramref name="modelType"/>.
    /// Unknown base models and unrecognized model types fail open and return <see langword="true"/>.
    /// </summary>
    public static bool IsCompatible(LoraBaseModel baseModel, ModelType modelType)
    {
        if (baseModel == LoraBaseModel.Unknown)
        {
            return true;
        }

        return modelType switch
        {
            ModelType.SD15 => baseModel == LoraBaseModel.SD15,
            ModelType.SDXL => baseModel == LoraBaseModel.SDXL,
            ModelType.ZImageTurbo => baseModel == LoraBaseModel.ZImage,
            ModelType.Flux => baseModel == LoraBaseModel.Flux,
            ModelType.Krea2Turbo or ModelType.Krea2Raw => baseModel == LoraBaseModel.Krea2,
            _ => true
        };
    }

    private static LoraBaseModel detectFromKey(
        IReadOnlyDictionary<string, string?> metadata,
        string key,
        Func<string?, LoraBaseModel> classifier)
    {
        if (!tryGetValueIgnoreCase(metadata, key, out var value))
        {
            return LoraBaseModel.Unknown;
        }

        return classifier(value);
    }

    private static bool tryGetValueIgnoreCase(
        IReadOnlyDictionary<string, string?> metadata,
        string key,
        out string? value)
    {
        if (metadata.TryGetValue(key, out value))
        {
            return true;
        }

        foreach (var pair in metadata)
        {
            if (string.Equals(pair.Key, key, StringComparison.OrdinalIgnoreCase))
            {
                value = pair.Value;
                return true;
            }
        }

        value = null;
        return false;
    }

    private static LoraBaseModel classifyValue(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return LoraBaseModel.Unknown;
        }

        // Check Krea 2 before Flux, and Flux before any generic krea token so flux-krea classifies as Flux.
        if (Krea2Regex().IsMatch(value))
        {
            return LoraBaseModel.Krea2;
        }

        if (FluxRegex().IsMatch(value))
        {
            return LoraBaseModel.Flux;
        }

        if (ZImageRegex().IsMatch(value))
        {
            return LoraBaseModel.ZImage;
        }

        // Check SDXL before SD15 so stable-diffusion-xl-v1-base does not match SD15.
        if (SdxlRegex().IsMatch(value))
        {
            return LoraBaseModel.SDXL;
        }

        if (Sd15Regex().IsMatch(value))
        {
            return LoraBaseModel.SD15;
        }

        return LoraBaseModel.Unknown;
    }

    private static LoraBaseModel classifyNetworkModule(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
        {
            return LoraBaseModel.Unknown;
        }

        if (Krea2Regex().IsMatch(value))
        {
            return LoraBaseModel.Krea2;
        }

        if (FluxRegex().IsMatch(value))
        {
            return LoraBaseModel.Flux;
        }

        if (ZImageRegex().IsMatch(value))
        {
            return LoraBaseModel.ZImage;
        }

        if (SdxlModuleRegex().IsMatch(value))
        {
            return LoraBaseModel.SDXL;
        }

        if (Sd15ModuleRegex().IsMatch(value))
        {
            return LoraBaseModel.SD15;
        }

        return LoraBaseModel.Unknown;
    }

    [GeneratedRegex(@"(?<![a-z0-9])krea[\s._-]*2(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Krea2Regex();

    [GeneratedRegex(@"(?<![a-z0-9])flux", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex FluxRegex();

    [GeneratedRegex(@"(?<![a-z0-9])(?:z[\s._-]*image|lumina[\s._-]*2)(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex ZImageRegex();

    [GeneratedRegex(@"sdxl|(?<![a-z0-9])(?:sd[\s._-]+xl|stable[\s._-]*diffusion[\s._-]*xl|pony(?:$|[\s._/\\-]|diffusion|xl|v\d)|illustrious|noob[\s._-]*ai)", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdxlRegex();

    [GeneratedRegex(@"(?<![a-z0-9])(?:sd[\s._-]*1[\s._-]*5|sd[\s._-]*v1|v1[_-]5|stable[\s._-]*diffusion[\s._-]*(?:v1|1[\s._-]*5))(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sd15Regex();

    [GeneratedRegex(@"(?<![a-z0-9])sd[\s._-]*xl", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex SdxlModuleRegex();

    [GeneratedRegex(@"(?<![a-z0-9])sd[\s._-]*1[\s._-]*5(?![0-9])", RegexOptions.IgnoreCase | RegexOptions.CultureInvariant)]
    private static partial Regex Sd15ModuleRegex();
}

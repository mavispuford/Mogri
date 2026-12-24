using System.Text.Json;
using Mogri.Enums;

namespace Mogri.Helpers;

/// <summary>
/// Parses resource metadata returned by ComfyUI.
/// </summary>
public static class ComfyUiResourceHelper
{
    /// <summary>
    /// Extracts the available upscaler model names from ComfyUI object info.
    /// </summary>
    public static IReadOnlyList<string> ParseUpscalerModelNames(string? objectInfoJson)
    {
        if (string.IsNullOrWhiteSpace(objectInfoJson))
        {
            return Array.Empty<string>();
        }

        try
        {
            using var document = JsonDocument.Parse(objectInfoJson);
            var root = document.RootElement;
            if (!root.TryGetProperty("UpscaleModelLoader", out var loader) ||
                loader.ValueKind != JsonValueKind.Object ||
                !loader.TryGetProperty("input", out var input) ||
                input.ValueKind != JsonValueKind.Object ||
                !input.TryGetProperty("required", out var required) ||
                required.ValueKind != JsonValueKind.Object ||
                !required.TryGetProperty("model_name", out var modelName) ||
                modelName.ValueKind != JsonValueKind.Array)
            {
                return Array.Empty<string>();
            }

            var names = new List<string>();
            var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            var usesComboSchema = modelName.GetArrayLength() > 0 &&
                modelName[0].ValueKind == JsonValueKind.String &&
                string.Equals(modelName[0].GetString(), "COMBO", StringComparison.OrdinalIgnoreCase);

            if (usesComboSchema)
            {
                if (modelName.GetArrayLength() >= 2 &&
                    modelName[1].ValueKind == JsonValueKind.Object &&
                    modelName[1].TryGetProperty("options", out var options) &&
                    options.ValueKind == JsonValueKind.Array)
                {
                    addNames(options, names, seenNames);
                }

                return names;
            }

            if (modelName.EnumerateArray().All(value => value.ValueKind == JsonValueKind.String))
            {
                addNames(modelName, names, seenNames);
            }

            return names;
        }
        catch (JsonException)
        {
            return Array.Empty<string>();
        }
        catch (InvalidOperationException)
        {
            return Array.Empty<string>();
        }
    }

    /// <summary>
    /// Returns the exact server-provided upscaler name for a case-insensitive selection.
    /// </summary>
    public static string? FindUpscalerModelName(IEnumerable<string>? availableNames, string? requestedName)
    {
        if (availableNames == null || string.IsNullOrWhiteSpace(requestedName))
        {
            return null;
        }

        var requested = requestedName.Trim();
        return availableNames.FirstOrDefault(name =>
            string.Equals(name, requested, StringComparison.OrdinalIgnoreCase));
    }

    /// <summary>
    /// Builds the ComfyUI metadata endpoint URL for the specified LoRA filename.
    /// </summary>
    public static string BuildLoraMetadataEndpoint(string loraName)
    {
        return "/api/view_metadata/loras?filename=" + Uri.EscapeDataString(loraName ?? string.Empty);
    }

    /// <summary>
    /// Builds a properly URL-encoded ComfyUI <c>/api/view</c> endpoint URL for an output image.
    /// </summary>
    public static string BuildViewImageEndpoint(string filename, string? subfolder = null, string? type = null)
    {
        var escapedFilename = Uri.EscapeDataString(filename ?? string.Empty);
        var resolvedType = string.IsNullOrWhiteSpace(type) ? "output" : type;
        var escapedType = Uri.EscapeDataString(resolvedType);

        if (!string.IsNullOrEmpty(subfolder))
        {
            var escapedSubfolder = Uri.EscapeDataString(subfolder);
            return $"/api/view?filename={escapedFilename}&subfolder={escapedSubfolder}&type={escapedType}";
        }

        return $"/api/view?filename={escapedFilename}&type={escapedType}";
    }

    /// <summary>
    /// Builds a properly URL-encoded ComfyUI <c>/api/view</c> endpoint URL for the specified output image reference.
    /// </summary>
    public static string BuildViewImageEndpoint(Models.ComfyUiOutputImage image)
    {
        ArgumentNullException.ThrowIfNull(image);
        return BuildViewImageEndpoint(image.Filename, image.Subfolder, image.Type);
    }

    /// <summary>
    /// Returns the preference key used to persist the active model type for the specified Comfy backend.
    /// </summary>
    public static string GetModelTypePreferenceKey(bool isComfyCloud)
    {
        return isComfyCloud
            ? Constants.PreferenceKeys.ComfyCloudModelType
            : Constants.PreferenceKeys.ComfyUiModelType;
    }

    /// <summary>
    /// Returns the preference key used to persist the selected model key for the specified Comfy backend.
    /// </summary>
    public static string GetSelectedModelPreferenceKey(bool isComfyCloud)
    {
        return isComfyCloud
            ? Constants.PreferenceKeys.ComfyCloudSelectedModel
            : Constants.PreferenceKeys.ComfyUiSelectedModel;
    }

    /// <summary>
    /// Parses a LoRA base model from ComfyUI metadata JSON, falling back to path or filename hints.
    /// </summary>
    public static LoraBaseModel ParseLoraBaseModel(string? metadataJson, string loraName)
    {
        TryParseLoraBaseModel(metadataJson, loraName, out var baseModel);
        return baseModel;
    }

    /// <summary>
    /// Attempts to parse a LoRA base model from ComfyUI metadata JSON, falling back to path or filename hints.
    /// Returns <see langword="false"/> when <paramref name="metadataJson"/> is blank, malformed, or not a JSON object.
    /// </summary>
    public static bool TryParseLoraBaseModel(string? metadataJson, string loraName, out LoraBaseModel baseModel)
    {
        if (!LoraBaseModelHelper.TryDetectFromMetadataJson(metadataJson, out var fromMetadata))
        {
            baseModel = LoraBaseModelHelper.DetectFromPathOrName(loraName);
            return false;
        }

        baseModel = fromMetadata != LoraBaseModel.Unknown
            ? fromMetadata
            : LoraBaseModelHelper.DetectFromPathOrName(loraName);
        return true;
    }

    private static void addNames(JsonElement values, ICollection<string> names, ISet<string> seenNames)
    {
        foreach (var value in values.EnumerateArray())
        {
            if (value.ValueKind != JsonValueKind.String)
            {
                continue;
            }

            var name = value.GetString();
            if (!string.IsNullOrWhiteSpace(name) && seenNames.Add(name))
            {
                names.Add(name);
            }
        }
    }
}
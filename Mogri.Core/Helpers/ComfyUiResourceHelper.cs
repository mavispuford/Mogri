using System.Text.Json;
using Mogri.Enums;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Parses resource metadata returned by ComfyUI.
/// </summary>
public static class ComfyUiResourceHelper
{
    /// <summary>
    /// Builds the targeted ComfyUI object-info endpoint URL for a single node class.
    /// </summary>
    public static string BuildNodeObjectInfoEndpoint(string nodeClass)
    {
        return "/api/object_info/" + Uri.EscapeDataString(nodeClass ?? string.Empty);
    }

    /// <summary>
    /// Extracts the available upscaler model names from ComfyUI object info JSON.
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
            return ParseUpscalerModelNames(document.RootElement);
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
    /// Extracts the available upscaler model names from a parsed ComfyUI object info JSON element.
    /// </summary>
    public static IReadOnlyList<string> ParseUpscalerModelNames(JsonElement root)
    {
        return ParseNodeInputOptions(root, "UpscaleModelLoader", "model_name");
    }

    /// <summary>
    /// Extracts option strings for a node's required input from a ComfyUI object info payload,
    /// supporting V3 <c>COMBO</c>, classic nested array, and direct string array schemas.
    /// </summary>
    public static IReadOnlyList<string> ParseNodeInputOptions(JsonElement root, string nodeName, string inputName)
    {
        if (root.ValueKind != JsonValueKind.Object ||
            !root.TryGetProperty(nodeName, out var node) ||
            node.ValueKind != JsonValueKind.Object ||
            !node.TryGetProperty("input", out var input) ||
            input.ValueKind != JsonValueKind.Object ||
            !input.TryGetProperty("required", out var required) ||
            required.ValueKind != JsonValueKind.Object ||
            !required.TryGetProperty(inputName, out var inputSpec) ||
            inputSpec.ValueKind != JsonValueKind.Array)
        {
            return Array.Empty<string>();
        }

        var arrayLength = inputSpec.GetArrayLength();
        if (arrayLength == 0)
        {
            return Array.Empty<string>();
        }

        var names = new List<string>();
        var seenNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        var firstElement = inputSpec[0];

        // 1. V3 COMBO schema: ["COMBO", { "options": [...] }]
        if (firstElement.ValueKind == JsonValueKind.String &&
            string.Equals(firstElement.GetString(), "COMBO", StringComparison.OrdinalIgnoreCase))
        {
            if (arrayLength >= 2 &&
                inputSpec[1].ValueKind == JsonValueKind.Object &&
                inputSpec[1].TryGetProperty("options", out var options) &&
                options.ValueKind == JsonValueKind.Array)
            {
                addNames(options, names, seenNames);
            }

            return names;
        }

        // 2. Classic nested array schema: [["opt1", "opt2"], { ... }]
        if (firstElement.ValueKind == JsonValueKind.Array)
        {
            addNames(firstElement, names, seenNames);
            return names;
        }

        // 3. Direct string array schema: ["opt1", "opt2"]
        if (inputSpec.EnumerateArray().All(value => value.ValueKind == JsonValueKind.String))
        {
            addNames(inputSpec, names, seenNames);
        }

        return names;
    }

    /// <summary>
    /// Extracts all resource lists required by Mogri from a single ComfyUI <c>/api/object_info</c> JSON element.
    /// </summary>
    public static ComfyUiObjectInfoResources ParseObjectInfo(JsonElement root)
    {
        return new ComfyUiObjectInfoResources(
            CheckpointModels: ParseNodeInputOptions(root, "CheckpointLoaderSimple", "ckpt_name"),
            DiffusionModels: ParseNodeInputOptions(root, "UNETLoader", "unet_name"),
            Samplers: ParseNodeInputOptions(root, "KSampler", "sampler_name"),
            Schedulers: ParseNodeInputOptions(root, "KSampler", "scheduler"),
            Vaes: ParseNodeInputOptions(root, "VAELoader", "vae_name"),
            TextEncoders: ParseNodeInputOptions(root, "CLIPLoader", "clip_name"),
            UpscalerModels: ParseUpscalerModelNames(root),
            LoraNames: ParseNodeInputOptions(root, "LoraLoader", "lora_name"));
    }

    /// <summary>
    /// Attempts to read a <c>message</c> string from a ComfyUI JSON error response.
    /// </summary>
    public static string? TryExtractErrorMessage(string? jsonContent)
    {
        return tryExtractStringProperty(jsonContent, "message");
    }

    /// <summary>
    /// Attempts to read the uploaded filename from a ComfyUI <c>/api/upload/image</c> JSON response.
    /// </summary>
    public static string? TryExtractUploadedImageName(string? jsonContent)
    {
        return tryExtractStringProperty(jsonContent, "name");
    }

    private static string? tryExtractStringProperty(string? jsonContent, string propertyName)
    {
        if (string.IsNullOrWhiteSpace(jsonContent))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(jsonContent);
            if (document.RootElement.ValueKind != JsonValueKind.Object ||
                !document.RootElement.TryGetProperty(propertyName, out var property))
            {
                return null;
            }

            return property.ValueKind switch
            {
                JsonValueKind.String => property.GetString(),
                JsonValueKind.Null or JsonValueKind.Undefined => null,
                _ => property.GetRawText()
            };
        }
        catch (JsonException)
        {
            return null;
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
    /// Builds the ComfyUI metadata endpoint URL for the specified model folder and filename.
    /// </summary>
    public static string BuildModelMetadataEndpoint(string folderName, string modelName)
    {
        return "/api/view_metadata/" + Uri.EscapeDataString(folderName ?? string.Empty) +
               "?filename=" + Uri.EscapeDataString(modelName ?? string.Empty);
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

    /// <summary>
    /// Attempts to parse a <see cref="ModelType"/> from ComfyUI model metadata JSON, falling back to filename/path hints.
    /// Returns <see langword="false"/> when <paramref name="metadataJson"/> is blank, malformed, or not a JSON object.
    /// </summary>
    public static bool TryParseModelType(string? metadataJson, string modelName, out ModelType? modelType)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
        {
            modelType = ModelTypeHelper.TryInferFromModelIdentity(modelName, modelName, out var fallback)
                ? fallback
                : null;
            return false;
        }

        try
        {
            using var document = JsonDocument.Parse(metadataJson);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                modelType = ModelTypeHelper.TryInferFromModelIdentity(modelName, modelName, out var fallback)
                    ? fallback
                    : null;
                return false;
            }

            if (ModelTypeHelper.TryDetectFromMetadataElement(document.RootElement, out var detected, modelName, modelName))
            {
                modelType = detected;
                return true;
            }

            modelType = ModelTypeHelper.TryInferFromModelIdentity(modelName, modelName, out var inferred)
                ? inferred
                : null;
            return true;
        }
        catch (Exception ex) when (ex is JsonException or InvalidOperationException)
        {
            modelType = ModelTypeHelper.TryInferFromModelIdentity(modelName, modelName, out var fallback)
                ? fallback
                : null;
            return false;
        }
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
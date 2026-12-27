using System.Globalization;
using System.Text.Json;

namespace Mogri.Helpers;

/// <summary>
/// Parses dynamic JSON payloads returned by SD Forge Neo endpoints using <see cref="JsonDocument"/>.
/// </summary>
public static class SdForgeResponseHelper
{
    /// <summary>
    /// Extracts generation seeds from a Forge <c>info</c> JSON string or raw numeric seed fallback.
    /// </summary>
    public static List<long>? ParseSeedsFromInfo(string? info)
    {
        if (string.IsNullOrWhiteSpace(info))
        {
            return null;
        }

        try
        {
            using var document = JsonDocument.Parse(info);
            var root = document.RootElement;
            if (root.ValueKind == JsonValueKind.Object)
            {
                if (root.TryGetProperty("all_seeds", out var allSeedsElement) &&
                    allSeedsElement.ValueKind == JsonValueKind.Array)
                {
                    var seeds = new List<long>();
                    foreach (var item in allSeedsElement.EnumerateArray())
                    {
                        if (tryReadInt64(item, out var seed))
                        {
                            seeds.Add(seed);
                        }
                    }

                    if (seeds.Count > 0)
                    {
                        return seeds;
                    }
                }

                if (root.TryGetProperty("seed", out var seedElement) &&
                    tryReadInt64(seedElement, out var singleSeed))
                {
                    return [singleSeed];
                }
            }
        }
        catch (JsonException)
        {
            // Fall through to plain numeric seed parsing.
        }

        if (long.TryParse(info, NumberStyles.Integer, CultureInfo.InvariantCulture, out var parsedSeed))
        {
            return [parsedSeed];
        }

        return null;
    }

    /// <summary>
    /// Parses the <c>/sdapi/v1/sd-modules</c> JSON array stream into VAE and text encoder lists.
    /// </summary>
    public static async Task<(List<string> Vaes, List<string> TextEncoders)> ParseModulesAsync(
        Stream jsonStream,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(jsonStream);

        try
        {
            using var document = await JsonDocument.ParseAsync(jsonStream, cancellationToken: cancellationToken);
            return ParseModules(document.RootElement);
        }
        catch (JsonException)
        {
            return ([], []);
        }
    }

    /// <summary>
    /// Parses the <c>/sdapi/v1/sd-modules</c> JSON array element into VAE and text encoder lists.
    /// </summary>
    public static (List<string> Vaes, List<string> TextEncoders) ParseModules(JsonElement root)
    {
        var vaes = new List<string>();
        var textEncoders = new List<string>();

        if (root.ValueKind != JsonValueKind.Array)
        {
            return (vaes, textEncoders);
        }

        foreach (var module in root.EnumerateArray())
        {
            if (module.ValueKind != JsonValueKind.Object)
            {
                continue;
            }

            var modelName = module.TryGetProperty("model_name", out var modelNameElement) &&
                modelNameElement.ValueKind == JsonValueKind.String
                    ? modelNameElement.GetString()
                    : null;
            var filename = module.TryGetProperty("filename", out var filenameElement) &&
                filenameElement.ValueKind == JsonValueKind.String
                    ? filenameElement.GetString()
                    : null;

            if (string.IsNullOrEmpty(modelName) || string.IsNullOrEmpty(filename))
            {
                continue;
            }

            if (filename.Contains("\\VAE\\", StringComparison.OrdinalIgnoreCase) ||
                filename.Contains("/VAE/", StringComparison.OrdinalIgnoreCase))
            {
                vaes.Add(modelName);
            }
            else
            {
                textEncoders.Add(modelName);
            }
        }

        return (vaes, textEncoders);
    }

    private static bool tryReadInt64(JsonElement element, out long value)
    {
        if (element.ValueKind == JsonValueKind.Number && element.TryGetInt64(out value))
        {
            return true;
        }

        if (element.ValueKind == JsonValueKind.String &&
            long.TryParse(element.GetString(), NumberStyles.Integer, CultureInfo.InvariantCulture, out value))
        {
            return true;
        }

        value = 0;
        return false;
    }
}

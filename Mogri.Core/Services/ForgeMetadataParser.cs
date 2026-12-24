using System.Globalization;
using System.Text;
using System.Text.RegularExpressions;
using Mogri.Models;
using Mogri.Interfaces.ViewModels;
using Mogri.ViewModels;
using Mogri.Enums;

namespace Mogri.Services;

/// <summary>
/// Specialized parser for extracting generation metadata (prompts, seeds, steps) 
/// from the raw PNG text chunks created by Automatic1111/Forge WebUI.
/// </summary>
public static class ForgeMetadataParser
{
    private const string NegativePromptPrefix = "Negative prompt:";
    private const string StepsPrefix = "Steps:";

    private static class PngInfoProperties
    {
        public const string Steps = "steps";
        public const string Sampler = "sampler";
        public const string CfgScale = "cfg scale";
        public const string Seed = "seed";
        public const string Size = "size";
        public const string ModelHash = "model hash";
        public const string Model = "model";
        public const string LoraHashes = "lora hashes";
        public const string DenoisingStrength = "denoising strength";
        public const string Eta = "eta";
        public const string Version = "version";
        public const string HiresUpscaler = "hires upscaler";
        public const string HiresUpscale = "hires upscale";
        public const string HiresSteps = "hires steps";
        public const string Scheduler = "scheduler";
        public const string ScheduleType = "schedule type";
        public const string DistilledCfgScale = "distilled cfg scale";
        public const string DistilledCfgScaleKey = "distilled_cfg_scale";
        public const string Shift = "shift";
    }

    private static readonly Regex _loraRegex = new Regex("<lora:([^:]*):([^>]*)>", RegexOptions.Compiled);

    public static PromptSettings? Parse(string info)
    {
        if (string.IsNullOrEmpty(info))
        {
            return new PromptSettings();
        }

        var normalized = info.Replace("\r\n", "\n").Replace('\r', '\n');
        var lines = normalized.Split('\n').ToList();

        while (lines.Count > 0 && string.IsNullOrWhiteSpace(lines[^1]))
        {
            lines.RemoveAt(lines.Count - 1);
        }

        if (lines.Count <= 1)
        {
            return null;
        }

        var paramsLineIndex = lines.Count - 1;
        for (var i = lines.Count - 1; i >= 1; i--)
        {
            if (lines[i].TrimStart().StartsWith(StepsPrefix, StringComparison.OrdinalIgnoreCase))
            {
                paramsLineIndex = i;
                break;
            }
        }

        var negativePromptIndex = -1;
        for (var i = 0; i < paramsLineIndex; i++)
        {
            if (lines[i].TrimStart().StartsWith(NegativePromptPrefix, StringComparison.OrdinalIgnoreCase))
            {
                negativePromptIndex = i;
                break;
            }
        }

        string prompt;
        string negativePrompt;
        if (negativePromptIndex >= 0)
        {
            prompt = string.Join("\n", lines.Take(negativePromptIndex));
            var firstNegativeLine = lines[negativePromptIndex].TrimStart()[NegativePromptPrefix.Length..].TrimStart();
            if (negativePromptIndex + 1 < paramsLineIndex)
            {
                var remainingNegativeLines = lines.Skip(negativePromptIndex + 1).Take(paramsLineIndex - negativePromptIndex - 1);
                negativePrompt = string.Join("\n", new[] { firstNegativeLine }.Concat(remainingNegativeLines));
            }
            else
            {
                negativePrompt = firstNegativeLine;
            }
        }
        else
        {
            prompt = string.Join("\n", lines.Take(paramsLineIndex));
            negativePrompt = string.Empty;
        }

        var properties = new Dictionary<string, string>(StringComparer.OrdinalIgnoreCase);

        foreach (var item in splitParameters(lines[paramsLineIndex]))
        {
            var trimmed = item.Trim();
            var separatorIndex = trimmed.IndexOf(':');

            if (separatorIndex > 0)
            {
                var key = trimmed[..separatorIndex].Trim();
                var value = unquoteValue(trimmed[(separatorIndex + 1)..].Trim());
                properties.TryAdd(key, value);
            }
        }

        var loraMatches = _loraRegex.Matches(prompt);
        var loras = new List<ILoraViewModel>();

        foreach (Match match in loraMatches)
        {
            var name = match.Groups[1].Value;

            if (loras.Any(l => l.Name == name))
            {
                continue;
            }

            if (float.TryParse(match.Groups[2].Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var strength))
            {
                var lora = new LoraViewModel
                {
                    Name = name,
                    Strength = strength,
                };

                loras.Add(lora);
            }

            prompt = prompt.Replace(match.Groups[0].Value, string.Empty);
        }

        var settings = new PromptSettings
        {
            Prompt = prompt,
            NegativePrompt = negativePrompt,
            Loras = loras
        };

        foreach (var property in properties)
        {
            try
            {
                switch (property.Key.ToLowerInvariant())
                {
                    case PngInfoProperties.Steps:
                        if (int.TryParse(property.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var steps)) settings.Steps = steps;
                        break;
                    case PngInfoProperties.Sampler:
                        settings.Sampler = property.Value;
                        break;
                    case PngInfoProperties.CfgScale:
                        if (double.TryParse(property.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var cfg)) settings.GuidanceScale = cfg;
                        break;
                    case PngInfoProperties.Seed:
                        if (long.TryParse(property.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var seed)) settings.Seed = seed;
                        break;
                    case PngInfoProperties.Size:
                        var size = property.Value.Split(['x', 'X'], StringSplitOptions.TrimEntries);

                        if (size.Length != 2)
                        {
                            break;
                        }

                        if (double.TryParse(size[0], NumberStyles.Float, CultureInfo.InvariantCulture, out var width)) settings.Width = width;
                        if (double.TryParse(size[1], NumberStyles.Float, CultureInfo.InvariantCulture, out var height)) settings.Height = height;
                        break;
                    case PngInfoProperties.DenoisingStrength:
                        if (double.TryParse(property.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var denoise)) settings.DenoisingStrength = denoise;
                        break;
                    case PngInfoProperties.HiresUpscaler:
                        settings.Upscaler = property.Value;
                        settings.EnableUpscaling = !string.IsNullOrEmpty(property.Value);
                        break;
                    case PngInfoProperties.HiresUpscale:
                        if (int.TryParse(property.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var upscale)) settings.UpscaleLevel = upscale;
                        break;
                    case PngInfoProperties.HiresSteps:
                        if (int.TryParse(property.Value, NumberStyles.Integer, CultureInfo.InvariantCulture, out var hrSteps)) settings.UpscaleSteps = hrSteps;
                        break;
                    case PngInfoProperties.Scheduler:
                    case PngInfoProperties.ScheduleType:
                        settings.Scheduler = property.Value.ToLowerInvariant();
                        break;
                    case PngInfoProperties.DistilledCfgScale:
                    case PngInfoProperties.DistilledCfgScaleKey:
                    case PngInfoProperties.Shift:
                        if (double.TryParse(property.Value, NumberStyles.Float, CultureInfo.InvariantCulture, out var distCfg)) settings.DistilledCfgScale = distCfg;
                        break;
                    case PngInfoProperties.Model:
                        if (!string.IsNullOrWhiteSpace(property.Value))
                        {
                            if (settings.Model == null)
                            {
                                settings.Model = new ModelViewModel
                                {
                                    DisplayName = string.Empty,
                                    Key = string.Empty,
                                };
                            }

                            settings.Model.DisplayName = property.Value;

                            // Preserve a usable key even when hash is missing.
                            if (string.IsNullOrWhiteSpace(settings.Model.Key))
                            {
                                settings.Model.Key = property.Value;
                            }
                        }
                        break;
                    case PngInfoProperties.ModelHash:
                        if (!string.IsNullOrWhiteSpace(property.Value))
                        {
                            if (settings.Model == null)
                            {
                                settings.Model = new ModelViewModel
                                {
                                    DisplayName = string.Empty,
                                    Key = string.Empty,
                                };
                            }

                            settings.Model.Key = property.Value;
                        }
                        break;
                    default:
                        break;
                }
            }
            catch
            {
                // Skip to the next property
            }
        }

        return settings;
    }

    private static List<string> splitParameters(string paramsLine)
    {
        var segments = new List<string>();
        var current = new StringBuilder();
        var inQuotes = false;
        var isEscaped = false;

        foreach (var ch in paramsLine)
        {
            if (isEscaped)
            {
                current.Append(ch);
                isEscaped = false;
                continue;
            }

            if (inQuotes && ch == '\\')
            {
                current.Append(ch);
                isEscaped = true;
                continue;
            }

            if (ch == '"')
            {
                inQuotes = !inQuotes;
                current.Append(ch);
                continue;
            }

            if (ch == ',' && !inQuotes)
            {
                segments.Add(current.ToString());
                current.Clear();
                continue;
            }

            current.Append(ch);
        }

        segments.Add(current.ToString());
        return segments;
    }

    private static string unquoteValue(string value)
    {
        if (value.Length < 2 || value[0] != '"' || value[^1] != '"')
        {
            return value;
        }

        var inner = value[1..^1];
        if (!inner.Contains('\\'))
        {
            return inner;
        }

        var builder = new StringBuilder(inner.Length);
        for (var i = 0; i < inner.Length; i++)
        {
            if (inner[i] == '\\' && i + 1 < inner.Length && inner[i + 1] is '"' or '\\')
            {
                builder.Append(inner[i + 1]);
                i++;
                continue;
            }

            builder.Append(inner[i]);
        }

        return builder.ToString();
    }
}

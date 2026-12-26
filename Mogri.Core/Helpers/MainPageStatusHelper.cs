using System.Globalization;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Formats concise labels for active-settings status chips on the main generation screen.
/// </summary>
public static class MainPageStatusHelper
{
    private static readonly string[] ModelFileExtensions =
    [
        ".safetensors",
        ".ckpt",
        ".pt",
        ".pth",
        ".gguf",
        ".bin"
    ];

    public static string FormatModelChipName(string? displayName, string? key)
    {
        var name = ModelIdentityHelper.GetDisplayName(displayName, key).Trim();
        if (string.IsNullOrEmpty(name))
        {
            return string.Empty;
        }

        var lastSlash = name.LastIndexOfAny(['/', '\\']);
        if (lastSlash >= 0 && lastSlash < name.Length - 1)
        {
            name = name[(lastSlash + 1)..].Trim();
        }

        foreach (var extension in ModelFileExtensions)
        {
            if (name.Length > extension.Length && name.EndsWith(extension, StringComparison.OrdinalIgnoreCase))
            {
                name = name[..^extension.Length].Trim();
                break;
            }
        }

        return name;
    }

    public static string FormatSizeChip(double width, double height)
    {
        if (width <= 0 || height <= 0 || !double.IsFinite(width) || !double.IsFinite(height))
        {
            return string.Empty;
        }

        return string.Create(CultureInfo.InvariantCulture, $"{Math.Round(width):0}×{Math.Round(height):0}");
    }

    public static string FormatSourceChip(bool hasInitImage, bool hasMaskImage)
    {
        return (hasInitImage, hasMaskImage) switch
        {
            (true, true) => "Source + Mask",
            (true, false) => "Source",
            (false, true) => "Mask",
            _ => string.Empty
        };
    }

    public static string FormatStylesChip(int count)
    {
        return count switch
        {
            <= 0 => string.Empty,
            1 => "1 Style",
            _ => $"{count} Styles"
        };
    }

    public static string FormatLorasChip(int count)
    {
        return count switch
        {
            <= 0 => string.Empty,
            1 => "1 LoRA",
            _ => $"{count} LoRAs"
        };
    }

    public static string FormatSeedChip(long seed)
    {
        return seed < 0 ? string.Empty : $"Seed: {seed}";
    }

    public static string FormatUpscaleChip(bool enabled, BackendCapabilities? capabilities, int upscaleLevel)
    {
        if (!enabled || capabilities?.SupportsUpscaling != true)
        {
            return string.Empty;
        }

        if (capabilities.SupportsConfigurableUpscaleScale && upscaleLevel > 0)
        {
            return $"Upscale {upscaleLevel}×";
        }

        return "Upscale";
    }
}

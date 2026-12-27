using System.Globalization;

namespace Mogri.Helpers;

/// <summary>
/// Provides snapping, clamping, formatting, and parsing helpers for LoRA strength controls.
/// </summary>
public static class LoraStrengthHelper
{
    public const double SliderMinimum = 0.0;
    public const double SliderMaximum = 2.0;
    public const double SliderStep = 0.05;

    /// <summary>
    /// Snaps a slider value to the nearest <see cref="SliderStep"/> increment clamped within the slider range.
    /// </summary>
    public static double SnapToSliderStep(double value)
    {
        if (!double.IsFinite(value))
        {
            return SliderMinimum;
        }

        var snapped = Math.Clamp(
            Math.Round(value / SliderStep, MidpointRounding.AwayFromZero) * SliderStep,
            SliderMinimum,
            SliderMaximum);

        return Math.Abs(snapped) < 1e-9 ? 0.0 : snapped;
    }

    /// <summary>
    /// Clamps an arbitrary LoRA strength to the slider's visual bounds.
    /// </summary>
    public static double ClampToSliderRange(double strength)
    {
        if (!double.IsFinite(strength))
        {
            return SliderMinimum;
        }

        return Math.Clamp(strength, SliderMinimum, SliderMaximum);
    }

    /// <summary>
    /// Formats a LoRA strength value concisely using invariant culture (normalizing <c>-0.0</c> to <c>0.0</c>).
    /// </summary>
    public static string FormatStrength(double strength)
    {
        var normalized = Math.Abs(strength) < 1e-9 ? 0.0 : strength;
        return normalized.ToString("0.0###", CultureInfo.InvariantCulture);
    }

    /// <summary>
    /// Attempts to parse a finite numeric LoRA strength from user-entered text.
    /// </summary>
    public static bool TryParseStrength(string? text, out double value)
    {
        value = 0.0;

        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        var parsed = double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out value) ||
            double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out value);

        if (!parsed || !double.IsFinite(value))
        {
            value = 0.0;
            return false;
        }

        if (Math.Abs(value) < 1e-9)
        {
            value = 0.0;
        }

        return true;
    }
}

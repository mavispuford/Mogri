using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Represents a selectable canvas send mode with explanatory copy and an optional preview image slot.
/// </summary>
public sealed class CanvasSendModeOption
{
    public CanvasUseMode Mode { get; init; }

    public string Title { get; init; } = string.Empty;

    public string Description { get; init; } = string.Empty;

    public string PayloadSummary { get; init; } = string.Empty;

    public string IconGlyph { get; init; } = string.Empty;

    public string? PreviewImage { get; init; }

    public bool HasPreviewImage => !string.IsNullOrWhiteSpace(PreviewImage);

    public bool IsDefault { get; init; }
}

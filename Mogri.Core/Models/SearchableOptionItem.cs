namespace Mogri.Models;

/// <summary>
/// Represents a selectable item displayed in a searchable option picker popup.
/// </summary>
public sealed record SearchableOptionItem(
    string Key,
    string Title,
    string? Subtitle = null,
    string? SearchText = null,
    bool IsSelected = false)
{
    /// <summary>
    /// Gets whether this option has a secondary subtitle line (such as a folder prefix).
    /// </summary>
    public bool HasSubtitle => !string.IsNullOrWhiteSpace(Subtitle);

    /// <summary>
    /// Gets the combined text matched against user search queries.
    /// </summary>
    public string EffectiveSearchText => string.IsNullOrWhiteSpace(SearchText)
        ? (HasSubtitle ? $"{Subtitle} {Title}" : Title)
        : SearchText;
}

using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Represents a selectable <see cref="Enums.ModelType"/> with its user-facing display label.
/// </summary>
public sealed record ModelTypeOption(ModelType Value, string DisplayName)
{
    public override string ToString() => DisplayName;
}

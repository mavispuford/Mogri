using System;
using System.Diagnostics.CodeAnalysis;
using LiteDB;

namespace Mogri.Models;

/// <summary>
/// Represents a locally persisted generation history item in LiteDB.
/// </summary>
[DynamicallyAccessedMembers(DynamicallyAccessedMemberTypes.PublicConstructors | DynamicallyAccessedMemberTypes.PublicProperties)]
public class HistoryEntity
{
    public ObjectId Id { get; set; } = null!;
    public required string ImageFileName { get; set; }
    public required string ThumbnailFileName { get; set; }
    public string? UserPrompt { get; set; }
    public string? NegativePrompt { get; set; }
    public DateTime CreatedAt { get; set; }
    public bool IsHidden { get; set; } = false;
}

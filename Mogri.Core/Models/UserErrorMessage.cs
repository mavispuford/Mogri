namespace Mogri.Models;

/// <summary>
/// Represents a plain-language error message suitable for display to users,
/// with optional technical details for troubleshooting.
/// </summary>
public sealed record UserErrorMessage(string Title, string Message, string? TechnicalDetails = null);

namespace Mogri.Interfaces.Services;

/// <summary>
/// Adapter around platform clipboard operations.
/// </summary>
public interface IClipboardService
{
    /// <summary>
    /// Copies the specified text to the system clipboard.
    /// </summary>
    Task SetTextAsync(string? text);
}

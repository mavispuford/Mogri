using Microsoft.Maui.ApplicationModel.DataTransfer;
using Mogri.Interfaces.Services;

namespace Mogri.Services;

/// <summary>
/// Adapter around MAUI <see cref="Clipboard"/> APIs.
/// </summary>
public class ClipboardService : IClipboardService
{
    public Task SetTextAsync(string? text)
    {
        return Clipboard.Default.SetTextAsync(text);
    }
}

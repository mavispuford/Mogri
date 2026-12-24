using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Convenience extensions for presenting plain-language errors with optional technical details via <see cref="IPopupService"/>.
/// </summary>
public static class PopupServiceErrorExtensions
{
    /// <summary>
    /// Displays a user-friendly error alert and offers a "Details" action when technical details are available.
    /// </summary>
    public static async Task DisplayErrorAsync(this IPopupService popupService, UserErrorMessage error)
    {
        ArgumentNullException.ThrowIfNull(popupService);
        ArgumentNullException.ThrowIfNull(error);

        if (string.IsNullOrWhiteSpace(error.TechnicalDetails) ||
            string.Equals(error.TechnicalDetails, error.Message, StringComparison.Ordinal))
        {
            await popupService.DisplayAlertAsync(error.Title, error.Message, "OK");
            return;
        }

        var showDetails = await popupService.DisplayAlertAsync(error.Title, error.Message, "Details", "OK");
        if (showDetails)
        {
            await popupService.DisplayAlertAsync("Error Details", error.TechnicalDetails, "OK");
        }
    }

    /// <summary>
    /// Maps an exception to a <see cref="UserErrorMessage"/> and displays it via <see cref="IPopupService"/>.
    /// </summary>
    public static Task DisplayErrorAsync(
        this IPopupService popupService,
        Exception exception,
        string? fallbackMessage = null,
        string fallbackTitle = "Error")
    {
        var error = UserErrorMessageHelper.FromException(exception, fallbackMessage, fallbackTitle);
        return popupService.DisplayErrorAsync(error);
    }
}

using CommunityToolkit.Maui.Alerts;
using CommunityToolkit.Maui.Core;
using Microsoft.Maui.Dispatching;
using Microsoft.Maui.Graphics;
using Mogri.Interfaces.Services;
using System.Diagnostics;

namespace Mogri.Services;

/// <summary>
/// Adapter around CommunityToolkit toast and snackbar notifications.
/// </summary>
public class ToastService : IToastService
{
    public Task ShowAsync(string message)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);

        var shell = getShell();

        return shell.Dispatcher.DispatchAsync(() => Toast.Make(message).Show());
    }

    public Task ShowActionAsync(string message, string actionText, Func<Task> action, TimeSpan? duration = null)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(message);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionText);
        ArgumentNullException.ThrowIfNull(action);

        var shell = getShell();
        var options = new SnackbarOptions
        {
            BackgroundColor = Color.FromArgb("#FF161D20"),
            TextColor = Colors.White,
            ActionButtonTextColor = Color.FromArgb("#FFE07A5F"),
            CornerRadius = new CornerRadius(12)
        };

        return shell.Dispatcher.DispatchAsync(() =>
        {
            var invoked = 0;
            var snackbar = Snackbar.Make(
                message,
                () =>
                {
                    if (Interlocked.Exchange(ref invoked, 1) == 0)
                    {
                        _ = executeActionSafelyAsync(action);
                    }
                },
                actionText,
                duration ?? TimeSpan.FromSeconds(6),
                options);

            return snackbar.Show();
        });
    }

    private static async Task executeActionSafelyAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Snackbar action failed: {ex}");
        }
    }

    private static Shell getShell()
    {
        return Shell.Current ?? throw new InvalidOperationException("Shell is not available.");
    }
}
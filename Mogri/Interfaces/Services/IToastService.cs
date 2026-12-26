namespace Mogri.Interfaces.Services;

/// <summary>
/// Wraps lightweight toast notifications.
/// </summary>
public interface IToastService
{
    Task ShowAsync(string message);

    Task ShowActionAsync(string message, string actionText, Func<Task> action, TimeSpan? duration = null);
}
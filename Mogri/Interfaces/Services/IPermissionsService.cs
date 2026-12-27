using Microsoft.Maui.ApplicationModel;

namespace Mogri.Interfaces.Services;

/// <summary>
/// Adapter around platform runtime permission checks and requests.
/// </summary>
public interface IPermissionsService
{
    /// <summary>
    /// Gets whether the current platform/OS version requires an explicit notification permission request.
    /// </summary>
    bool RequiresNotificationPermission { get; }

    /// <summary>
    /// Checks the current status of the post-notifications permission.
    /// </summary>
    Task<PermissionStatus> CheckPostNotificationsStatusAsync();

    /// <summary>
    /// Requests the post-notifications permission from the user.
    /// </summary>
    Task<PermissionStatus> RequestPostNotificationsAsync();
}

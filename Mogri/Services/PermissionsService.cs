using Microsoft.Maui.ApplicationModel;
using Mogri.Interfaces.Services;

namespace Mogri.Services;

/// <summary>
/// Adapter around MAUI <see cref="Permissions"/> APIs.
/// </summary>
public class PermissionsService : IPermissionsService
{
    public bool RequiresNotificationPermission =>
#if ANDROID
        OperatingSystem.IsAndroidVersionAtLeast(33);
#else
        false;
#endif

    public Task<PermissionStatus> CheckPostNotificationsStatusAsync()
    {
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return Permissions.CheckStatusAsync<Permissions.PostNotifications>();
        }
#endif
        return Task.FromResult(PermissionStatus.Granted);
    }

    public Task<PermissionStatus> RequestPostNotificationsAsync()
    {
#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            return Permissions.RequestAsync<Permissions.PostNotifications>();
        }
#endif
        return Task.FromResult(PermissionStatus.Granted);
    }
}

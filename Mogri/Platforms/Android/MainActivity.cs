using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.Content.Res;
using Android.OS;
using Mogri.Platforms.Android;

namespace Mogri;

[Activity(Theme = "@style/Maui.SplashTheme",
    MainLauncher = true,
    LaunchMode = LaunchMode.SingleTask,
    ConfigurationChanges = ConfigChanges.ScreenSize | ConfigChanges.Orientation | ConfigChanges.UiMode | ConfigChanges.ScreenLayout | ConfigChanges.SmallestScreenSize | ConfigChanges.Density)]
[IntentFilter(new[] { Intent.ActionSend }, Categories = new[] { Intent.CategoryDefault }, DataMimeType = "image/*")]
public class MainActivity : MauiAppCompatActivity
{
    private PopupBackButtonHandler? _popupBackButtonHandler;

    public override void OnConfigurationChanged(Configuration newConfig)
    {
        try
        {
            base.OnConfigurationChanged(newConfig);
        }
        catch
        {
            // Dark/light theme changes can throw exceptions when modal popups are active
        }
    }

    protected override void OnDestroy()
    {
        try
        {
            if (_popupBackButtonHandler != null)
            {
                SupportFragmentManager.UnregisterFragmentLifecycleCallbacks(_popupBackButtonHandler);
                _popupBackButtonHandler.Dispose();
                _popupBackButtonHandler = null;
            }

            base.OnDestroy();
        }
        catch
        {
            // Ignored
        }
    }

    protected override void OnCreate(Bundle? savedInstanceState)
    {
        base.OnCreate(savedInstanceState);

        _popupBackButtonHandler = new PopupBackButtonHandler();
        SupportFragmentManager.RegisterFragmentLifecycleCallbacks(_popupBackButtonHandler, recursive: false);

        var intent = Intent;

        checkForSharedImageIntent(intent);
    }

    protected override void OnResume()
    {
        base.OnResume();

        // Dismiss the generation-complete notification when the user returns to the app,
        // whether via multitasking or by tapping the notification itself.
        // Uses a static method so it works even after the service has been destroyed.
        Mogri.Platforms.Android.Services.AndroidGenerationForegroundService.DismissCompletionNotification(this);
    }

    protected override void OnNewIntent(Intent? intent)
    {
        checkForSharedImageIntent(intent);

        base.OnNewIntent(intent);
    }

    private async void checkForSharedImageIntent(Intent? intent)
    {
        if (intent?.Action == null ||
            intent.Action != Intent.ActionSend)
        {
            return;
        }

        if (intent.Extras?.Get(Intent.ExtraStream) is Android.Net.Uri uri)
        {
            try
            {
                // Because this method is an async void, run this in a Task.Run for safer exception handling
                await Task.Run(async () =>
                {
                    var parameters = new Dictionary<string, object>
                    {
                        { NavigationParams.AppShareFileUri, uri.ToString() ?? string.Empty },
                        { NavigationParams.AppShareContentType, intent.Type ?? string.Empty }
                    };

                    // Outputting some things from the console because the app crashes when sharing files while the 
                    // debugger is attached. See: https://github.com/dotnet/maui/issues/10384
                    Console.WriteLine("ACTION_SEND Intent received. Navigating with these parameters:");
                    foreach (var param in parameters)
                    {
                        Console.WriteLine($"{param.Key}\t\t : {param.Value}");
                    }

                    var dispatcher = Dispatcher.GetForCurrentThread() ??
                        Microsoft.Maui.Controls.Application.Current?.Windows.FirstOrDefault()?.Page?.Dispatcher;

                    if (dispatcher != null)
                    {
                        await dispatcher.DispatchAsync(async () =>
                        {
                            await Shell.Current.GoToAsync("///MainPageTab", parameters);
                        });
                    }
                });
            }
            catch
            {
                // Do nothing.
            }
        }
    }
}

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
    private CancellationTokenSource? _shareIntentCts;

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
            _shareIntentCts?.Cancel();
            _shareIntentCts?.Dispose();
            _shareIntentCts = null;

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

        if (savedInstanceState == null)
        {
            checkForSharedImageIntent(Intent);
        }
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
        base.OnNewIntent(intent);

        Intent = intent;
        checkForSharedImageIntent(intent);
    }

    private void checkForSharedImageIntent(Intent? intent)
    {
        if (intent?.Action != Intent.ActionSend)
        {
            return;
        }

        var uri = extractSharedImageUri(intent);
        var uriString = uri?.ToString();
        if (string.IsNullOrEmpty(uriString))
        {
            return;
        }

        var contentType = intent.Type ?? string.Empty;

        _shareIntentCts?.Cancel();
        _shareIntentCts?.Dispose();
        _shareIntentCts = new CancellationTokenSource();

        _ = navigateToSharedImageAsync(uriString, contentType, _shareIntentCts.Token);
    }

    private static Android.Net.Uri? extractSharedImageUri(Intent intent)
    {
        Android.Net.Uri? uri;
        if (OperatingSystem.IsAndroidVersionAtLeast(33))
        {
            uri = intent.GetParcelableExtra(Intent.ExtraStream, Java.Lang.Class.FromType(typeof(Android.Net.Uri))) as Android.Net.Uri;
        }
        else
        {
#pragma warning disable CA1422
            uri = intent.GetParcelableExtra(Intent.ExtraStream) as Android.Net.Uri;
#pragma warning restore CA1422
        }

        if (uri == null && intent.ClipData is { ItemCount: > 0 } clipData)
        {
            uri = clipData.GetItemAt(0)?.Uri;
        }

        return uri;
    }

    private async Task navigateToSharedImageAsync(string uriString, string contentType, CancellationToken cancellationToken)
    {
        try
        {
            const int maxAttempts = 200;
            const int pollDelayMs = 50;

            var shellReady = false;
            for (var attempt = 0; attempt < maxAttempts; attempt++)
            {
                if (cancellationToken.IsCancellationRequested || IsFinishing || IsDestroyed)
                {
                    return;
                }

                if (Shell.Current is { Handler: not null, Dispatcher: not null, CurrentPage: { Handler: not null, IsLoaded: true } })
                {
                    shellReady = true;
                    break;
                }

                await Task.Delay(pollDelayMs, cancellationToken);
            }

            var shell = Shell.Current;
            var dispatcher = shell?.Dispatcher;
            if (!shellReady || cancellationToken.IsCancellationRequested || IsFinishing || IsDestroyed || shell == null || dispatcher == null)
            {
                return;
            }

            var parameters = new Dictionary<string, object>
            {
                { NavigationParams.AppShareFileUri, uriString },
                { NavigationParams.AppShareContentType, contentType }
            };

            // Outputting some things from the console because the app crashes when sharing files while the
            // debugger is attached. See: https://github.com/dotnet/maui/issues/10384
            Console.WriteLine("ACTION_SEND Intent received. Navigating with these parameters:");
            foreach (var param in parameters)
            {
                Console.WriteLine($"{param.Key}\t\t : {param.Value}");
            }

            await dispatcher.DispatchAsync(async () =>
            {
                if (!cancellationToken.IsCancellationRequested && Shell.Current != null)
                {
                    await Shell.Current.GoToAsync("///MainPageTab", parameters);
                }
            });
        }
        catch (System.OperationCanceledException)
        {
            // Navigation was superseded or activity destroyed.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error handling shared image intent: {ex}");
        }
    }
}

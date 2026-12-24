using Android.App;
using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.App;

namespace Mogri.Platforms.Android.Services
{
    /// <summary>
    /// An Android Foreground Service that displays a persistent notification
    /// while image generation is in progress. This prevents the Android OS
    /// from killing the app process when it is sent to the background.
    /// </summary>
    [Service(ForegroundServiceType = ForegroundService.TypeDataSync)]
    public class AndroidGenerationForegroundService : Service
    {
        public static AndroidGenerationForegroundService? Instance { get; private set; }

        private static readonly object _stateLock = new();
        private static bool _stopRequested;
        private static bool _pendingRemoveNotification = true;
        private static string? _pendingCompletionTitle;
        private static string? _pendingCompletionText;
        private static long _pendingCompletionTimeoutMs;
        private static float _pendingProgress;

        private const string ProgressChannelId = "image_generation_progress";
        private const string CompletionChannelId = "image_generation_completion";
        private const int ProgressNotificationId = 1001;
        private const int CompletionNotificationId = 1002;
        private readonly object _instanceLock = new();
        private bool _isDestroyed;
        private NotificationManager? _notificationManager;
        private NotificationCompat.Builder? _progressNotificationBuilder;
        private NotificationCompat.Builder? _completionNotificationBuilder;

        public static void BeginGenerationSession()
        {
            lock (_stateLock)
            {
                _stopRequested = false;
                _pendingRemoveNotification = true;
                _pendingCompletionTitle = null;
                _pendingCompletionText = null;
                _pendingCompletionTimeoutMs = 0;
                _pendingProgress = 0f;
            }
        }

        public static void RequestUpdateProgress(float progress)
        {
            AndroidGenerationForegroundService? instance;
            lock (_stateLock)
            {
                _pendingProgress = progress;
                instance = Instance;
            }

            instance?.UpdateProgress(progress);
        }

        public static void RequestStop(bool removeNotification = true)
        {
            requestStop(removeNotification, null, null, 0);
        }

        public static void RequestStopWithCompleted(int imageCount)
        {
            requestStop(
                false,
                "Generation Complete",
                $"{imageCount} image{(imageCount == 1 ? "" : "s")} generated",
                0);
        }

        public static void RequestStopWithFailed(string message)
        {
            requestStop(
                false,
                "Generation Failed",
                $"Error: {message}",
                10000);
        }

        private static void requestStop(bool removeNotification, string? title, string? text, long timeoutMs)
        {
            AndroidGenerationForegroundService? instance;
            lock (_stateLock)
            {
                _stopRequested = true;
                _pendingRemoveNotification = removeNotification;
                _pendingCompletionTitle = title;
                _pendingCompletionText = text;
                _pendingCompletionTimeoutMs = timeoutMs;
                instance = Instance;
                Instance = null;
            }

            if (instance != null)
            {
                instance.applyCompletionNotification(removeNotification, title, text, timeoutMs);
                instance.StopForegroundService(removeNotification);
            }
        }

        public override void OnCreate()
        {
            base.OnCreate();

            _notificationManager = (NotificationManager?)GetSystemService(NotificationService);
            CreateNotificationChannel();

            var pendingIntent = CreatePendingIntent();

            // Calls are unchained to avoid CS8602; the Android binding setters return nullable Builder
            _progressNotificationBuilder = new NotificationCompat.Builder(this, ProgressChannelId);
            _progressNotificationBuilder.SetSmallIcon(Mogri.Resource.Mipmap.appicon);
            _progressNotificationBuilder.SetContentTitle("Generating Image…");
            _progressNotificationBuilder.SetContentText("0% complete");
            _progressNotificationBuilder.SetProgress(100, 0, true);
            _progressNotificationBuilder.SetContentIntent(pendingIntent);
            _progressNotificationBuilder.SetOngoing(true);
            _progressNotificationBuilder.SetPriority(NotificationCompat.PriorityLow); // Low priority helps prevent sound/vibration for progress
            _progressNotificationBuilder.SetForegroundServiceBehavior(NotificationCompat.ForegroundServiceImmediate);

            // Builder for the completion/failure notification
            _completionNotificationBuilder = new NotificationCompat.Builder(this, CompletionChannelId);
            _completionNotificationBuilder.SetSmallIcon(Mogri.Resource.Mipmap.appicon);
            _completionNotificationBuilder.SetContentIntent(pendingIntent);
            _completionNotificationBuilder.SetOngoing(false);
            _completionNotificationBuilder.SetAutoCancel(true);
            _completionNotificationBuilder.SetPriority(NotificationCompat.PriorityHigh); // High priority allows for sound/vibration
        }

        public override StartCommandResult OnStartCommand(Intent? intent, StartCommandFlags flags, int startId)
        {
            Notification? progressNotification = null;
            lock (_instanceLock)
            {
                if (!_isDestroyed && _progressNotificationBuilder != null)
                {
                    _progressNotificationBuilder.SetContentTitle("Generating Image…");
                    _progressNotificationBuilder.SetContentText("0% complete");
                    _progressNotificationBuilder.SetProgress(100, 0, true);
                    progressNotification = _progressNotificationBuilder.Build();
                }
            }

            if (progressNotification != null)
            {
                var foregroundServiceType = OperatingSystem.IsAndroidVersionAtLeast(29)
                    ? (int)ForegroundService.TypeDataSync
                    : 0;
                ServiceCompat.StartForeground(this, ProgressNotificationId, progressNotification, foregroundServiceType);
            }

            bool shouldStop;
            bool removeNotification;
            string? pendingTitle;
            string? pendingText;
            long pendingTimeoutMs;
            float pendingProgress;

            lock (_stateLock)
            {
                shouldStop = _stopRequested;
                removeNotification = _pendingRemoveNotification;
                pendingTitle = _pendingCompletionTitle;
                pendingText = _pendingCompletionText;
                pendingTimeoutMs = _pendingCompletionTimeoutMs;
                pendingProgress = _pendingProgress;

                if (!shouldStop)
                {
                    Instance = this;
                }
            }

            if (shouldStop)
            {
                applyCompletionNotification(removeNotification, pendingTitle, pendingText, pendingTimeoutMs);
                StopForegroundService(removeNotification);
            }
            else if (pendingProgress > 0f)
            {
                UpdateProgress(pendingProgress);
            }

            return StartCommandResult.NotSticky;
        }

        public override void OnTaskRemoved(Intent? rootIntent)
        {
            base.OnTaskRemoved(rootIntent);

            lock (_stateLock)
            {
                _stopRequested = true;
                _pendingRemoveNotification = true;
                if (ReferenceEquals(Instance, this))
                {
                    Instance = null;
                }
            }

            StopForegroundService();
        }

        public override void OnDestroy()
        {
            lock (_stateLock)
            {
                if (ReferenceEquals(Instance, this))
                {
                    Instance = null;
                }
            }

            lock (_instanceLock)
            {
                _isDestroyed = true;
                _progressNotificationBuilder?.Dispose();
                _progressNotificationBuilder = null;
                _completionNotificationBuilder?.Dispose();
                _completionNotificationBuilder = null;
            }

            base.OnDestroy();
        }

        public override IBinder? OnBind(Intent? intent)
        {
            return null;
        }

        public void UpdateProgress(float progress)
        {
            lock (_instanceLock)
            {
                if (_isDestroyed || _progressNotificationBuilder == null || _notificationManager == null) return;

                var progressPercent = (int)(progress * 100);

                _progressNotificationBuilder.SetContentText($"{progressPercent}% complete");
                _progressNotificationBuilder.SetProgress(100, progressPercent, false);

                _notificationManager.Notify(ProgressNotificationId, _progressNotificationBuilder.Build());
            }
        }

        public void ShowCompleted(int imageCount)
        {
            lock (_instanceLock)
            {
                if (_isDestroyed || _completionNotificationBuilder == null || _notificationManager == null) return;

                _completionNotificationBuilder.SetContentTitle("Generation Complete");
                _completionNotificationBuilder.SetContentText($"{imageCount} image{(imageCount == 1 ? "" : "s")} generated");
                _completionNotificationBuilder.SetTimeoutAfter(0);
            }
        }

        public static void DismissCompletionNotification(Context context)
        {
            var notificationManager = (NotificationManager?)context.GetSystemService(NotificationService);
            notificationManager?.Cancel(CompletionNotificationId);
        }

        public void ShowFailed(string message)
        {
            lock (_instanceLock)
            {
                if (_isDestroyed || _completionNotificationBuilder == null || _notificationManager == null) return;

                _completionNotificationBuilder.SetContentTitle("Generation Failed");
                _completionNotificationBuilder.SetContentText($"Error: {message}");
                _completionNotificationBuilder.SetTimeoutAfter(10000); // Auto-dismiss after 10 seconds
            }
        }

        private void applyCompletionNotification(bool removeNotification, string? title, string? text, long timeoutMs)
        {
            lock (_instanceLock)
            {
                if (removeNotification || _isDestroyed || _completionNotificationBuilder == null || title == null || text == null)
                {
                    return;
                }

                _completionNotificationBuilder.SetContentTitle(title);
                _completionNotificationBuilder.SetContentText(text);
                _completionNotificationBuilder.SetTimeoutAfter(timeoutMs);
            }
        }

        public void StopForegroundService(bool removeNotification = true)
        {
            // Always remove the foreground state with its tied notification to prevent Android reverting it
            ServiceCompat.StopForeground(this, ServiceCompat.StopForegroundRemove);

            // Re-post the completion notification if requested
            if (!removeNotification)
            {
                lock (_instanceLock)
                {
                    if (!_isDestroyed && _completionNotificationBuilder != null && _notificationManager != null)
                    {
                        _notificationManager.Notify(CompletionNotificationId, _completionNotificationBuilder.Build());
                    }
                }
            }

            StopSelf();
        }

        private void CreateNotificationChannel()
        {
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            {
                using var progressChannel = new NotificationChannel(ProgressChannelId, "Image Generation Progress", NotificationImportance.Low)
                {
                    Description = "Shows silent progress for background image generation"
                };

                using var completionChannel = new NotificationChannel(CompletionChannelId, "Image Generation Alerts", NotificationImportance.High)
                {
                    Description = "Alerts you when an image generation finishes or fails"
                };

                _notificationManager?.CreateNotificationChannel(progressChannel);
                _notificationManager?.CreateNotificationChannel(completionChannel);
            }
        }

        private PendingIntent? CreatePendingIntent()
        {
            using var intent = new Intent(this, typeof(MainActivity));
            intent.AddFlags(ActivityFlags.SingleTop | ActivityFlags.ClearTop);

            var flags = PendingIntentFlags.UpdateCurrent | PendingIntentFlags.Immutable;

            return PendingIntent.GetActivity(this, 0, intent, flags);
        }
    }
}

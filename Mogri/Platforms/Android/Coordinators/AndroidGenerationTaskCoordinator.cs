using Android.Content;
using Android.Content.PM;
using Android.OS;
using AndroidX.Core.Content;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.Logging;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Messages;
using Mogri.Models;
using Mogri.Platforms.Android.Services;
using Application = Android.App.Application;

namespace Mogri.Platforms.Android.Coordinators;

/// <summary>
/// Coordinates Android generation execution with wake locks and foreground-service handoff when the app backgrounds.
/// </summary>
public class AndroidGenerationTaskCoordinator : IGenerationTaskCoordinator
{
    private static readonly long WakeLockTimeoutMs = (long)TimeSpan.FromMinutes(30).TotalMilliseconds;

    private readonly IImageGenerationCoordinator _imageGenerationService;
    private readonly IFileService _fileService;
    private readonly IImageService _imageService;
    private readonly IHistoryService _historyService;
    private readonly ILogger<AndroidGenerationTaskCoordinator> _logger;
    private readonly object _ctsLock = new();
    private CancellationTokenSource? _cts;
    private PowerManager.WakeLock? _wakeLock;
    private DateTime _lastNotificationUpdate = DateTime.MinValue;
    private volatile bool _isAppInForeground = true;
    private float _currentProgress;

    public bool IsRunning { get; private set; }
    public GenerationTaskResult? LastResult { get; private set; }

    public event EventHandler<float>? ProgressChanged;
    public event EventHandler<GenerationTaskResult>? Completed;

    public AndroidGenerationTaskCoordinator(
        IImageGenerationCoordinator imageGenerationService,
        IFileService fileService,
        IImageService imageService,
        IHistoryService historyService,
        ILogger<AndroidGenerationTaskCoordinator> logger)
    {
        _imageGenerationService = imageGenerationService;
        _fileService = fileService;
        _imageService = imageService;
        _historyService = historyService;
        _logger = logger;

        WeakReferenceMessenger.Default.Register<AppLifecycleMessage>(this, (r, m) =>
        {
            _isAppInForeground = m.Value;
        });
    }

    private void startForegroundService()
    {
        var hasNotificationPermission = !OperatingSystem.IsAndroidVersionAtLeast(33) ||
            ContextCompat.CheckSelfPermission(Application.Context, "android.permission.POST_NOTIFICATIONS") == Permission.Granted;

        if (!hasNotificationPermission)
        {
            return;
        }

        AndroidGenerationForegroundService.BeginGenerationSession();

        try
        {
            using var intent = new Intent(Application.Context, typeof(AndroidGenerationForegroundService));
            if (Build.VERSION.SdkInt >= BuildVersionCodes.O)
            {
                Application.Context.StartForegroundService(intent);
            }
            else
            {
                Application.Context.StartService(intent);
            }
        }
        catch (Exception ex) when (OperatingSystem.IsAndroidVersionAtLeast(31) && ex is global::Android.App.ForegroundServiceStartNotAllowedException)
        {
            _logger.LogWarning(ex, "Android blocked starting the generation foreground service.");
            AndroidGenerationForegroundService.RequestStop(removeNotification: true);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to start generation foreground service.");
            AndroidGenerationForegroundService.RequestStop(removeNotification: true);
        }
    }

    public Task StartAsync(GenerationTaskRequest request)
    {
        CancellationTokenSource cts;
        lock (_ctsLock)
        {
            if (IsRunning)
            {
                return Task.CompletedTask;
            }

            IsRunning = true;
            _currentProgress = 0f;
            cts = new CancellationTokenSource();
            _cts = cts;
        }

        var syncContext = SynchronizationContext.Current;

        try
        {
            var powerManager = (PowerManager?)Application.Context.GetSystemService(Context.PowerService);
            _wakeLock = powerManager?.NewWakeLock(WakeLockFlags.Partial, "Mogri::GenerationWakeLock");
            _wakeLock?.SetReferenceCounted(false);
            _wakeLock?.Acquire(WakeLockTimeoutMs);

            startForegroundService();

            _ = Task.Run(async () => await RunGenerationLoopAsync(request, cts, syncContext));
        }
        catch
        {
            releaseAndDisposeWakeLock();
            AndroidGenerationForegroundService.RequestStop(removeNotification: true);

            lock (_ctsLock)
            {
                IsRunning = false;
                if (ReferenceEquals(_cts, cts))
                {
                    _cts = null;
                }
            }

            cts.Dispose();
            throw;
        }

        return Task.CompletedTask;
    }

    private async Task RunGenerationLoopAsync(GenerationTaskRequest request, CancellationTokenSource cts, SynchronizationContext? syncContext)
    {
        var result = new GenerationTaskResult { Success = true };
        var imageNumber = 1;
        var wasCancelled = false;
        string? failureMessage = null;

        try
        {
            await foreach (var response in _imageGenerationService.SubmitImageRequestAsync(request.Settings, cts.Token))
            {
                if (response.ResponseObject is ProgressResponse progressResponse)
                {
                    _currentProgress = (float)progressResponse.Progress;
                    RaiseProgressChanged(syncContext, _currentProgress);
                    UpdateNotificationProgress(_currentProgress);
                }
                else if (response.ResponseObject is GenerationResponse generationResponse)
                {
                    imageNumber = await GenerationTaskResultHelper.SaveGenerationResponseImagesAsync(
                        request,
                        response,
                        generationResponse,
                        result,
                        imageNumber,
                        _imageService,
                        _fileService,
                        _historyService);
                }
                else if (response.Progress > 0)
                {
                    _currentProgress = (float)response.Progress;
                    RaiseProgressChanged(syncContext, _currentProgress);
                    UpdateNotificationProgress(_currentProgress);
                }
            }
        }
        catch (System.OperationCanceledException) when (cts.IsCancellationRequested)
        {
            wasCancelled = true;
            result.Success = false;
            result.ErrorMessage = "Generation cancelled.";
        }
        catch (Exception ex)
        {
            var userError = UserErrorMessageHelper.FromException(ex, "Image generation failed.");
            failureMessage = userError.Message;
            result.Success = false;
            result.ErrorTitle = userError.Title;
            result.ErrorMessage = userError.Message;
            result.ErrorDetails = userError.TechnicalDetails;
        }
        finally
        {
            releaseAndDisposeWakeLock();

            if (!_isAppInForeground && !wasCancelled && result.Success)
            {
                AndroidGenerationForegroundService.RequestStopWithCompleted(result.Images.Count);
            }
            else if (!_isAppInForeground && !wasCancelled)
            {
                AndroidGenerationForegroundService.RequestStopWithFailed(failureMessage ?? result.ErrorMessage ?? "Unknown error");
            }
            else
            {
                AndroidGenerationForegroundService.RequestStop(removeNotification: true);
            }

            CancellationTokenSource? ctsToDispose;
            lock (_ctsLock)
            {
                IsRunning = false;
                LastResult = result;
                ctsToDispose = _cts;
                _cts = null;
            }

            ctsToDispose?.Dispose();

            RaiseCompleted(syncContext, result);
        }
    }

    private void releaseAndDisposeWakeLock()
    {
        try
        {
            if (_wakeLock?.IsHeld == true)
            {
                _wakeLock.Release();
            }
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to release generation wake lock.");
        }
        finally
        {
            _wakeLock?.Dispose();
            _wakeLock = null;
        }
    }

    public void ClearLastResult()
    {
        LastResult = null;
    }

    private void UpdateNotificationProgress(float progress)
    {
        var now = DateTime.Now;
        if ((now - _lastNotificationUpdate).TotalMilliseconds > 500 || progress >= 1.0f)
        {
            AndroidGenerationForegroundService.RequestUpdateProgress(progress);
            _lastNotificationUpdate = now;
        }
    }

    public async Task CancelAsync()
    {
        lock (_ctsLock)
        {
            try
            {
                _cts?.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // Ignore cancellation racing with loop disposal.
            }
        }

        try
        {
            await _imageGenerationService.CancelAsync();
        }
        catch
        {
            // Best-effort remote backend cancellation.
        }
    }

    private void RaiseProgressChanged(SynchronizationContext? syncContext, float progress)
    {
        if (syncContext != null)
        {
            syncContext.Post(_ => ProgressChanged?.Invoke(this, progress), null);
        }
        else
        {
            ProgressChanged?.Invoke(this, progress);
        }
    }

    private void RaiseCompleted(SynchronizationContext? syncContext, GenerationTaskResult result)
    {
        if (syncContext != null)
        {
            syncContext.Post(_ => Completed?.Invoke(this, result), null);
        }
        else
        {
            Completed?.Invoke(this, result);
        }
    }
}
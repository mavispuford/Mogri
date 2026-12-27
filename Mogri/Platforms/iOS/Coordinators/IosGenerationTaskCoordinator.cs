using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
#if IOS
using CoreFoundation;
using Foundation;
using UIKit;
#endif

namespace Mogri.Platforms.iOS.Coordinators;

/// <summary>
/// Coordinates iOS generation execution inside a background task so work can continue when the app backgrounds.
/// </summary>
public class IosGenerationTaskCoordinator : IGenerationTaskCoordinator
{
    private readonly IImageGenerationCoordinator _imageGenerationService;
    private readonly IFileService _fileService;
    private readonly IImageService _imageService;
    private readonly IHistoryService _historyService;
    private readonly object _ctsLock = new();
    private CancellationTokenSource? _cts;
#if IOS
    private readonly object _taskIdLock = new();
    private nint _taskId = UIApplication.BackgroundTaskInvalid;
#endif

    public bool IsRunning { get; private set; }
    public GenerationTaskResult? LastResult { get; private set; }

    public event EventHandler<float>? ProgressChanged;
    public event EventHandler<GenerationTaskResult>? Completed;

    public IosGenerationTaskCoordinator(
        IImageGenerationCoordinator imageGenerationService,
        IFileService fileService,
        IImageService imageService,
        IHistoryService historyService)
    {
        _imageGenerationService = imageGenerationService;
        _fileService = fileService;
        _imageService = imageService;
        _historyService = historyService;
    }

    public async Task StartAsync(GenerationTaskRequest request)
    {
        CancellationTokenSource cts;
        lock (_ctsLock)
        {
            if (IsRunning)
            {
                return;
            }

            IsRunning = true;
            cts = new CancellationTokenSource();
            _cts = cts;
        }

        var syncContext = SynchronizationContext.Current;

        var result = new GenerationTaskResult { Success = true };
        var imageNumber = 1;

        try
        {
#if IOS
            await BeginBackgroundTaskAsync();
#endif

            await foreach (var response in _imageGenerationService.SubmitImageRequestAsync(request.Settings, cts.Token))
            {
                if (response.ResponseObject is ProgressResponse progressResponse)
                {
                    RaiseProgressChanged(syncContext, (float)progressResponse.Progress);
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
                    RaiseProgressChanged(syncContext, (float)response.Progress);
                }
            }
        }
        catch (OperationCanceledException) when (cts.IsCancellationRequested)
        {
            result.Success = false;
            result.ErrorMessage = "Generation cancelled.";
        }
        catch (Exception ex)
        {
            var userError = UserErrorMessageHelper.FromException(ex, "Image generation failed.");
            result.Success = false;
            result.ErrorTitle = userError.Title;
            result.ErrorMessage = userError.Message;
            result.ErrorDetails = userError.TechnicalDetails;
        }
        finally
        {
#if IOS
            EndBackgroundTask();
#endif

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

    public void ClearLastResult()
    {
        LastResult = null;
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

#if IOS
    private Task BeginBackgroundTaskAsync()
    {
        if (NSThread.IsMain)
        {
            beginBackgroundTaskOnMainThread();
            return Task.CompletedTask;
        }

        var tcs = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        DispatchQueue.MainQueue.DispatchAsync(() =>
        {
            try
            {
                beginBackgroundTaskOnMainThread();
                tcs.TrySetResult();
            }
            catch (Exception ex)
            {
                tcs.TrySetException(ex);
            }
        });
        return tcs.Task;
    }

    private void beginBackgroundTaskOnMainThread()
    {
        var taskId = UIApplication.SharedApplication.BeginBackgroundTask("TaskGeneration", () =>
        {
            _ = CancelAsync();
            EndBackgroundTask();
        });

        lock (_taskIdLock)
        {
            _taskId = taskId;
        }
    }

    private void EndBackgroundTask()
    {
        nint taskId;
        lock (_taskIdLock)
        {
            taskId = _taskId;
            _taskId = UIApplication.BackgroundTaskInvalid;
        }

        if (taskId == UIApplication.BackgroundTaskInvalid)
        {
            return;
        }

        if (NSThread.IsMain)
        {
            UIApplication.SharedApplication.EndBackgroundTask(taskId);
        }
        else
        {
            DispatchQueue.MainQueue.DispatchAsync(() =>
                UIApplication.SharedApplication.EndBackgroundTask(taskId));
        }
    }
#endif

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
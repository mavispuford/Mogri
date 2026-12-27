using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using SkiaSharp;

namespace Mogri.Coordinators;

/// <summary>
/// Coordinates segmentation setup, latest-wins cancellation, and interactive mask operations for a canvas session.
/// </summary>
public sealed class CanvasSegmentationCoordinator : ICanvasSegmentationCoordinator, IDisposable
{
    private readonly object _setSegmentationImageLock = new();
    private readonly ICanvasBitmapService _canvasBitmapService;
    private readonly ISegmentationService _segmentationService;

    private CancellationTokenSource? _setSegmentationImageCancellationTokenSource;
    private TaskCompletionSource<bool>? _setImageIdleTcs;
    private Task _pendingUnloadTask = Task.CompletedTask;
    private int _setSegmentationImageRequestCount;
    private int _setSegmentationImageVersion;
    private int _lifecycleVersion;
    private int _doingSegmentation;
    private int _maskGeneration;
    private bool _hasSegmentationImage;
    private bool _disposed;
    private readonly object _rawMaskLock = new();
    private SKBitmap? _rawSegmentationBitmap;

    public bool HasSegmentationImage
    {
        get
        {
            lock (_setSegmentationImageLock)
            {
                return _hasSegmentationImage;
            }
        }
    }

    public CanvasSegmentationCoordinator(ICanvasBitmapService canvasBitmapService, ISegmentationService segmentationService)
    {
        _canvasBitmapService = canvasBitmapService ?? throw new ArgumentNullException(nameof(canvasBitmapService));
        _segmentationService = segmentationService ?? throw new ArgumentNullException(nameof(segmentationService));
    }

    public event EventHandler<CanvasSegmentationImageStateChangedEventArgs>? ImageStateChanged;

    public async Task SetImageAsync(SKBitmap bitmap)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        CancellationTokenSource? previousSetSegmentationImageCancellationTokenSource;
        CancellationTokenSource currentSetSegmentationImageCancellationTokenSource;
        CancellationToken currentSetSegmentationImageToken;
        Task pendingUnload;
        int currentSetSegmentationImageVersion;

        lock (_setSegmentationImageLock)
        {
            if (_disposed)
            {
                return;
            }

            if (_setSegmentationImageRequestCount == 0)
            {
                _setImageIdleTcs = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
            }

            _lifecycleVersion++;
            pendingUnload = _pendingUnloadTask;
            _setSegmentationImageRequestCount++;
            _setSegmentationImageVersion++;
            currentSetSegmentationImageVersion = _setSegmentationImageVersion;

            previousSetSegmentationImageCancellationTokenSource = _setSegmentationImageCancellationTokenSource;
            currentSetSegmentationImageCancellationTokenSource = new CancellationTokenSource();
            currentSetSegmentationImageToken = currentSetSegmentationImageCancellationTokenSource.Token;
            _setSegmentationImageCancellationTokenSource = currentSetSegmentationImageCancellationTokenSource;
            _hasSegmentationImage = false;
            lock (_rawMaskLock)
            {
                _maskGeneration++;
                _rawSegmentationBitmap?.Dispose();
                _rawSegmentationBitmap = null;
            }
        }

        RaiseImageStateChanged(isSettingImage: true, hasSegmentationImage: false);

        if (previousSetSegmentationImageCancellationTokenSource != null)
        {
            if (!previousSetSegmentationImageCancellationTokenSource.IsCancellationRequested)
            {
                previousSetSegmentationImageCancellationTokenSource.Cancel();
            }

            previousSetSegmentationImageCancellationTokenSource.Dispose();
        }

        var hasSegmentationImage = false;

        try
        {
            if (!pendingUnload.IsCompleted)
            {
                await pendingUnload;
            }

            currentSetSegmentationImageToken.ThrowIfCancellationRequested();
            hasSegmentationImage = await _segmentationService.SetImage(bitmap, currentSetSegmentationImageToken);
        }
        catch (OperationCanceledException)
        {
            hasSegmentationImage = false;
        }
        finally
        {
            var shouldDisposeCurrentSetSegmentationImageCancellationTokenSource = false;
            var shouldRaiseStateChanged = false;
            var isSettingImage = false;
            var publishedHasSegmentationImage = false;
            TaskCompletionSource<bool>? idleTcsToComplete = null;

            lock (_setSegmentationImageLock)
            {
                if (currentSetSegmentationImageVersion == _setSegmentationImageVersion)
                {
                    _hasSegmentationImage = hasSegmentationImage;
                    shouldRaiseStateChanged = true;
                }

                _setSegmentationImageRequestCount--;
                isSettingImage = _setSegmentationImageRequestCount > 0;
                if (!isSettingImage)
                {
                    idleTcsToComplete = _setImageIdleTcs;
                    _setImageIdleTcs = null;
                }

                publishedHasSegmentationImage = _hasSegmentationImage;

                if (ReferenceEquals(_setSegmentationImageCancellationTokenSource, currentSetSegmentationImageCancellationTokenSource))
                {
                    _setSegmentationImageCancellationTokenSource = null;
                    shouldDisposeCurrentSetSegmentationImageCancellationTokenSource = true;
                }
            }

            if (shouldDisposeCurrentSetSegmentationImageCancellationTokenSource)
            {
                currentSetSegmentationImageCancellationTokenSource.Dispose();
            }

            if (shouldRaiseStateChanged || !isSettingImage)
            {
                RaiseImageStateChanged(isSettingImage, publishedHasSegmentationImage);
            }

            // Complete waiters after publishing state so callers immediately observe the final HasSegmentationImage.
            idleTcsToComplete?.TrySetResult(true);
        }
    }

    public void InvalidateImage()
    {
        CancellationTokenSource? ctsToCancel;
        bool isSettingImage;

        lock (_setSegmentationImageLock)
        {
            if (_disposed)
            {
                return;
            }

            _setSegmentationImageVersion++;
            _hasSegmentationImage = false;
            ctsToCancel = _setSegmentationImageCancellationTokenSource;
            _setSegmentationImageCancellationTokenSource = null;
            isSettingImage = _setSegmentationImageRequestCount > 0;

            lock (_rawMaskLock)
            {
                _maskGeneration++;
                _rawSegmentationBitmap?.Dispose();
                _rawSegmentationBitmap = null;
            }
        }

        if (ctsToCancel != null)
        {
            if (!ctsToCancel.IsCancellationRequested)
            {
                ctsToCancel.Cancel();
            }

            ctsToCancel.Dispose();
        }

        RaiseImageStateChanged(isSettingImage, hasSegmentationImage: false);
    }

    public async Task UnloadAsync()
    {
        CancellationTokenSource? ctsToCancel;
        Task? pendingSetImageTask;
        int unloadLifecycleVersion;

        lock (_setSegmentationImageLock)
        {
            if (_disposed)
            {
                return;
            }

            unloadLifecycleVersion = ++_lifecycleVersion;
            pendingSetImageTask = _setImageIdleTcs?.Task;
            ctsToCancel = _setSegmentationImageCancellationTokenSource;
            _setSegmentationImageCancellationTokenSource = null;

            if (ctsToCancel != null)
            {
                _setSegmentationImageVersion++;
                _hasSegmentationImage = false;
            }
        }

        if (ctsToCancel != null)
        {
            if (!ctsToCancel.IsCancellationRequested)
            {
                ctsToCancel.Cancel();
            }

            ctsToCancel.Dispose();
        }

        if (pendingSetImageTask != null && !pendingSetImageTask.IsCompleted)
        {
            await pendingSetImageTask;
        }

        Task unloadTaskToAwait;
        lock (_setSegmentationImageLock)
        {
            if (_disposed || _lifecycleVersion != unloadLifecycleVersion)
            {
                return;
            }

            var previousUnload = _pendingUnloadTask;
            unloadTaskToAwait = Task.Run(async () =>
            {
                await previousUnload.ConfigureAwait(false);
                lock (_setSegmentationImageLock)
                {
                    if (_disposed || _lifecycleVersion != unloadLifecycleVersion)
                    {
                        return;
                    }
                }

                _segmentationService.UnloadModel();
            });
            _pendingUnloadTask = unloadTaskToAwait;
        }

        await unloadTaskToAwait;
    }

    public Task WaitForPendingSetImageAsync(CancellationToken cancellationToken = default)
    {
        Task? pendingTask;
        lock (_setSegmentationImageLock)
        {
            pendingTask = _setImageIdleTcs?.Task;
        }

        if (pendingTask == null || pendingTask.IsCompleted)
        {
            return Task.CompletedTask;
        }

        return pendingTask.WaitAsync(cancellationToken);
    }

    public async Task<CanvasSegmentationMaskUpdateResult?> DoSegmentationAsync(CanvasSegmentationRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.Points.Length == 0)
        {
            return null;
        }

        if (Interlocked.Exchange(ref _doingSegmentation, 1) == 1)
        {
            return null;
        }

        try
        {
            Task pendingUnload;
            lock (_setSegmentationImageLock)
            {
                _lifecycleVersion++;
                pendingUnload = _pendingUnloadTask;
            }

            if (!pendingUnload.IsCompleted)
            {
                await pendingUnload;
            }

            int generation;
            lock (_rawMaskLock)
            {
                generation = _maskGeneration;
            }

            var maskBitmap = await _segmentationService.DoSegmentation(request.Points);
            if (maskBitmap == null)
            {
                return null;
            }

            SKBitmap paddedBitmap;
            lock (_rawMaskLock)
            {
                if (_disposed || _maskGeneration != generation)
                {
                    maskBitmap.Dispose();
                    return null;
                }

                if (_rawSegmentationBitmap == null && request.CurrentSegmentationBitmap != null)
                {
                    _rawSegmentationBitmap = request.CurrentSegmentationBitmap.Copy();
                }

                if (_rawSegmentationBitmap == null)
                {
                    _rawSegmentationBitmap = maskBitmap;
                }
                else
                {
                    using var ownedMaskBitmap = maskBitmap;
                    var mergedBitmap = new SKBitmap(_rawSegmentationBitmap.Info);

                    using (var combineCanvas = new SKCanvas(mergedBitmap))
                    using (var paint = new SKPaint { BlendMode = SKBlendMode.SrcOver })
                    {
                        combineCanvas.DrawBitmap(_rawSegmentationBitmap, 0, 0, SKSamplingOptions.Default, paint);
                        paint.BlendMode = request.SegmentationAdd ? SKBlendMode.SrcOver : SKBlendMode.DstOut;
                        combineCanvas.DrawBitmap(maskBitmap, 0, 0, SKSamplingOptions.Default, paint);
                    }

                    _rawSegmentationBitmap.Dispose();
                    _rawSegmentationBitmap = mergedBitmap;
                }

                _maskGeneration++;
                paddedBitmap = _canvasBitmapService.ApplyMaskPadding(_rawSegmentationBitmap, request.Padding)
                    ?? _rawSegmentationBitmap.Copy();
            }

            return new CanvasSegmentationMaskUpdateResult(paddedBitmap);
        }
        finally
        {
            Interlocked.Exchange(ref _doingSegmentation, 0);
        }
    }

    public Task<SKBitmap?> ApplyPaddingAsync(int padding)
    {
        SKBitmap? rawCopy;
        lock (_rawMaskLock)
        {
            if (_disposed || _rawSegmentationBitmap == null)
            {
                return Task.FromResult<SKBitmap?>(null);
            }

            rawCopy = _rawSegmentationBitmap.Copy();
        }

        return Task.Run<SKBitmap?>(() =>
        {
            using (rawCopy)
            {
                return _canvasBitmapService.ApplyMaskPadding(rawCopy, padding)
                    ?? rawCopy.Copy();
            }
        });
    }

    public Task<CanvasSegmentationMaskUpdateResult?> InvertMaskAsync(CanvasSegmentationInvertRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        int generation;
        SKBitmap? fallbackSourceCopy = null;

        lock (_rawMaskLock)
        {
            if (_disposed)
            {
                return Task.FromResult<CanvasSegmentationMaskUpdateResult?>(null);
            }

            if (_rawSegmentationBitmap == null && request.CurrentSegmentationBitmap == null)
            {
                if (request.SourceImageInfo == null)
                {
                    return Task.FromResult<CanvasSegmentationMaskUpdateResult?>(null);
                }

                var fullMask = new SKBitmap(request.SourceImageInfo.Value);
                try
                {
                    using var canvas = new SKCanvas(fullMask);
                    canvas.Clear(_segmentationService.MaskColor);
                }
                catch
                {
                    fullMask.Dispose();
                    throw;
                }

                _maskGeneration++;
                _rawSegmentationBitmap = fullMask;
                var paddedFull = _canvasBitmapService.ApplyMaskPadding(_rawSegmentationBitmap, request.Padding)
                    ?? _rawSegmentationBitmap.Copy();

                return Task.FromResult<CanvasSegmentationMaskUpdateResult?>(new CanvasSegmentationMaskUpdateResult(paddedFull));
            }

            generation = _maskGeneration;
            if (_rawSegmentationBitmap == null)
            {
                fallbackSourceCopy = request.CurrentSegmentationBitmap?.Copy();
            }
        }

        return Task.Run<CanvasSegmentationMaskUpdateResult?>(() =>
        {
            using (fallbackSourceCopy)
            {
                SKBitmap padded;

                lock (_rawMaskLock)
                {
                    if (_disposed || generation != _maskGeneration)
                    {
                        return null;
                    }

                    var sourceToInvert = _rawSegmentationBitmap ?? fallbackSourceCopy;
                    if (sourceToInvert == null)
                    {
                        return null;
                    }

                    var invertedBitmap = _segmentationService.InvertMask(sourceToInvert);
                    _segmentationService.Reset();

                    if (invertedBitmap == null)
                    {
                        return null;
                    }

                    var previousRaw = _rawSegmentationBitmap;
                    SKBitmap activeRaw;
                    if (!ReferenceEquals(invertedBitmap, previousRaw) && !ReferenceEquals(invertedBitmap, fallbackSourceCopy))
                    {
                        activeRaw = invertedBitmap;
                        previousRaw?.Dispose();
                    }
                    else if (ReferenceEquals(invertedBitmap, fallbackSourceCopy))
                    {
                        activeRaw = invertedBitmap.Copy();
                        previousRaw?.Dispose();
                    }
                    else
                    {
                        activeRaw = invertedBitmap;
                    }

                    _rawSegmentationBitmap = activeRaw;
                    _maskGeneration++;

                    padded = _canvasBitmapService.ApplyMaskPadding(activeRaw, request.Padding)
                        ?? activeRaw.Copy();
                }

                return new CanvasSegmentationMaskUpdateResult(padded);
            }
        });
    }

    public Task<SKBitmap?> CreateMaskBitmapFromSegmentationAsync(SKBitmap segmentationBitmap)
    {
        ArgumentNullException.ThrowIfNull(segmentationBitmap);
        return Task.Run(() => _canvasBitmapService.CreateMaskBitmapFromSegmentationMask(segmentationBitmap));
    }

    public void Reset()
    {
        lock (_rawMaskLock)
        {
            _maskGeneration++;
            _rawSegmentationBitmap?.Dispose();
            _rawSegmentationBitmap = null;
        }
        _segmentationService.Reset();
    }

    public void Dispose()
    {
        CancellationTokenSource? ctsToDispose;
        TaskCompletionSource<bool>? idleTcsToComplete;

        lock (_setSegmentationImageLock)
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _setSegmentationImageVersion++;
            _hasSegmentationImage = false;
            ctsToDispose = _setSegmentationImageCancellationTokenSource;
            _setSegmentationImageCancellationTokenSource = null;
            idleTcsToComplete = _setImageIdleTcs;
            _setImageIdleTcs = null;

            lock (_rawMaskLock)
            {
                _maskGeneration++;
                _rawSegmentationBitmap?.Dispose();
                _rawSegmentationBitmap = null;
            }
        }

        idleTcsToComplete?.TrySetResult(true);

        if (ctsToDispose != null)
        {
            if (!ctsToDispose.IsCancellationRequested)
            {
                ctsToDispose.Cancel();
            }

            ctsToDispose.Dispose();
        }
    }

    private void RaiseImageStateChanged(bool isSettingImage, bool hasSegmentationImage)
    {
        ImageStateChanged?.Invoke(this, new CanvasSegmentationImageStateChangedEventArgs(isSettingImage, hasSegmentationImage));
    }
}
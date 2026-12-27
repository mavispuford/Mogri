using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Models;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas page view model partial that manages segmentation readiness, interactive segmentation commands, and segmentation mask state.
/// </summary>
public partial class CanvasPageViewModel
{
    private int _targetPadding;
    private bool _isPaddingWorkerRunning;
    private int _segmentationSessionId;

    [ObservableProperty]
    public partial int SegmentationPadding { get; set; } = 2;

    partial void OnSegmentationPaddingChanged(int value)
    {
        _targetPadding = value;

        if (!_isPaddingWorkerRunning)
        {
            _isPaddingWorkerRunning = true;
            _ = processPaddingUpdatesAsync();
        }
    }

    private void replaceSegmentationBitmap(SKBitmap? next)
    {
        var previous = SegmentationBitmap;
        if (ReferenceEquals(previous, next))
        {
            return;
        }

        SegmentationBitmap = next;
        previous?.Dispose();
    }

    private async Task processPaddingUpdatesAsync()
    {
        var sessionId = Volatile.Read(ref _segmentationSessionId);

        try
        {
            while (sessionId == Volatile.Read(ref _segmentationSessionId))
            {
                int currentTarget = _targetPadding;

                var updatedBitmap = await _canvasSegmentationCoordinator.ApplyPaddingAsync(currentTarget);

                if (sessionId != Volatile.Read(ref _segmentationSessionId))
                {
                    updatedBitmap?.Dispose();
                    break;
                }

                if (updatedBitmap != null)
                {
                    replaceSegmentationBitmap(updatedBitmap);
                }

                if (_targetPadding == currentTarget)
                {
                    break;
                }
            }
        }
        finally
        {
            _isPaddingWorkerRunning = false;
        }
    }

    private void onAppLifecycleChanged(bool isForeground)
    {
        if (!isForeground)
        {
            _ = _canvasSegmentationCoordinator.UnloadAsync();
            return;
        }

        if (_isPageActive &&
            CurrentTool?.Type == ToolType.MagicWand &&
            SourceBitmap != null &&
            !HasSegmentationImage &&
            !SettingSegmentationImage)
        {
            ensureSegmentationImageForCurrentSourceBitmap();
        }
    }

    private void ensureSegmentationImageForCurrentSourceBitmap()
    {
        var sourceBitmap = SourceBitmap;
        if (sourceBitmap == null)
        {
            return;
        }

        if (_segmentationBitmapVersion == _sourceBitmapVersion)
        {
            return;
        }

        // Copy synchronously so background workers never touch the live SourceBitmap if it is replaced/disposed.
        var segmentationBitmap = sourceBitmap.Copy();
        if (segmentationBitmap == null)
        {
            return;
        }

        var targetVersion = _sourceBitmapVersion;
        _segmentationBitmapVersion = targetVersion;
        _ = startSegmentationImageUpdateAsync(segmentationBitmap, targetVersion);
    }

    private async Task startSegmentationImageUpdateAsync(SKBitmap segmentationBitmap, long targetVersion)
    {
        try
        {
            using (segmentationBitmap)
            {
                await updateSegmentationImageAsync(segmentationBitmap);
            }
        }
        catch (Exception ex)
        {
            if (_segmentationBitmapVersion == targetVersion)
            {
                _segmentationBitmapVersion = -1;
            }

            System.Diagnostics.Debug.WriteLine($"[CanvasPageViewModel] Failed to update segmentation image: {ex}");
        }
    }

    private async Task updateSegmentationImageAsync(SKBitmap bitmap)
    {
        Interlocked.Increment(ref _segmentationSessionId);
        await _canvasSegmentationCoordinator.SetImageAsync(bitmap);
    }

    [RelayCommand]
    private async Task DoSegmentation(SKPoint[] points)
    {
        if (points == null ||
            points.Length == 0)
        {
            return;
        }

        if (SourceBitmap == null)
        {
            await _popupService.DisplayAlertAsync("No image", "There is no image on the canvas. Add an image and try again.", "OK");

            return;
        }

        if (!HasSegmentationImage && !_canvasSegmentationCoordinator.HasSegmentationImage)
        {
            if (!SettingSegmentationImage)
            {
                ensureSegmentationImageForCurrentSourceBitmap();
            }

            try
            {
                IsBusy = true;
                using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(15));
                await _canvasSegmentationCoordinator.WaitForPendingSetImageAsync(waitCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Bounded wait expired; fall through to status alert below.
            }
            finally
            {
                IsBusy = false;
            }

            if (!HasSegmentationImage && !_canvasSegmentationCoordinator.HasSegmentationImage)
            {
                if (SettingSegmentationImage)
                {
                    await _popupService.DisplayAlertAsync("Processing...", "The current image is still processing. Please try again.", "OK");
                }
                else
                {
                    await _popupService.DisplayAlertAsync("Problem", "There was a problem processing the current image. Please add an image and try again.", "OK");
                }

                return;
            }
        }

        try
        {
            IsBusy = true;
            Interlocked.Increment(ref _segmentationSessionId);

            var segmentationResult = await _canvasSegmentationCoordinator.DoSegmentationAsync(new CanvasSegmentationRequest
            {
                Points = points,
                CurrentSegmentationBitmap = SegmentationBitmap,
                SegmentationAdd = SegmentationAdd,
                Padding = SegmentationPadding
            });

            if (segmentationResult != null)
            {
                replaceSegmentationBitmap(segmentationResult.SegmentationBitmap);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            await _toastService.ShowAsync("Failed to perform segmentation.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task InvertSegmentationMask()
    {
        if (SegmentationBitmap == null && SourceBitmap == null)
        {
            return;
        }

        try
        {
            IsBusy = true;
            Interlocked.Increment(ref _segmentationSessionId);

            var invertResult = await _canvasSegmentationCoordinator.InvertMaskAsync(new CanvasSegmentationInvertRequest
            {
                CurrentSegmentationBitmap = SegmentationBitmap,
                SourceImageInfo = SourceBitmap?.Info,
                Padding = SegmentationPadding
            });

            if (invertResult != null)
            {
                replaceSegmentationBitmap(invertResult.SegmentationBitmap);
            }
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            await _toastService.ShowAsync("Failed to invert mask.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task ApplySegmentationMask()
    {
        if (SegmentationBitmap == null)
        {
            return;
        }

        try
        {
            IsBusy = true;

            var maskBitmap = await _canvasSegmentationCoordinator.CreateMaskBitmapFromSegmentationAsync(SegmentationBitmap);
            if (maskBitmap == null)
            {
                return;
            }

            var segmentationMask = new SegmentationMaskViewModel
            {
                CanvasActionType = CanvasActionType.Mask,
                Order = getNextCanvasOrder(),
                Color = CurrentColor,
                Alpha = (float)CurrentAlpha,
                Noise = CurrentNoise,
                Bitmap = maskBitmap
            };

            CanvasActions.Add(segmentationMask);
            HasCommittedMagicWandFill = true;

            ClearSegmentationMask();
        }
        catch (Exception ex)
        {
            Console.WriteLine(ex.Message);
            await _toastService.ShowAsync("Failed to apply mask.");
        }
        finally
        {
            IsBusy = false;
        }
    }

    [RelayCommand]
    private void ClearSegmentationMask()
    {
        Interlocked.Increment(ref _segmentationSessionId);
        replaceSegmentationBitmap(null);
        _canvasSegmentationCoordinator.Reset();
    }

    [RelayCommand]
    private void ToggleSegmentationAdd()
    {
        SegmentationAdd = !SegmentationAdd;
    }

    private void onSegmentationImageStateChanged(object? sender, CanvasSegmentationImageStateChangedEventArgs e)
    {
        _ = _mainThreadService.InvokeOnMainThreadAsync(() =>
        {
            HasSegmentationImage = e.HasSegmentationImage;
            SettingSegmentationImage = e.IsSettingImage;

            if (!e.IsSettingImage && !e.HasSegmentationImage)
            {
                _segmentationBitmapVersion = -1;
            }

            var magicWandTool = AvailableTools.FirstOrDefault(t => t.Type == ToolType.MagicWand);
            if (magicWandTool != null)
            {
                magicWandTool.IsLoading = e.IsSettingImage;
            }
        });
    }
}
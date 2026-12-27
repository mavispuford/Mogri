using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas page view model partial that orchestrates save, send, crop, flatten, patch, and workflow payload preparation.
/// </summary>
public partial class CanvasPageViewModel
{
    private const string PngContentType = "image/png";
    private bool _includePaintAndMasksOnSave;

    [RelayCommand]
    private async Task Save()
    {
        await saveImage();
    }

    private async Task saveImage()
    {
        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image to save.");

            return;
        }

        if (hasMaskActions())
        {
            const string includeOverlays = "Include Paint & Masks";
            var baseOnly = TextElements.Count > 0 ? "Image & Text Only" : "Base Image Only";

            var selection = await _popupService.DisplayActionSheetAsync(
                "Unflattened Paint/Masks",
                "Cancel",
                null,
                includeOverlays,
                baseOnly);

            if (selection == includeOverlays)
            {
                _includePaintAndMasksOnSave = true;
            }
            else if (selection == baseOnly)
            {
                _includePaintAndMasksOnSave = false;
            }
            else
            {
                return;
            }
        }
        else
        {
            _includePaintAndMasksOnSave = false;
        }

        await (PrepareForSavingCommand?.ExecuteAsync(FinishSavingCommand) ?? Task.CompletedTask);
    }

    private async Task<bool> askUseCanvasModeAsync(string title, bool isSnip)
    {
        if (!hasMaskActions())
        {
            _currentCanvasUseMode = CanvasUseMode.ImageOnly;
            return true;
        }

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, title },
            { NavigationParams.IsBoundingBoxSnip, isSnip }
        };

        var result = await _popupService.ShowPopupForResultAsync("CanvasSendModePopup", parameters);
        if (result is not CanvasUseMode selectedMode)
        {
            return false;
        }

        _currentCanvasUseMode = selectedMode;
        return true;
    }

    [RelayCommand]
    private async Task SendToImageToImage()
    {
        ShowActions = false;

        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image to send.");

            return;
        }

        _currentCanvasUseMode = hasMaskActions() ? CanvasUseMode.Inpaint : CanvasUseMode.ImageOnly;
        _pendingBoundingBoxSnip = null;

        await (PrepareForSavingCommand?.ExecuteAsync(FinishSendingToImageToImageCommand) ?? Task.CompletedTask);
    }

    [RelayCommand]
    private async Task SendToImageToImageWithOptionsAsync()
    {
        ShowActions = false;

        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image to send.");

            return;
        }

        try
        {
            if (!await askUseCanvasModeAsync("Send Canvas As", isSnip: false))
            {
                return;
            }

            _pendingBoundingBoxSnip = null;

            await (PrepareForSavingCommand?.ExecuteAsync(FinishSendingToImageToImageCommand) ?? Task.CompletedTask);
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Unable to send canvas image. Please try again.");
        }
    }

    [RelayCommand]
    private async Task BeginCropImageRect()
    {
        ShowActions = false;

        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image data to crop.");

            return;
        }

        _currentCanvasUseMode = hasMaskActions() ? CanvasUseMode.Inpaint : CanvasUseMode.ImageOnly;
        capturePendingBoundingBoxSnip();

        await (PrepareForSavingCommand?.ExecuteAsync(FinishCroppingWithBoundingBoxCommand) ?? Task.CompletedTask);
    }

    [RelayCommand]
    private async Task BeginCropImageRectWithOptionsAsync()
    {
        ShowActions = false;

        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image data to crop.");

            return;
        }

        try
        {
            if (!await askUseCanvasModeAsync("Snip Selection As", isSnip: true))
            {
                return;
            }

            capturePendingBoundingBoxSnip();

            await (PrepareForSavingCommand?.ExecuteAsync(FinishCroppingWithBoundingBoxCommand) ?? Task.CompletedTask);
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Unable to snip selection. Please try again.");
        }
    }

    [RelayCommand]
    private async Task FinishSaving(CanvasCaptureResult result)
    {
        await ExecuteWithPreparedSourceBitmapAsync(result, async (sourceBitmap, _) =>
        {
            try
            {
                var actionsToComposite = _includePaintAndMasksOnSave
                    ? CanvasActions.Where(a => a.CanvasActionType == CanvasActionType.Mask).Cast<ICanvasRenderAction>().ToArray()
                    : null;
                var fileName = await _canvasWorkflowCoordinator.SaveImageAsync(sourceBitmap, actionsToComposite, _includePaintAndMasksOnSave);
                await _toastService.ShowAsync($"{fileName} saved.");
            }
            catch (Exception)
            {
                await _toastService.ShowAsync("Failed to save image. Please try again.");
            }

            return true;
        });
    }

    [RelayCommand]
    private async Task FinishSendingToImageToImage(CanvasCaptureResult result)
    {
        await ExecuteWithPreparedSourceBitmapAsync(result, async (sourceBitmap, _) =>
        {
            try
            {
                var navigationResult = await _canvasWorkflowCoordinator.CreateImageToImageNavigationAsync(CreateWorkflowRequest(sourceBitmap));
                if (navigationResult != null)
                {
                    await NavigationService.GoToAsync("///MainPageTab", navigationResult.Parameters);
                }
            }
            catch
            {
                // Ignored
            }

            return true;
        });
    }

    [RelayCommand]
    private async Task ApplyPaintAndMasks()
    {
        ShowActions = false;

        if (SourceBitmap == null)
        {
            await _toastService.ShowAsync("There is no image to apply paint/masks to.");
            return;
        }

        if (!hasMaskActions() && TextElements.Count == 0)
        {
            await _toastService.ShowAsync("Nothing to flatten.");
            return;
        }

        await (PrepareForSavingCommand?.ExecuteAsync(FinishApplyingPaintAndMasksCommand) ?? Task.CompletedTask);
    }

    [RelayCommand]
    private async Task FinishApplyingPaintAndMasks(CanvasCaptureResult result)
    {
        await ExecuteWithPreparedSourceBitmapAsync(result, async (sourceBitmap, preparedSourceBitmap) =>
        {
            string? snapshotId = null;
            var transferredPreparedSourceBitmapOwnership = false;
            var committed = false;

            try
            {
                snapshotId = await pushSnapshotAsync("Flatten", true);

                var flattenResult = await _canvasWorkflowCoordinator.ApplyPaintAndMasksAsync(CreateFlattenWorkflowRequest(sourceBitmap, preparedSourceBitmap));
                if (flattenResult != null)
                {
                    await _mainThreadService.InvokeOnMainThreadAsync(() =>
                    {
                        clearRedoStack();
                        PreserveZoomOnNextBitmapChange = true;
                        replaceSourceBitmap(flattenResult.MergedBitmap);

                        clearCanvasActions();
                        TextElements.Clear();
                        SelectedTextElement = null;
                        ClearSegmentationMask();

                        transferredPreparedSourceBitmapOwnership = flattenResult.TransfersPreparedSourceBitmapOwnership;

                        if (snapshotId != null)
                        {
                            insertSnapshotMarker(snapshotId, "Flatten", true);
                        }
                    });

                    committed = true;
                    await _toastService.ShowAsync("Canvas flattened. Tap Undo to revert.");
                }
            }
            catch (Exception ex)
            {
                await _popupService.DisplayErrorAsync(ex, "Failed to flatten canvas. Please try again.");
            }
            finally
            {
                if (!committed && snapshotId != null)
                {
                    await deleteSnapshotSafelyAsync(snapshotId);
                }
            }

            return !transferredPreparedSourceBitmapOwnership;
        });
    }

    [RelayCommand]
    private async Task FinishCroppingWithBoundingBox(CanvasCaptureResult result)
    {
        await ExecuteWithPreparedSourceBitmapAsync(result, async (sourceBitmap, _) =>
        {
            try
            {
                var navigationResult = await _canvasWorkflowCoordinator.CreateCropNavigationAsync(CreateCropWorkflowRequest(sourceBitmap));
                if (navigationResult != null)
                {
                    await NavigationService.GoToAsync("///MainPageTab", navigationResult.Parameters);
                }
            }
            catch
            {
                // Ignored
            }

            return true;
        });
    }

    private async Task ExecuteWithPreparedSourceBitmapAsync(CanvasCaptureResult result, Func<SKBitmap, SKBitmap?, Task<bool>> workflowAsync)
    {
        IsBusy = true;

        var preparedSourceBitmap = result.PreparedSourceBitmap;
        var sourceBitmap = preparedSourceBitmap ?? SourceBitmap;
        if (sourceBitmap == null)
        {
            preparedSourceBitmap?.Dispose();
            IsBusy = false;
            return;
        }

        var shouldDisposePreparedSourceBitmap = true;

        try
        {
            shouldDisposePreparedSourceBitmap = await workflowAsync(sourceBitmap, preparedSourceBitmap);
        }
        finally
        {
            if (shouldDisposePreparedSourceBitmap)
            {
                preparedSourceBitmap?.Dispose();
            }

            IsBusy = false;
        }
    }

    private CanvasWorkflowRequest CreateWorkflowRequest(SKBitmap sourceBitmap)
    {
        return new CanvasWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = CanvasActions.Cast<ICanvasRenderAction>().ToArray(),
            CanvasUseMode = _currentCanvasUseMode,
            HasMaskActions = hasMaskActions()
        };
    }

    private CanvasCropWorkflowRequest CreateCropWorkflowRequest(SKBitmap sourceBitmap)
    {
        return new CanvasCropWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = CanvasActions.Cast<ICanvasRenderAction>().ToArray(),
            CanvasUseMode = _currentCanvasUseMode,
            HasMaskActions = hasMaskActions(),
            BoundingBox = BoundingBox,
            BoundingBoxScale = BoundingBoxScale,
            BoundingBoxSize = BoundingBoxSize
        };
    }

    private CanvasFlattenWorkflowRequest CreateFlattenWorkflowRequest(SKBitmap sourceBitmap, SKBitmap? preparedSourceBitmap)
    {
        return new CanvasFlattenWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            PreparedSourceBitmap = preparedSourceBitmap,
            CanvasActions = CanvasActions.Cast<ICanvasRenderAction>().ToArray(),
            HasMaskActions = hasMaskActions()
        };
    }

    private CanvasPatchWorkflowRequest CreatePatchWorkflowRequest(SKBitmap sourceBitmap, bool useLastOnly)
    {
        return new CanvasPatchWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = CanvasActions
                .Where(canvasAction => canvasAction.CanvasActionType == CanvasActionType.Mask)
                .Cast<ICanvasRenderAction>()
                .ToArray(),
            UseLastOnly = useLastOnly
        };
    }

    private bool hasMaskActions()
    {
        return CanvasActions != null && CanvasActions.Any(canvasAction => canvasAction.CanvasActionType == CanvasActionType.Mask);
    }

    [RelayCommand]
    private async Task PatchAsync()
    {
        ShowActions = false;

        var sourceBitmap = SourceBitmap;
        var additiveMaskCount = CanvasActions.Count(ca =>
            ca.CanvasActionType == CanvasActionType.Mask &&
            ca is ICanvasMaskStrokeAction { AddsToMask: true } or ICanvasBitmapMaskAction { Bitmap: not null });
        if (sourceBitmap == null || additiveMaskCount == 0)
        {
            await _popupService.DisplayAlertAsync("Info", "Nothing to remove! Paint or select a mask first.", "OK");
            return;
        }

        bool useLastOnly = false;

        if (additiveMaskCount > 1)
        {
            const string useLastMaskOnlyOption = "Use Last Mask Only";
            const string useAllMasksOption = "Use All Masks";

            var action = await _popupService.DisplayActionSheetAsync("Smart Remove", "Cancel", null, useLastMaskOnlyOption, useAllMasksOption);

            if (action == "Cancel" || string.IsNullOrEmpty(action))
                return;

            useLastOnly = action == useLastMaskOnlyOption;
        }

        string? snapshotId = null;
        var committed = false;

        try
        {
            IsBusy = true;
            snapshotId = await pushSnapshotAsync("Smart Remove", false);

            using var waitCts = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            try
            {
                await _canvasSegmentationCoordinator.WaitForPendingSetImageAsync(waitCts.Token);
            }
            catch (OperationCanceledException)
            {
                // Bounded wait expired; proceed with Smart Remove.
            }

            var patchResult = await _canvasWorkflowCoordinator.PatchAsync(CreatePatchWorkflowRequest(sourceBitmap, useLastOnly));

            if (patchResult?.PatchedBitmap != null)
            {
                if (snapshotId != null)
                {
                    insertSnapshotMarker(snapshotId, "Smart Remove", false);
                }

                committed = true;
                PreserveZoomOnNextBitmapChange = true;
                replaceSourceBitmap(patchResult.PatchedBitmap);
            }
            else
            {
                await _toastService.ShowAsync("Nothing to remove — the mask is empty.");
            }
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Smart Remove failed. Please try again.");
        }
        finally
        {
            if (!committed && snapshotId != null)
            {
                await deleteSnapshotSafelyAsync(snapshotId);
            }

            IsBusy = false;
        }
    }

    [RelayCommand]
    private async Task SetResolution()
    {
        var sourceBitmap = SourceBitmap;
        if (sourceBitmap == null)
            return;

        var action = await _popupService.DisplayActionSheetAsync("Set Resolution", "Cancel", null, "Create a blank canvas", "Scale Existing Canvas");

        if (action == "Create a blank canvas")
        {
            var parameters = new Dictionary<string, object>
            {
                { NavigationParams.Width, (double)sourceBitmap.Width },
                { NavigationParams.Height, (double)sourceBitmap.Height },
                { NavigationParams.InitImgString, string.Empty }
            };

            var result = await _popupService.ShowPopupForResultAsync("ResolutionSelectPopup", parameters) as IDictionary<string, object>;

            if (result != null)
            {
                if (result.TryGetValue(NavigationParams.Width, out var widthParam) &&
                    double.TryParse(widthParam.ToString(), out var width) &&
                    result.TryGetValue(NavigationParams.Height, out var heightParam) &&
                    double.TryParse(heightParam.ToString(), out var height))
                {
                    ClearSegmentationMask();
                    _pendingBoundingBoxSnip = null;
                    await clearAllActionsAndHistoryAsync();

                    var blankBitmap = new SKBitmap((int)width, (int)height);
                    using (var canvas = new SKCanvas(blankBitmap))
                    {
                        canvas.Clear(SKColors.WhiteSmoke);
                    }

                    replaceSourceBitmap(blankBitmap);
                }
            }
        }
        else if (action == "Scale Existing Canvas")
        {
            var parameters = new Dictionary<string, object>
            {
                { NavigationParams.Width, (double)sourceBitmap.Width },
                { NavigationParams.Height, (double)sourceBitmap.Height },
                { NavigationParams.InitImgString, string.Empty }
            };

            var result = await _popupService.ShowPopupForResultAsync("ResolutionSelectPopup", parameters) as IDictionary<string, object>;

            if (result != null)
            {
                if (result.TryGetValue(NavigationParams.Width, out var widthParam) &&
                    double.TryParse(widthParam.ToString(), out var width) &&
                    result.TryGetValue(NavigationParams.Height, out var heightParam) &&
                    double.TryParse(heightParam.ToString(), out var height))
                {
                    try
                    {
                        IsBusy = true;

                        var sourceCopy = sourceBitmap.Copy();
                        var targetWidth = (int)width;
                        var targetHeight = (int)height;
                        var resized = sourceCopy == null
                            ? null
                            : await Task.Run(() =>
                            {
                                using (sourceCopy)
                                {
                                    return sourceCopy.Resize(new SKImageInfo(targetWidth, targetHeight), new SKSamplingOptions(SKCubicResampler.Mitchell));
                                }
                            });

                        if (resized != null)
                        {
                            ClearSegmentationMask();
                            _pendingBoundingBoxSnip = null;
                            await clearAllActionsAndHistoryAsync();
                            replaceSourceBitmap(resized);
                        }
                    }
                    finally
                    {
                        IsBusy = false;
                    }
                }
            }
        }
    }
}
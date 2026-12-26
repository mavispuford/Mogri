using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Models;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas page view model partial that manages source-image changes, bitmap decoding, media replacement,
/// palette updates, and persisted overlay restore/save lifecycle.
/// </summary>
public partial class CanvasPageViewModel
{
    public override async Task OnDisappearingAsync()
    {
        await autoSaveOrDeleteMaskAsync();
        await base.OnDisappearingAsync();
    }

    partial void OnSourceBitmapChanged(SKBitmap? value)
    {
        if (value == null)
        {
            return;
        }

        if (_pendingBoundingBoxSnip != null
            && (_pendingBoundingBoxSnip.SourceWidth != value.Width || _pendingBoundingBoxSnip.SourceHeight != value.Height))
        {
            _pendingBoundingBoxSnip = null;
        }

        var resolvedSize = BoundingBoxGeometryHelper.ResolveSizeForCanvas(
            value.Width,
            value.Height,
            BoundingBoxSize,
            preferDefault: false);

        if (resolvedSize > 0 && Math.Abs(resolvedSize - BoundingBoxSize) > 0.01f)
        {
            BoundingBoxSize = resolvedSize;
        }

        // Copy synchronously so background workers never touch the live SourceBitmap if it is replaced/disposed.
        var paletteBitmap = value.Copy();
        var segmentationBitmap = value.Copy();
        var tasks = new List<Task>(2);

        if (paletteBitmap != null)
        {
            tasks.Add(Task.Run(() =>
            {
                using (paletteBitmap)
                {
                    updateColorPalette(paletteBitmap);
                }
            }));
        }

        if (segmentationBitmap != null)
        {
            tasks.Add(Task.Run(async () =>
            {
                using (segmentationBitmap)
                {
                    await updateSegmentationImageAsync(segmentationBitmap);
                }
            }));
        }

        if (tasks.Count > 0)
        {
            _ = Task.WhenAll(tasks);
        }
    }

    private void replaceSourceBitmap(SKBitmap? next)
    {
        var previous = SourceBitmap;
        if (ReferenceEquals(previous, next))
        {
            return;
        }

        Interlocked.Increment(ref _segmentationSessionId);
        replaceSegmentationBitmap(null);
        SourceBitmap = next;
        previous?.Dispose();
    }

    [RelayCommand]
    private async Task ShowMediaPicker()
    {
        try
        {
            var photo = await _popupService.PickSinglePhotoAsync();

            if (photo == null)
            {
                return;
            }

            const string newCanvasWithImageOption = "New Canvas with Image";
            const string scaleImageToExistingCanvasOption = "Scale Image to Existing Canvas";
            const string scaleImageToBoundingBoxOption = "Scale Image to Bounding Box";

            var actions = new List<string> { newCanvasWithImageOption, scaleImageToExistingCanvasOption };

            if (CurrentTool?.Type == ToolType.BoundingBox)
            {
                actions.Add(scaleImageToBoundingBoxOption);
            }

            var action = await _popupService.DisplayActionSheetAsync("Set Image", "Cancel", null, actions.ToArray());

            if (action == "Cancel" || action == null)
            {
                return;
            }

            using var fileStream = (await _fileService.OpenNormalizedPhotoStreamAsync(photo)).Stream;

            if (fileStream == null)
            {
                await _popupService.DisplayAlertAsync("Error", "Could not load the selected image.", "OK");
                return;
            }

            if (action == newCanvasWithImageOption)
            {
                _pendingBoundingBoxSnip = null;
                await _canvasHistoryService.ClearAllAsync();
                ClearSegmentationMask();
                await LoadSourceBitmapUsingStream(fileStream, photo.FileName);
            }
            else if (action == scaleImageToExistingCanvasOption)
            {
                try
                {
                    IsBusy = true;

                    using var loadedBitmap = LoadBitmapFromStream(fileStream);

                    if (loadedBitmap != null && SourceBitmap != null)
                    {
                        var info = new SKImageInfo(SourceBitmap.Width, SourceBitmap.Height);
                        var resizedBitmap = loadedBitmap.Resize(info, new SKSamplingOptions(SKCubicResampler.Mitchell));

                        if (resizedBitmap != null)
                        {
                            _pendingBoundingBoxSnip = null;
                            replaceSourceBitmap(resizedBitmap);
                            _sourceFileName = null;

                            ClearSegmentationMask();
                            await clearAllActionsAndHistoryAsync();
                        }
                    }
                }
                finally
                {
                    IsBusy = false;
                }
            }
            else if (action == scaleImageToBoundingBoxOption)
            {
                string? snapshotId = null;
                var committed = false;
                try
                {
                    IsBusy = true;

                    snapshotId = await pushSnapshotAsync("Insert Image", false);

                    using var loadedBitmap = LoadBitmapFromStream(fileStream);

                    if (loadedBitmap != null)
                    {
                        var stitchedBitmap = _canvasBitmapService.StitchBitmapIntoSource(SourceBitmap, loadedBitmap, BoundingBox, BoundingBoxScale, BoundingBoxEdgeBlend);

                        if (stitchedBitmap != null)
                        {
                            if (snapshotId != null)
                            {
                                insertSnapshotMarker(snapshotId, "Insert Image", false);
                            }

                            committed = true;
                            replaceSourceBitmap(stitchedBitmap);
                        }
                    }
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
        }
        catch (Exception)
        {
            await _toastService.ShowAsync("Unable to load image. Please check permissions and try again.");
        }
    }

    private void updateColorPalette(SKBitmap bitmap)
    {
        GettingColorPalette = true;

        try
        {
            var palette = _imageService.ExtractColorPalette(bitmap, ColorPaletteHelper.DefaultTargetCount);
            if (palette != null)
            {
                _colorPalette = palette;
            }
        }
        finally
        {
            GettingColorPalette = false;
        }
    }

    private SKBitmap? LoadBitmapFromStream(Stream? stream)
    {
        if (stream == null) return null;

        using var codec = SKCodec.Create(stream);
        if (codec == null) return null;

        var info = new SKImageInfo
        {
            AlphaType = SKAlphaType.Unpremul,
            ColorSpace = codec.Info.ColorSpace,
            ColorType = codec.Info.ColorType,
            Height = codec.Info.Height,
            Width = codec.Info.Width,
        };

        return SKBitmap.Decode(codec, info);
    }

    private async Task LoadSourceBitmapUsingStream(Stream? stream, string fileName)
    {
        SKBitmap? sourceBitmap = null;
        var ownershipTransferred = false;

        try
        {
            IsBusy = true;

            // Instead of a simple SKBitmap.Decode() call, we're using a codec and SKImageInfo with Unpremul for the
            // AlphaType so masked images can be reopened after being created
            sourceBitmap = LoadBitmapFromStream(stream);

            // Wrap in dispatch call because ApplyQueryAttributes can call this method and it
            // appears to be called from a non-UI thread.
            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                replaceSourceBitmap(sourceBitmap);
                ownershipTransferred = true;
            });

            _sourceFileName = fileName;
            _pendingBoundingBoxSnip = null;
            await clearAllActionsAndHistoryAsync();

            var mask = await _fileService.GetMaskFileFromAppDataAsync(_sourceFileName);

            void restorePersistedCanvasState()
            {
                if (mask == null)
                {
                    return;
                }

                var allActions = new List<CanvasActionViewModel>();

                if (mask.Lines != null)
                {
                    allActions.AddRange(mask.Lines);
                }

                if (mask.SegmentationMasks != null)
                {
                    allActions.AddRange(mask.SegmentationMasks);
                }

                restoreCanvasActions(allActions);
                restoreTextElements(mask.TextElements);
            }

            await _mainThreadService.InvokeOnMainThreadAsync(restorePersistedCanvasState);
        }
        catch (Exception ex)
        {
            if (!ownershipTransferred)
            {
                sourceBitmap?.Dispose();
            }

            Console.WriteLine(ex.Message);
            await _popupService.DisplayAlertAsync("Error", "Failed to load mask data", "OK");
        }
        finally
        {
            if (stream != null)
            {
                await stream.DisposeAsync();
            }

            IsBusy = false;
        }
    }

    /// <summary>
    /// Persists canvas overlay state to disk when the source image is from the filesystem,
    /// or deletes the stale state file if no masks or text elements remain.
    /// </summary>
    private async Task autoSaveOrDeleteMaskAsync()
    {
        if (string.IsNullOrEmpty(_sourceFileName))
        {
            return;
        }

        if (!await _autoMaskSaveLock.WaitAsync(0))
        {
            return;
        }

        try
        {
            var maskActions = CanvasActions?.Where(ca => ca.CanvasActionType == CanvasActionType.Mask).ToList() ?? new();
            var textElements = TextElements.Select(cloneTextElement).ToList();

            if (maskActions.Count > 0 || textElements.Count > 0)
            {
                await _fileService.WriteMaskFileToAppDataAsync(_sourceFileName,
                    new MaskViewModel
                    {
                        Lines = maskActions.OfType<MaskLineViewModel>().ToList(),
                        SegmentationMasks = maskActions.OfType<SegmentationMaskViewModel>().ToList(),
                        TextElements = textElements
                    });
            }
            else
            {
                await _fileService.DeleteMaskFileFromAppDataAsync(_sourceFileName);
            }
        }
        finally
        {
            _autoMaskSaveLock.Release();
        }
    }
}
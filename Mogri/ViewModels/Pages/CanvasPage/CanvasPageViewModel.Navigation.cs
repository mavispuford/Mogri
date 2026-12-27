using Mogri.Enums;
using Mogri.Helpers;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas page view model partial that applies navigation query data and merges returned workflow results back into the canvas state.
/// </summary>
public partial class CanvasPageViewModel
{
    private sealed record PendingBoundingBoxSnip(SKRect BoundingBox, double BoundingBoxScale, int SourceWidth, int SourceHeight);

    private PendingBoundingBoxSnip? _pendingBoundingBoxSnip;

    private void capturePendingBoundingBoxSnip()
    {
        if (SourceBitmap == null || BoundingBoxScale <= 0d || BoundingBox.Width <= 0f || BoundingBox.Height <= 0f)
        {
            _pendingBoundingBoxSnip = null;
            return;
        }

        _pendingBoundingBoxSnip = new PendingBoundingBoxSnip(
            BoundingBox,
            BoundingBoxScale,
            SourceBitmap.Width,
            SourceBitmap.Height);
    }

    public override async void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (query == null)
        {
            return;
        }

        try
        {
            base.ApplyQueryAttributes(query);

            if (query.TryGetValue(NavigationParams.CanvasImageString, out var canvasImageString) &&
                canvasImageString is string byteString)
            {
                var isFromSnipQuery = query.TryGetValue(NavigationParams.IsBoundingBoxSnip, out var isSnipObj) && isSnipObj is true;
                var pendingSnip = _pendingBoundingBoxSnip;
                var isBoundingBoxReturn = isFromSnipQuery
                    && pendingSnip != null
                    && SourceBitmap != null
                    && SourceBitmap.Width == pendingSnip.SourceWidth
                    && SourceBitmap.Height == pendingSnip.SourceHeight;
                var textHandling = await promptForCanvasResultTextHandlingAsync(isBoundingBoxReturn);

                if (textHandling == CanvasResultTextHandling.Cancel)
                {
                    return;
                }

                if (isBoundingBoxReturn && pendingSnip != null)
                {
                    await BeginStitchingAsync(byteString, pendingSnip, textHandling == CanvasResultTextHandling.ResolveText);
                }
                else
                {
                    await ApplyCanvasResultAsync(byteString, textHandling == CanvasResultTextHandling.ResolveText);
                }
            }

            if (query.TryGetValue(NavigationParams.AppShareFileUri, out var imageUriFromAppShareParam) &&
                imageUriFromAppShareParam is string imageUri)
            {
                using var stream = await _fileService.GetFileStreamUsingExactUriAsync(imageUri);

                await LoadSourceBitmapUsingStream(stream, Path.GetFileName(imageUri));
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error applying canvas query attributes: {ex}");
            try
            {
                await _popupService.DisplayAlertAsync("Error", "Failed to load image into canvas.", "OK");
            }
            catch (Exception alertEx)
            {
                System.Diagnostics.Debug.WriteLine($"Error showing canvas load failure alert: {alertEx}");
            }
        }
        finally
        {
            if (!query.IsReadOnly)
            {
                // Workaround for https://github.com/dotnet/maui/issues/10294
                query.Clear();
            }
        }
    }

    private async Task ApplyCanvasResultAsync(string byteString, bool resolveTextLayers)
    {
        var resultBitmap = await Task.Run(async () =>
        {
            using var stream = await _imageService.GetStreamFromContentTypeStringAsync(byteString, CancellationToken.None);
            return stream == null ? null : SKBitmap.Decode(stream);
        });

        if (resultBitmap == null)
        {
            return;
        }

        var ownershipTransferred = false;
        try
        {
            var snapshotId = await pushSnapshotAsync("To Canvas", false);

            _pendingBoundingBoxSnip = null;
            PreserveZoomOnNextBitmapChange = SourceBitmap != null &&
                SourceBitmap.Width == resultBitmap.Width &&
                SourceBitmap.Height == resultBitmap.Height;
            replaceSourceBitmap(resultBitmap);
            ownershipTransferred = true;

            if (resolveTextLayers)
            {
                TextElements.Clear();
            }

            if (snapshotId != null)
            {
                insertSnapshotMarker(snapshotId, "To Canvas", false);
            }
        }
        finally
        {
            if (!ownershipTransferred)
            {
                resultBitmap.Dispose();
            }
        }
    }

    private async Task BeginStitchingAsync(string byteString, PendingBoundingBoxSnip pendingSnip, bool resolveTextLayers)
    {
        string? snapshotId = null;
        var committed = false;

        try
        {
            snapshotId = await pushSnapshotAsync("Stitch", false);

            var targetRect = getCanvasResultTargetRect(pendingSnip.BoundingBox, pendingSnip.BoundingBoxScale);
            var sourceCopy = SourceBitmap?.Copy();
            var edgeBlend = BoundingBoxEdgeBlend;

            var finalBitmap = await Task.Run(async () =>
            {
                var ownsSourceCopy = true;
                try
                {
                    using var stream = await _imageService.GetStreamFromContentTypeStringAsync(byteString, CancellationToken.None);
                    if (stream == null)
                    {
                        return null;
                    }

                    using var stitchBitmap = SKBitmap.Decode(stream);
                    if (stitchBitmap == null)
                    {
                        return null;
                    }

                    var stitched = _canvasBitmapService.StitchBitmapIntoSource(
                        sourceCopy,
                        stitchBitmap,
                        pendingSnip.BoundingBox,
                        pendingSnip.BoundingBoxScale,
                        edgeBlend);
                    if (ReferenceEquals(stitched, sourceCopy))
                    {
                        ownsSourceCopy = false;
                    }

                    return stitched;
                }
                finally
                {
                    if (ownsSourceCopy)
                    {
                        sourceCopy?.Dispose();
                    }
                }
            });

            if (finalBitmap == null)
            {
                return;
            }

            if (snapshotId != null)
            {
                insertSnapshotMarker(snapshotId, "Stitch", false);
            }

            committed = true;
            PreserveZoomOnNextBitmapChange = true;
            replaceSourceBitmap(finalBitmap);

            if (resolveTextLayers)
            {
                removeTextElementsIntersecting(targetRect);
            }
        }
        finally
        {
            if (!committed && snapshotId != null)
            {
                await deleteSnapshotSafelyAsync(snapshotId);
            }
        }
    }

    private async Task<CanvasResultTextHandling> promptForCanvasResultTextHandlingAsync(bool isBoundingBoxReturn)
    {
        if (TextElements.Count == 0)
        {
            return CanvasResultTextHandling.KeepEditable;
        }

        var resolveTextOption = isBoundingBoxReturn
            ? "Remove Text/Emoji From Area"
            : "Remove Text/Emoji";

        var keepTextOption = "Keep Text/Emoji for Reuse";

        var action = await _popupService.DisplayActionSheetAsync(
            "Text/Emoji is Present. Options:",
            "Cancel",
            null,
            resolveTextOption,
            keepTextOption);

        if (action == resolveTextOption)
        {
            return CanvasResultTextHandling.ResolveText;
        }

        if (action == keepTextOption)
        {
            return CanvasResultTextHandling.KeepEditable;
        }

        return CanvasResultTextHandling.Cancel;
    }

    private SKRect getCanvasResultTargetRect(SKRect boundingBox, double boundingBoxScale)
    {
        var sourceBitmap = SourceBitmap;
        if (sourceBitmap == null
            || boundingBoxScale <= 0d
            || boundingBox.Width <= 0f
            || boundingBox.Height <= 0f)
        {
            return sourceBitmap?.Info.Rect ?? SKRect.Empty;
        }

        return new SKRect(
            (float)(boundingBox.Left * boundingBoxScale),
            (float)(boundingBox.Top * boundingBoxScale),
            (float)(boundingBox.Right * boundingBoxScale),
            (float)(boundingBox.Bottom * boundingBoxScale));
    }

    private void removeTextElementsIntersecting(SKRect targetRect)
    {
        var overlappingTextElements = TextElements
            .Where(textElement => doRectsIntersect(TextElementLayoutHelper.GetAxisAlignedBounds(textElement), targetRect))
            .ToList();

        foreach (var textElement in overlappingTextElements)
        {
            TextElements.Remove(textElement);
        }
    }

    private static bool doRectsIntersect(SKRect left, SKRect right)
    {
        return !left.IsEmpty
            && !right.IsEmpty
            && left.Left < right.Right
            && left.Right > right.Left
            && left.Top < right.Bottom
            && left.Bottom > right.Top;
    }
}
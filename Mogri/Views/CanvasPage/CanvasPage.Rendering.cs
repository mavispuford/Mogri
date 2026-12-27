using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Models;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using System.Collections;

namespace Mogri.Views;

/// <summary>
/// Canvas page partial that paints the canvas surfaces and prepares rendered output for save workflows.
/// </summary>
public partial class CanvasPage
{
    // Page-level view state.
    private bool _isSaving;

    // Offscreen committed mask layer cache (sized to MaskCanvasView surface pixels).
    private SKBitmap? _committedMaskCacheBitmap;
    private SKImageInfo _committedMaskCacheInfo;
    private SKSizeI _committedMaskSourceSize;
    private bool _isCommittedMaskCacheDirty = true;
    private int _cachedMaskMaxOrder = int.MinValue;
    private readonly List<CanvasActionViewModel> _pendingAppendedMaskActions = new();

    // Cached bounding-box overlay paints.
    private SKPaint? _bboxOuterHaloPaint;
    private SKPaint? _bboxStrokePaint;
    private SKPathEffect? _bboxDashEffect;
    private SKPaint? _bboxGuideHaloPaint;
    private SKPaint? _bboxGuidePaint;
    private SKPaint? _bboxCrosshairHaloPaint;
    private SKPaint? _bboxCrosshairPaint;

    private void OnPaintSourceImageSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (Bitmap != null)
        {
            canvas.DrawBitmap(Bitmap, Bitmap.Info.Rect, e.Info.Rect, SKSamplingOptions.Default, null);
        }
    }

    private void OnPaintMaskSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (Bitmap == null)
        {
            return;
        }

        // Calculate scale to transform Image Coords -> View Coords
        // e.Info.Width is ViewPixels. Bitmap.Width is ImagePixels.
        // Scale = View / Image.
        var scale = (float)e.Info.Width / Bitmap.Width;

        if (_isSaving)
        {
            drawCommittedMaskActions(canvas, e.Info, scale, isSaving: true);
        }
        else
        {
            ensureCommittedMaskCache(e.Info);
            if (_committedMaskCacheBitmap != null)
            {
                canvas.DrawBitmap(_committedMaskCacheBitmap, 0, 0, SKSamplingOptions.Default, null);
            }
        }

        if (_currentLine != null && _currentLine.MaskEffect == MaskEffect.Erase)
        {
            canvas.Save();
            canvas.Scale(scale);
            _currentLine.Execute(canvas, e.Info, _isSaving);
            canvas.Restore();
        }
    }

    private void drawCommittedMaskActions(SKCanvas canvas, SKImageInfo surfaceInfo, float scale, bool isSaving)
    {
        if (CanvasActions == null)
        {
            return;
        }

        var virtualInfo = new SKImageInfo(Bitmap.Width, Bitmap.Height, surfaceInfo.ColorType, surfaceInfo.AlphaType);

        foreach (var canvasAction in CanvasActions
            .Where(canvasAction => canvasAction.CanvasActionType == CanvasActionType.Mask)
            .OrderBy(canvasAction => canvasAction.Order))
        {
            canvas.Save();
            canvas.Scale(scale);
            canvasAction.Execute(canvas, virtualInfo, isSaving);
            canvas.Restore();
        }
    }

    private void ensureCommittedMaskCache(SKImageInfo surfaceInfo)
    {
        if (surfaceInfo.Width <= 0 || surfaceInfo.Height <= 0 || Bitmap == null)
        {
            return;
        }

        var sourceSize = new SKSizeI(Bitmap.Width, Bitmap.Height);
        var needsReallocate = _committedMaskCacheBitmap == null
            || _committedMaskCacheInfo.Width != surfaceInfo.Width
            || _committedMaskCacheInfo.Height != surfaceInfo.Height
            || _committedMaskCacheInfo.ColorType != surfaceInfo.ColorType
            || _committedMaskCacheInfo.AlphaType != surfaceInfo.AlphaType
            || _committedMaskSourceSize != sourceSize;

        if (needsReallocate)
        {
            _committedMaskCacheBitmap?.Dispose();
            _committedMaskCacheBitmap = new SKBitmap(surfaceInfo);
            _committedMaskCacheInfo = surfaceInfo;
            _committedMaskSourceSize = sourceSize;
            _isCommittedMaskCacheDirty = true;
            _pendingAppendedMaskActions.Clear();
        }

        if (_committedMaskCacheBitmap == null)
        {
            return;
        }

        var scale = (float)surfaceInfo.Width / Bitmap.Width;
        var virtualInfo = new SKImageInfo(Bitmap.Width, Bitmap.Height, surfaceInfo.ColorType, surfaceInfo.AlphaType);

        if (_isCommittedMaskCacheDirty)
        {
            using var cacheCanvas = new SKCanvas(_committedMaskCacheBitmap);
            cacheCanvas.Clear(SKColors.Transparent);
            _cachedMaskMaxOrder = int.MinValue;
            _pendingAppendedMaskActions.Clear();

            if (CanvasActions != null)
            {
                foreach (var canvasAction in CanvasActions
                    .Where(canvasAction => canvasAction.CanvasActionType == CanvasActionType.Mask)
                    .OrderBy(canvasAction => canvasAction.Order))
                {
                    cacheCanvas.Save();
                    cacheCanvas.Scale(scale);
                    canvasAction.Execute(cacheCanvas, virtualInfo, isSaving: false);
                    cacheCanvas.Restore();

                    if (canvasAction.Order > _cachedMaskMaxOrder)
                    {
                        _cachedMaskMaxOrder = canvasAction.Order;
                    }
                }
            }

            _isCommittedMaskCacheDirty = false;
        }
        else if (_pendingAppendedMaskActions.Count > 0)
        {
            using var cacheCanvas = new SKCanvas(_committedMaskCacheBitmap);
            foreach (var canvasAction in _pendingAppendedMaskActions.OrderBy(action => action.Order))
            {
                cacheCanvas.Save();
                cacheCanvas.Scale(scale);
                canvasAction.Execute(cacheCanvas, virtualInfo, isSaving: false);
                cacheCanvas.Restore();

                if (canvasAction.Order > _cachedMaskMaxOrder)
                {
                    _cachedMaskMaxOrder = canvasAction.Order;
                }
            }

            _pendingAppendedMaskActions.Clear();
        }
    }

    private void invalidateCommittedMaskCache(bool disposeBitmap = false)
    {
        _isCommittedMaskCacheDirty = true;
        _cachedMaskMaxOrder = int.MinValue;
        _pendingAppendedMaskActions.Clear();

        if (disposeBitmap)
        {
            _committedMaskCacheBitmap?.Dispose();
            _committedMaskCacheBitmap = null;
            _committedMaskCacheInfo = default;
            _committedMaskSourceSize = default;
        }
    }

    private bool tryEnqueueAppendedMaskActions(IList newItems, int newStartingIndex)
    {
        if (_isCommittedMaskCacheDirty || _committedMaskCacheBitmap == null || CanvasActions == null)
        {
            return false;
        }

        if (newStartingIndex < 0 || newStartingIndex + newItems.Count < CanvasActions.Count)
        {
            return false;
        }

        var maskActionsToAppend = new List<CanvasActionViewModel>();
        foreach (var item in newItems)
        {
            if (item is CanvasActionViewModel { CanvasActionType: CanvasActionType.Mask } maskAction)
            {
                if (maskAction.Order < _cachedMaskMaxOrder)
                {
                    return false;
                }

                maskActionsToAppend.Add(maskAction);
            }
        }

        _pendingAppendedMaskActions.AddRange(maskActionsToAppend);
        return true;
    }

    private void ensureBoundingBoxPaints()
    {
        if (_bboxOuterHaloPaint != null)
        {
            return;
        }

        _bboxOuterHaloPaint = new SKPaint
        {
            Color = SKColors.Black.WithAlpha((byte)15),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 6,
        };
        _bboxStrokePaint = new SKPaint
        {
            Color = SKColors.White,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3,
        };
        _bboxDashEffect = SKPathEffect.CreateDash([8f, 6f], 0f);
        _bboxGuideHaloPaint = new SKPaint
        {
            Color = SKColors.Black.WithAlpha(110),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3f,
            IsAntialias = true,
            PathEffect = _bboxDashEffect,
        };
        _bboxGuidePaint = new SKPaint
        {
            Color = SKColors.White.WithAlpha(200),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true,
            PathEffect = _bboxDashEffect,
        };
        _bboxCrosshairHaloPaint = new SKPaint
        {
            Color = SKColors.Black.WithAlpha(110),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 3f,
            IsAntialias = true,
        };
        _bboxCrosshairPaint = new SKPaint
        {
            Color = SKColors.White.WithAlpha(200),
            Style = SKPaintStyle.Stroke,
            StrokeWidth = 1.5f,
            IsAntialias = true,
        };
    }

    private void disposeRenderingCaches()
    {
        invalidateCommittedMaskCache(disposeBitmap: true);

        _bboxOuterHaloPaint?.Dispose();
        _bboxOuterHaloPaint = null;
        _bboxStrokePaint?.Dispose();
        _bboxStrokePaint = null;
        _bboxGuideHaloPaint?.Dispose();
        _bboxGuideHaloPaint = null;
        _bboxGuidePaint?.Dispose();
        _bboxGuidePaint = null;
        _bboxCrosshairHaloPaint?.Dispose();
        _bboxCrosshairHaloPaint = null;
        _bboxCrosshairPaint?.Dispose();
        _bboxCrosshairPaint = null;
        _bboxDashEffect?.Dispose();
        _bboxDashEffect = null;
    }

    private void OnPaintTextSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (Bitmap == null || TextElements == null)
        {
            return;
        }

        var scale = (float)e.Info.Width / Bitmap.Width;
        var suppressNoiseDuringTextGesture = _textInteraction.IsSelectedTextGestureActive;

        foreach (var textElement in TextElements.OrderBy(textElement => textElement.Order))
        {
            CanvasTextRenderer.DrawTextElement(
                canvas,
                textElement,
                scale,
                suppressNoiseDuringTextGesture);
        }
    }

    private void OnPaintTemporarySurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        float scale = 1f;
        if (Bitmap != null)
        {
            scale = (float)e.Info.Width / Bitmap.Width;
        }

        if (_currentLine != null && _currentLine.MaskEffect == MaskEffect.Paint)
        {
            canvas.Save();
            canvas.Scale(scale);
            _currentLine.Execute(canvas, e.Info, _isSaving);
            canvas.Restore();
        }

        if (_segmentationLine != null)
        {
            canvas.Save();
            canvas.Scale(scale);
            _segmentationLine.Execute(canvas, e.Info, _isSaving);
            canvas.Restore();
        }

        drawSelectedTextOutline(canvas, scale);

        if (ShowBoundingBox)
        {
            ensureBoundingBoxPaints();
            canvas.DrawRect(BoundingBox, _bboxOuterHaloPaint!);
            canvas.DrawRect(BoundingBox, _bboxStrokePaint!);

            if (BoundingBoxEdgeBlend > 0d && BoundingBox.Width > 0f && BoundingBox.Height > 0f)
            {
                var hasBitmapScale = Bitmap != null && BoundingBoxScale > 0d;
                var canvasWidth = hasBitmapScale
                    ? (float)(Bitmap!.Width / BoundingBoxScale)
                    : e.Info.Width;
                var canvasHeight = hasBitmapScale
                    ? (float)(Bitmap!.Height / BoundingBoxScale)
                    : e.Info.Height;
                var edgeTolerance = hasBitmapScale
                    ? (float)(0.5d / BoundingBoxScale)
                    : 0.5f;

                var blendInfo = BoundingBoxBlendHelper.CalculateBlendInfo(
                    BoundingBox,
                    canvasWidth,
                    canvasHeight,
                    BoundingBoxEdgeBlend,
                    edgeTolerance);

                if (blendInfo.HasFeather)
                {
                    if (blendInfo.InnerCoreRect.Width > 1f && blendInfo.InnerCoreRect.Height > 1f)
                    {
                        canvas.DrawRect(blendInfo.InnerCoreRect, _bboxGuideHaloPaint!);
                        canvas.DrawRect(blendInfo.InnerCoreRect, _bboxGuidePaint!);
                    }
                    else if (blendInfo.InnerCoreRect.Width > 1f || blendInfo.InnerCoreRect.Height > 1f)
                    {
                        var isHorizontal = blendInfo.InnerCoreRect.Width > 1f;
                        var startPoint = isHorizontal
                            ? new SKPoint(blendInfo.InnerCoreRect.Left, blendInfo.InnerCoreRect.MidY)
                            : new SKPoint(blendInfo.InnerCoreRect.MidX, blendInfo.InnerCoreRect.Top);
                        var endPoint = isHorizontal
                            ? new SKPoint(blendInfo.InnerCoreRect.Right, blendInfo.InnerCoreRect.MidY)
                            : new SKPoint(blendInfo.InnerCoreRect.MidX, blendInfo.InnerCoreRect.Bottom);

                        canvas.DrawLine(startPoint, endPoint, _bboxGuideHaloPaint!);
                        canvas.DrawLine(startPoint, endPoint, _bboxGuidePaint!);
                    }
                    else
                    {
                        const float crosshairHalfSize = 6f;
                        var cx = blendInfo.InnerCoreRect.MidX;
                        var cy = blendInfo.InnerCoreRect.MidY;

                        canvas.DrawLine(cx - crosshairHalfSize, cy, cx + crosshairHalfSize, cy, _bboxCrosshairHaloPaint!);
                        canvas.DrawLine(cx, cy - crosshairHalfSize, cx, cy + crosshairHalfSize, _bboxCrosshairHaloPaint!);
                        canvas.DrawLine(cx - crosshairHalfSize, cy, cx + crosshairHalfSize, cy, _bboxCrosshairPaint!);
                        canvas.DrawLine(cx, cy - crosshairHalfSize, cx, cy + crosshairHalfSize, _bboxCrosshairPaint!);
                    }
                }
            }
        }
    }

    private void OnPaintSegmentationImageSurface(object? sender, SKPaintSurfaceEventArgs e)
    {
        var canvas = e.Surface.Canvas;
        canvas.Clear(SKColors.Transparent);

        if (SegmentationBitmap != null)
        {
            canvas.DrawBitmap(SegmentationBitmap, SegmentationBitmap.Info.Rect, e.Info.Rect, SKSamplingOptions.Default, null);
        }
    }

    private void drawSelectedTextOutline(SKCanvas canvas, float canvasScale)
    {
        var selectedTextElement = _textInteraction.SelectedTextElement;

        if (selectedTextElement == null
            || CurrentTool?.Type != ToolType.Text
            || TextElements == null
            || !TextElements.Contains(selectedTextElement)
            || string.IsNullOrWhiteSpace(selectedTextElement.Text))
        {
            return;
        }

        CanvasTextRenderer.DrawSelectionOutline(
            canvas,
            selectedTextElement,
            canvasScale,
            TextSelectionPadding,
            TextSelectionCornerRadius,
            TextSelectionShadowStroke,
            TextSelectionStroke);
    }

    private async Task PrepareForSaving(IAsyncRelayCommand? callbackCommand)
    {
        if (callbackCommand == null)
        {
            return;
        }

        _isSaving = true;

        try
        {
            var result = new CanvasCaptureResult();

            if (Bitmap != null && TextElements is { Count: > 0 })
            {
                var sourceCopy = Bitmap.Copy();
                if (sourceCopy != null)
                {
                    var textSnapshots = TextElements
                        .Select(textElement => new TextElementViewModel(textElement.Id, textElement.Order, textElement.BaseFontSize)
                        {
                            Text = textElement.Text,
                            X = textElement.X,
                            Y = textElement.Y,
                            Scale = textElement.Scale,
                            ScaleXMultiplier = textElement.ScaleXMultiplier,
                            ScaleYMultiplier = textElement.ScaleYMultiplier,
                            Rotation = textElement.Rotation,
                            Color = textElement.Color,
                            Alpha = textElement.Alpha,
                            Noise = textElement.Noise
                        })
                        .ToList();

                    result.PreparedSourceBitmap = await Task.Run(() =>
                    {
                        using (sourceCopy)
                        {
                            return CanvasTextRenderer.PrepareSourceBitmapWithText(sourceCopy, textSnapshots);
                        }
                    });
                }
            }

            await callbackCommand.ExecuteAsync(result);
        }
        finally
        {
            _isSaving = false;
        }
    }
}
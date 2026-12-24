using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Models;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace Mogri.Views;

/// <summary>
/// Canvas page partial that paints the canvas surfaces and prepares rendered output for save workflows.
/// </summary>
public partial class CanvasPage
{
    // Page-level view state.
    private bool _isSaving;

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

        if (CanvasActions != null)
        {
            foreach (var canvasAction in CanvasActions
                .Where(canvasAction => canvasAction.CanvasActionType == CanvasActionType.Mask)
                .OrderBy(canvasAction => canvasAction.Order))
            {
                canvas.Save();
                canvas.Scale(scale);

                var virtualInfo = new SKImageInfo(Bitmap.Width, Bitmap.Height, e.Info.ColorType, e.Info.AlphaType);
                canvasAction.Execute(canvas, virtualInfo, _isSaving);

                canvas.Restore();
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
            using var outerHaloPaint = new SKPaint
            {
                Color = SKColors.Black.WithAlpha((byte)15),
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 6,
            };
            canvas.DrawRect(BoundingBox, outerHaloPaint);

            using var boxPaint = new SKPaint
            {
                Color = SKColors.White,
                Style = SKPaintStyle.Stroke,
                StrokeWidth = 3,
            };
            canvas.DrawRect(BoundingBox, boxPaint);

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
                        using var dashEffect = SKPathEffect.CreateDash([8f, 6f], 0f);
                        using var guideHaloPaint = new SKPaint
                        {
                            Color = SKColors.Black.WithAlpha(110),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 3f,
                            IsAntialias = true,
                            PathEffect = dashEffect,
                        };
                        canvas.DrawRect(blendInfo.InnerCoreRect, guideHaloPaint);

                        using var guidePaint = new SKPaint
                        {
                            Color = SKColors.White.WithAlpha(200),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 1.5f,
                            IsAntialias = true,
                            PathEffect = dashEffect,
                        };
                        canvas.DrawRect(blendInfo.InnerCoreRect, guidePaint);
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

                        using var dashEffect = SKPathEffect.CreateDash([8f, 6f], 0f);
                        using var guideHaloPaint = new SKPaint
                        {
                            Color = SKColors.Black.WithAlpha(110),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 3f,
                            IsAntialias = true,
                            PathEffect = dashEffect,
                        };
                        canvas.DrawLine(startPoint, endPoint, guideHaloPaint);

                        using var guidePaint = new SKPaint
                        {
                            Color = SKColors.White.WithAlpha(200),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 1.5f,
                            IsAntialias = true,
                            PathEffect = dashEffect,
                        };
                        canvas.DrawLine(startPoint, endPoint, guidePaint);
                    }
                    else
                    {
                        const float crosshairHalfSize = 6f;
                        var cx = blendInfo.InnerCoreRect.MidX;
                        var cy = blendInfo.InnerCoreRect.MidY;

                        using var crosshairHaloPaint = new SKPaint
                        {
                            Color = SKColors.Black.WithAlpha(110),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 3f,
                            IsAntialias = true,
                        };
                        canvas.DrawLine(cx - crosshairHalfSize, cy, cx + crosshairHalfSize, cy, crosshairHaloPaint);
                        canvas.DrawLine(cx, cy - crosshairHalfSize, cx, cy + crosshairHalfSize, crosshairHaloPaint);

                        using var crosshairPaint = new SKPaint
                        {
                            Color = SKColors.White.WithAlpha(200),
                            Style = SKPaintStyle.Stroke,
                            StrokeWidth = 1.5f,
                            IsAntialias = true,
                        };
                        canvas.DrawLine(cx - crosshairHalfSize, cy, cx + crosshairHalfSize, cy, crosshairPaint);
                        canvas.DrawLine(cx, cy - crosshairHalfSize, cx, cy + crosshairHalfSize, crosshairPaint);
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
                result.PreparedSourceBitmap = CanvasTextRenderer.PrepareSourceBitmapWithText(Bitmap, TextElements);
            }

            await callbackCommand.ExecuteAsync(result);
        }
        finally
        {
            _isSaving = false;
        }
    }
}
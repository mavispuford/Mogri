using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

namespace Mogri.Services;

/// <summary>
/// Renders canvas-action-driven workflow layers and patch masks without UI dependencies.
/// </summary>
public sealed class CanvasActionBitmapService : ICanvasActionBitmapService
{
    public SKBitmap CreateRenderedLayer(IEnumerable<ICanvasRenderAction>? actions, int width, int height)
    {
        var bitmap = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);

        using (var canvas = new SKCanvas(bitmap))
        {
            canvas.Clear(SKColors.Transparent);

            // Render all actions with isSaving=true to ensure high-fidelity export output.
            var info = new SKImageInfo(width, height);

            foreach (var action in actions ?? Enumerable.Empty<ICanvasRenderAction>())
            {
                action.Execute(canvas, info, true);
            }
        }

        return bitmap;
    }

    public SKBitmap? CreatePatchMask(IEnumerable<ICanvasRenderAction>? actions, int width, int height, bool useLastOnly)
    {
        var maskActions = (actions ?? Enumerable.Empty<ICanvasRenderAction>())
            .Where(action => action is ICanvasMaskStrokeAction or ICanvasBitmapMaskAction)
            .ToList();

        if (maskActions.Count == 0)
        {
            return null;
        }

        IEnumerable<ICanvasRenderAction> actionsToRender;
        if (useLastOnly)
        {
            var lastAdditiveIndex = maskActions.FindLastIndex(action =>
                action is ICanvasBitmapMaskAction { Bitmap: not null } ||
                action is ICanvasMaskStrokeAction { AddsToMask: true });

            if (lastAdditiveIndex < 0)
            {
                return null;
            }

            // Include trailing erase strokes applied after the last additive mask so erased regions stay excluded.
            actionsToRender = maskActions.Skip(lastAdditiveIndex);
        }
        else
        {
            actionsToRender = maskActions;
        }

        var mask = new SKBitmap(width, height, SKColorType.Rgba8888, SKAlphaType.Premul);

        using (var canvas = new SKCanvas(mask))
        {
            // Background is black (keep original)
            canvas.Clear(SKColors.Black);

            foreach (var action in actionsToRender)
            {
                switch (action)
                {
                    case ICanvasMaskStrokeAction strokeAction:
                        DrawMaskStroke(canvas, strokeAction);
                        break;
                    case ICanvasBitmapMaskAction bitmapMaskAction when bitmapMaskAction.Bitmap != null:
                        DrawBitmapMask(canvas, bitmapMaskAction.Bitmap, width, height);
                        break;
                }
            }
        }

        if (!hasMaskPixels(mask))
        {
            mask.Dispose();
            return null;
        }

        return mask;
    }

    private static bool hasMaskPixels(SKBitmap mask)
    {
        ReadOnlySpan<byte> pixels = mask.GetPixelSpan();
        for (var i = 0; i + 3 < pixels.Length; i += 4)
        {
            if (pixels[i] > 0 || pixels[i + 1] > 0 || pixels[i + 2] > 0)
            {
                return true;
            }
        }

        return false;
    }

    private static void DrawMaskStroke(SKCanvas canvas, ICanvasMaskStrokeAction strokeAction)
    {
        using var paint = new SKPaint
        {
            Style = SKPaintStyle.Stroke,
            StrokeWidth = strokeAction.BrushSize,
            StrokeCap = SKStrokeCap.Round,
            StrokeJoin = SKStrokeJoin.Round,
            IsAntialias = true
        };

        if (strokeAction.AddsToMask)
        {
            paint.BlendMode = SKBlendMode.SrcOver;
            paint.Color = SKColors.White;
        }
        else
        {
            paint.BlendMode = SKBlendMode.Src;
            paint.Color = SKColors.Black;
        }

        using var path = MaskStrokePathHelper.BuildStrokePath(strokeAction.Points);
        if (path == null)
        {
            return;
        }

        canvas.DrawPath(path, paint);
    }

    private static void DrawBitmapMask(SKCanvas canvas, SKBitmap bitmap, int width, int height)
    {
        using var colorFilter = SKColorFilter.CreateBlendMode(SKColors.White, SKBlendMode.SrcIn);
        using var paint = new SKPaint
        {
            ColorFilter = colorFilter
        };

        canvas.DrawBitmap(bitmap, new SKRect(0, 0, width, height), SKSamplingOptions.Default, paint);
    }
}
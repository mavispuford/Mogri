using CommunityToolkit.Maui.Core.Extensions;
using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

namespace Mogri.ViewModels;

public partial class MaskLineViewModel : PaintActionViewModel, ICanvasMaskStrokeAction
{
    [ObservableProperty]
    public partial float BrushSize { get; set; }

    public float TouchScale { get; set; } = 1f;

    public List<SKPoint> Path { get; set; } = new();
    public MaskEffect MaskEffect { get; set; }

    bool ICanvasMaskStrokeAction.AddsToMask => MaskEffect == MaskEffect.Paint;

    IReadOnlyList<SKPoint> ICanvasMaskStrokeAction.Points => Path;

    public override void Execute(SKCanvas canvas, SKImageInfo imageInfo, bool isSaving)
    {
        using var paint = new SKPaint
        {
            IsAntialias = false,
            Style = SKPaintStyle.Stroke,
            StrokeWidth = BrushSize,
            StrokeCap = SKStrokeCap.Round,
            StrokeMiter = 0,
            StrokeJoin = SKStrokeJoin.Round,
        };

        if (MaskEffect == MaskEffect.Paint)
        {
            paint.BlendMode = SKBlendMode.SrcOver;

            paint.Color = _paintColor;
        }
        else
        {
            paint.BlendMode = SKBlendMode.Src;

            paint.Color = SKColors.Transparent;
        }

        using var path = MaskStrokePathHelper.BuildStrokePath(Path);
        if (path == null)
        {
            return;
        }

        if (MaskEffect == MaskEffect.Paint)
        {
            // PRIORITY 1: Visual Fallback for Low Alpha (Only when NOT saving)
            // If the alpha is very low, we show the hatch pattern so the user can see where they are drawing.
            // But if we are saving (Exporting), we skip this validation so the actual noise/color is rendered.
            if (!isSaving && Alpha <= 0.1f && _bitmapShader != null)
            {
                paint.Shader = _bitmapShader;
                paint.Color = SKColors.White; // Full opacity for the hatch pattern lines
            }
            // PRIORITY 2: Noise Shader (If enabled)
            // Used for saving OR if alpha is high enough to be visible.
            else if (Noise > 0 && _noiseShader != null)
            {
                // Use the cached Noise shader (created in PaintActionViewModel.UpdateShaders)
                paint.Shader = _noiseShader;
            }
            else
            {
                paint.Shader = null;
            }
        }
        else
        {
            paint.Shader = null;
        }

        canvas.DrawPath(path, paint);
    }

    public override CanvasActionViewModel Clone()
    {
        return new MaskLineViewModel
        {
            CanvasActionType = CanvasActionType,
            Order = Order,
            Alpha = Alpha,
            BrushSize = BrushSize,
            Color = Color,
            Noise = Noise,
            MaskEffect = MaskEffect,
            TouchScale = TouchScale,
            Path = new List<SKPoint>(Path)
        };
    }
}

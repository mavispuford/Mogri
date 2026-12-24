using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;
using SkiaSharp.Views.Maui;
using System.Text.Json.Serialization;

namespace Mogri.ViewModels;

/// <summary>
/// Canvas action view model representing a bitmap-backed segmentation mask layer.
/// </summary>
public partial class SegmentationMaskViewModel : PaintActionViewModel, ICanvasBitmapMaskAction
{
    [ObservableProperty]
    [property: JsonIgnore]
    public partial SKBitmap? Bitmap { get; set; }

    partial void OnBitmapChanged(SKBitmap? oldValue, SKBitmap? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            oldValue?.Dispose();
        }
    }

    public byte[]? BitmapBytes
    {
        get
        {
            using var data = Bitmap?.Encode(SKEncodedImageFormat.Png, 100);
            return data?.ToArray();
        }
        set
        {
            if (value != null)
                Bitmap = SKBitmap.Decode(value);
        }
    }

    public override void Execute(SKCanvas canvas, SKImageInfo imageInfo, bool isSaving)
    {
        if (Bitmap != null)
        {
            using var paint = new SKPaint();

            canvas.SaveLayer(paint);

            // Draw to fill the full target area (which should be the Image Bounds provided by the caller)
            // Use Linear sampling to smooth the mask edges if scaling is involved
            using var image = SKImage.FromBitmap(Bitmap);
            canvas.DrawImage(image, Bitmap.Info.Rect, imageInfo.Rect, new SKSamplingOptions(SKFilterMode.Linear), paint);

            paint.BlendMode = SKBlendMode.SrcIn;

            // Use hatch pattern for low alpha visibility (Visual only, NOT when saving)
            if (!isSaving && Alpha <= 0.1f && _bitmapShader != null)
            {
                paint.Shader = _bitmapShader;
                paint.Color = SKColors.White;
            }
            else if (Noise > 0 && _noiseShader != null)
            {
                paint.Shader = _noiseShader;
                paint.Color = SKColors.White.WithAlpha((byte)(Alpha * 255));
            }
            // Fallback: Use the noise shader if configured (even when saving/exporting)
            else
            {
                paint.Shader = null;
                paint.Color = Color.ToSKColor().WithAlpha((byte)(Alpha * 255));
            }

            canvas.DrawPaint(paint);

            canvas.Restore();
        }
    }

    public override CanvasActionViewModel Clone()
    {
        return new SegmentationMaskViewModel
        {
            CanvasActionType = CanvasActionType,
            Order = Order,
            Color = Color,
            Alpha = Alpha,
            Noise = Noise,
            Bitmap = Bitmap?.Copy()
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Bitmap = null;
        }

        base.Dispose(disposing);
    }
}

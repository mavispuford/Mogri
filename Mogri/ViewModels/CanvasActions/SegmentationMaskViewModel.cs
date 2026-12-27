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
    private readonly object _renderLock = new();
    private SKImage? _cachedImage;

    [ObservableProperty]
    [property: JsonIgnore]
    public partial SKBitmap? Bitmap { get; set; }

    partial void OnBitmapChanged(SKBitmap? oldValue, SKBitmap? newValue)
    {
        if (!ReferenceEquals(oldValue, newValue))
        {
            lock (_renderLock)
            {
                _cachedImage?.Dispose();
                _cachedImage = null;
                oldValue?.Dispose();
            }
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
        lock (_renderLock)
        {
            if (Bitmap == null)
            {
                return;
            }

            var image = _cachedImage ??= SKImage.FromBitmap(Bitmap);
            if (image == null)
            {
                return;
            }

            var useHatchShader = !isSaving && Alpha <= 0.1f && _bitmapShader != null;
            var useNoiseShader = !useHatchShader && Noise > 0 && _noiseShader != null;
            var sampling = new SKSamplingOptions(SKFilterMode.Linear);

            if (!useHatchShader && !useNoiseShader)
            {
                // Avoid SaveLayer when applying a solid tint.
                using var colorFilter = SKColorFilter.CreateBlendMode(Color.ToSKColor().WithAlpha((byte)(Alpha * 255)), SKBlendMode.SrcIn);
                using var tintPaint = new SKPaint
                {
                    ColorFilter = colorFilter
                };
                canvas.DrawImage(image, Bitmap.Info.Rect, imageInfo.Rect, sampling, tintPaint);
                return;
            }

            using var paint = new SKPaint();
            canvas.SaveLayer(paint);

            // Draw to fill the full target area (which should be the Image Bounds provided by the caller)
            // Use Linear sampling to smooth the mask edges if scaling is involved
            canvas.DrawImage(image, Bitmap.Info.Rect, imageInfo.Rect, sampling, paint);

            paint.BlendMode = SKBlendMode.SrcIn;

            // Use hatch pattern for low alpha visibility (Visual only, NOT when saving)
            if (useHatchShader)
            {
                paint.Shader = _bitmapShader;
                paint.Color = SKColors.White;
            }
            else
            {
                paint.Shader = _noiseShader;
                paint.Color = SKColors.White.WithAlpha((byte)(Alpha * 255));
            }

            canvas.DrawPaint(paint);

            canvas.Restore();
        }
    }

    public override CanvasActionViewModel Clone()
    {
        SKBitmap? clonedBitmap;
        lock (_renderLock)
        {
            clonedBitmap = Bitmap?.Copy();
        }

        return new SegmentationMaskViewModel
        {
            CanvasActionType = CanvasActionType,
            Order = Order,
            Color = Color,
            Alpha = Alpha,
            Noise = Noise,
            Bitmap = clonedBitmap
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_renderLock)
            {
                _cachedImage?.Dispose();
                _cachedImage = null;
                Bitmap = null;
            }
        }

        base.Dispose(disposing);
    }
}

using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Maui.Core.Extensions;
using Mogri.Helpers;
using SkiaSharp;

namespace Mogri.ViewModels;

/// <summary>
/// Base view model for paint-like canvas actions that own cached SkiaSharp shaders.
/// </summary>
public abstract partial class PaintActionViewModel : CanvasActionViewModel, IDisposable
{
    // Shared shaders and paint color for paint-like canvas actions
    protected SKShader? _bitmapShader;
    protected SKShader? _noiseShader;
    protected SKColor _paintColor;
    private bool _disposed;

    [ObservableProperty]
    public partial float Alpha { get; set; }

    [ObservableProperty]
    public partial Color Color { get; set; } = Colors.Transparent;

    [ObservableProperty]
    public partial double Noise { get; set; }

    partial void OnColorChanged(Color value)
    {
        UpdateShaders();
    }

    partial void OnAlphaChanged(float value)
    {
        UpdateShaders();
    }

    partial void OnNoiseChanged(double value)
    {
        UpdateShaders();
    }

    protected void UpdateShaders()
    {
        if (_disposed || Color == null || Alpha < 0 || Alpha > 1)
        {
            return;
        }

        _paintColor = new SKColor(
            Color.GetByteRed(),
            Color.GetByteGreen(),
            Color.GetByteBlue(),
            Convert.ToByte((int)Math.Max(1, Alpha * 255)));

        var previousBitmapShader = _bitmapShader;
        _bitmapShader = Alpha <= 0.1f
            ? MaskHelper.CreateMaskBitmapShaderLines(_paintColor)
            : null;
        previousBitmapShader?.Dispose();

        var previousNoiseShader = _noiseShader;
        _noiseShader = Noise > 0
            ? NoiseShaderHelper.CreateNoiseShader(_paintColor, Noise)
            : null;
        previousNoiseShader?.Dispose();
    }

    public void Dispose()
    {
        Dispose(true);
        GC.SuppressFinalize(this);
    }

    protected virtual void Dispose(bool disposing)
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;

        if (disposing)
        {
            var previousBitmapShader = _bitmapShader;
            _bitmapShader = null;
            previousBitmapShader?.Dispose();

            var previousNoiseShader = _noiseShader;
            _noiseShader = null;
            previousNoiseShader?.Dispose();
        }
    }
}

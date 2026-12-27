using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

namespace Mogri.ViewModels;

public partial class MaskLineViewModel : PaintActionViewModel, ICanvasMaskStrokeAction
{
    private readonly object _renderLock = new();
    private SKPath? _cachedPath;
    private SKPathBuilder? _prefixPathBuilder;
    private List<SKPoint>? _cachedPathListRef;
    private int _cachedPointCount;
    private int _bakedPrefixPointCount;

    [ObservableProperty]
    public partial float BrushSize { get; set; }

    public float TouchScale { get; set; } = 1f;

    public List<SKPoint> Path { get; set; } = new();
    public MaskEffect MaskEffect { get; set; }

    bool ICanvasMaskStrokeAction.AddsToMask => MaskEffect == MaskEffect.Paint;

    IReadOnlyList<SKPoint> ICanvasMaskStrokeAction.Points => Path;

    public override void Execute(SKCanvas canvas, SKImageInfo imageInfo, bool isSaving)
    {
        lock (_renderLock)
        {
            var path = getOrBuildStrokePath();
            if (path == null)
            {
                return;
            }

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
    }

    /// <summary>
    /// Materializes the final stroke path and releases the incremental builder used during live drawing.
    /// </summary>
    public void FinalizePath()
    {
        lock (_renderLock)
        {
            _ = getOrBuildStrokePath();
            _prefixPathBuilder?.Dispose();
            _prefixPathBuilder = null;
            _bakedPrefixPointCount = 0;
        }
    }

    private SKPath? getOrBuildStrokePath()
    {
        var points = Path;
        if (points == null || points.Count == 0)
        {
            resetPathCache();
            return null;
        }

        if (ReferenceEquals(_cachedPathListRef, points) && _cachedPointCount == points.Count && _cachedPath != null)
        {
            return _cachedPath;
        }

        if (!ReferenceEquals(_cachedPathListRef, points) || points.Count < _bakedPrefixPointCount)
        {
            _prefixPathBuilder?.Dispose();
            _prefixPathBuilder = null;
            _bakedPrefixPointCount = 0;
            _cachedPathListRef = points;
        }

        SKPath? nextPath;
        if (points.Count <= 2)
        {
            nextPath = MaskStrokePathHelper.BuildStrokePath(points);
        }
        else
        {
            if (_prefixPathBuilder == null)
            {
                _prefixPathBuilder = new SKPathBuilder();
                _prefixPathBuilder.MoveTo(points[0]);
                _bakedPrefixPointCount = 1;
            }

            // Append newly finalized midpoint quadratic segments in O(1) per added point.
            for (var i = _bakedPrefixPointCount; i < points.Count - 1; i++)
            {
                var current = points[i];
                var next = points[i + 1];
                var midPoint = new SKPoint((current.X + next.X) / 2f, (current.Y + next.Y) / 2f);
                _prefixPathBuilder.QuadTo(current, midPoint);
            }

            _bakedPrefixPointCount = points.Count - 1;

            // Emit a single contiguous path so semi-transparent strokes never double-blend at joins.
            using var prefixSnapshot = _prefixPathBuilder.Snapshot();
            using var finalBuilder = new SKPathBuilder(prefixSnapshot);
            finalBuilder.LineTo(points[^1]);
            nextPath = finalBuilder.Detach();
        }

        _cachedPath?.Dispose();
        _cachedPath = nextPath;
        _cachedPointCount = points.Count;
        return _cachedPath;
    }

    private void resetPathCache()
    {
        _cachedPath?.Dispose();
        _cachedPath = null;
        _prefixPathBuilder?.Dispose();
        _prefixPathBuilder = null;
        _cachedPathListRef = null;
        _cachedPointCount = 0;
        _bakedPrefixPointCount = 0;
    }

    public override CanvasActionViewModel Clone()
    {
        List<SKPoint> clonedPoints;
        lock (_renderLock)
        {
            clonedPoints = new List<SKPoint>(Path);
        }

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
            Path = clonedPoints
        };
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            lock (_renderLock)
            {
                resetPathCache();
            }
        }

        base.Dispose(disposing);
    }
}

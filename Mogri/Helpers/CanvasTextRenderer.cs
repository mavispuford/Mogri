using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace Mogri.Helpers;

/// <summary>
/// Provides canvas text rendering helpers using cached shaped text layouts, cached noise shaders, and selection chrome.
/// </summary>
public static class CanvasTextRenderer
{
    private const int MaxColorNoiseShaders = 16;
    private const int MaxNeutralNoiseShaders = 8;

    private static readonly ShaderLruCache<ColorNoiseShaderKey> ColorNoiseShaderCache = new(MaxColorNoiseShaders);
    private static readonly ShaderLruCache<int> NeutralNoiseShaderCache = new(MaxNeutralNoiseShaders);

    private readonly record struct ColorNoiseShaderKey(byte R, byte G, byte B, int QuantizedStrength);

    private sealed class RefCountedShader(SKShader shader)
    {
        private int _refCount = 1;

        public SKShader Shader { get; } = shader;

        public bool TryAcquire()
        {
            while (true)
            {
                var current = Volatile.Read(ref _refCount);
                if (current == 0)
                {
                    return false;
                }

                if (Interlocked.CompareExchange(ref _refCount, current + 1, current) == current)
                {
                    return true;
                }
            }
        }

        public void Release()
        {
            if (Interlocked.Decrement(ref _refCount) == 0)
            {
                Shader.Dispose();
            }
        }
    }

    private readonly struct ShaderLease(RefCountedShader? entry) : IDisposable
    {
        public SKShader? Shader => entry?.Shader;

        public void Dispose()
        {
            entry?.Release();
        }
    }

    private sealed class ShaderLruCache<TKey>(int maxEntries) where TKey : notnull
    {
        private sealed record CacheNode(TKey Key, RefCountedShader Shader);

        private readonly object _lock = new();
        private readonly Dictionary<TKey, LinkedListNode<CacheNode>> _entries = new();
        private readonly LinkedList<CacheNode> _lru = new();

        public ShaderLease AcquireOrCreate(TKey key, Func<SKShader?> factory)
        {
            lock (_lock)
            {
                if (_entries.TryGetValue(key, out var existing) && existing.Value.Shader.TryAcquire())
                {
                    _lru.Remove(existing);
                    _lru.AddFirst(existing);
                    return new ShaderLease(existing.Value.Shader);
                }
            }

            var created = factory();
            if (created == null)
            {
                return new ShaderLease(null);
            }

            var refCounted = new RefCountedShader(created);
            RefCountedShader? evicted = null;

            lock (_lock)
            {
                if (_entries.TryGetValue(key, out var existing) && existing.Value.Shader.TryAcquire())
                {
                    _lru.Remove(existing);
                    _lru.AddFirst(existing);
                    refCounted.Release();
                    return new ShaderLease(existing.Value.Shader);
                }

                refCounted.TryAcquire();
                var node = new LinkedListNode<CacheNode>(new CacheNode(key, refCounted));
                _lru.AddFirst(node);
                _entries[key] = node;

                if (_entries.Count > maxEntries && _lru.Last != null)
                {
                    var last = _lru.Last;
                    _lru.RemoveLast();
                    _entries.Remove(last.Value.Key);
                    evicted = last.Value.Shader;
                }
            }

            evicted?.Release();
            return new ShaderLease(refCounted);
        }
    }

    public static void DrawSelectionOutline(
        SKCanvas canvas,
        TextElementViewModel textElement,
        float canvasScale,
        float textSelectionPadding,
        float textSelectionCornerRadius,
        float textSelectionShadowStroke,
        float textSelectionStroke)
    {
        var bounds = TextElementLayoutHelper.GetTextBoundsWithFallback(textElement.Text, textElement.BaseFontSize);
        if (bounds.IsEmpty)
        {
            return;
        }

        var selectionBounds = CanvasTextGeometryHelper.GetInflatedBounds(bounds, textSelectionPadding);

        canvas.Save();

        if (canvasScale != 1f)
        {
            canvas.Scale(canvasScale);
        }

        canvas.Translate(textElement.X, textElement.Y);
        canvas.RotateDegrees(textElement.Rotation);
        canvas.Scale(textElement.Scale * textElement.ScaleXMultiplier, textElement.Scale * textElement.ScaleYMultiplier);
        canvas.Translate(-bounds.MidX, -bounds.MidY);

        using var shadowPaint = new SKPaint
        {
            Color = SKColors.Black.WithAlpha(96),
            IsAntialias = true,
            StrokeWidth = textSelectionShadowStroke,
            Style = SKPaintStyle.Stroke
        };
        using var outlinePaint = new SKPaint
        {
            Color = SKColors.White.WithAlpha(235),
            IsAntialias = true,
            StrokeWidth = textSelectionStroke,
            Style = SKPaintStyle.Stroke
        };

        canvas.DrawRoundRect(selectionBounds, textSelectionCornerRadius, textSelectionCornerRadius, shadowPaint);
        canvas.DrawRoundRect(selectionBounds, textSelectionCornerRadius, textSelectionCornerRadius, outlinePaint);

        canvas.Restore();
    }

    public static void DrawTextElement(SKCanvas canvas, TextElementViewModel textElement, float canvasScale = 1f, bool suppressNoise = false)
    {
        if (string.IsNullOrEmpty(textElement.Text))
        {
            return;
        }

        using var layoutLease = TextElementLayoutHelper.AcquireShapedTextLayout(textElement.Text, textElement.BaseFontSize);
        var layout = layoutLease.Layout;
        if (layout == null || layout.Runs.Count == 0)
        {
            return;
        }

        var bounds = layout.CombinedBounds;

        canvas.Save();

        if (canvasScale != 1f)
        {
            canvas.Scale(canvasScale);
        }

        canvas.Translate(textElement.X, textElement.Y);
        canvas.RotateDegrees(textElement.Rotation);
        canvas.Scale(textElement.Scale * textElement.ScaleXMultiplier, textElement.Scale * textElement.ScaleYMultiplier);
        canvas.Translate(-bounds.MidX, -bounds.MidY);

        drawShapedLayout(canvas, layout, textElement.Color, textElement.Alpha, textElement.Noise, suppressNoise);

        canvas.Restore();
    }

    public static SKBitmap PrepareSourceBitmapWithText(SKBitmap sourceBitmap, IEnumerable<TextElementViewModel> textElements)
    {
        var info = new SKImageInfo(sourceBitmap.Width, sourceBitmap.Height, sourceBitmap.ColorType, sourceBitmap.AlphaType, sourceBitmap.ColorSpace);
        var preparedBitmap = new SKBitmap(info);

        using var canvas = new SKCanvas(preparedBitmap);
        canvas.DrawBitmap(sourceBitmap, 0, 0, SKSamplingOptions.Default, null);

        foreach (var textElement in textElements.OrderBy(textElement => textElement.Order))
        {
            DrawTextElement(canvas, textElement);
        }

        return preparedBitmap;
    }

    private static void drawShapedLayout(
        SKCanvas canvas,
        TextElementLayoutHelper.ShapedTextLayout layout,
        Color color,
        float alpha,
        double noise,
        bool suppressNoise)
    {
        var skColor = color.ToSKColor().WithAlpha((byte)Math.Clamp((int)Math.Round(alpha * 255f), 0, 255));
        var effectiveNoise = suppressNoise ? 0d : noise;

        using var paint = new SKPaint
        {
            Color = skColor,
            IsAntialias = true,
            Style = SKPaintStyle.Fill
        };

        if (effectiveNoise <= 0d)
        {
            foreach (var run in layout.Runs)
            {
                if (run.TextBlob != null)
                {
                    canvas.DrawText(run.TextBlob, 0f, 0f, paint);
                }
            }

            return;
        }

        var quantizedStrength = quantizeNoiseStrength(effectiveNoise);
        var normalizedNoise = quantizedStrength / 1000d;

        foreach (var run in layout.Runs)
        {
            if (run.TextBlob == null)
            {
                continue;
            }

            if (run.PreserveIntrinsicGlyphDetails)
            {
                paint.Color = skColor;
                paint.Shader = null;
                drawIntrinsicGlyphNoiseOverlay(canvas, run, paint, quantizedStrength, normalizedNoise);
                continue;
            }

            var layerBounds = getTextRunLayerBounds(run.Bounds);
            if (layerBounds.Width <= 0f || layerBounds.Height <= 0f)
            {
                continue;
            }

            paint.Color = SKColors.White;
            paint.Shader = null;

            using var shaderLease = acquireColorNoiseShader(skColor, quantizedStrength, normalizedNoise);
            using var fillPaint = new SKPaint
            {
                IsAntialias = true,
                Style = SKPaintStyle.Fill,
                BlendMode = SKBlendMode.SrcIn
            };

            if (shaderLease.Shader != null)
            {
                fillPaint.Shader = shaderLease.Shader;
                fillPaint.Color = SKColors.White.WithAlpha(skColor.Alpha);
            }
            else
            {
                fillPaint.Color = skColor;
            }

            // Fill through a text alpha mask so standard text keeps the current replacement-fill behavior.
            canvas.SaveLayer(layerBounds, null);
            canvas.DrawText(run.TextBlob, 0f, 0f, paint);
            canvas.DrawPaint(fillPaint);
            canvas.Restore();
        }
    }

    private static void drawIntrinsicGlyphNoiseOverlay(
        SKCanvas canvas,
        TextElementLayoutHelper.ShapedTextRun run,
        SKPaint paint,
        int quantizedStrength,
        double noise)
    {
        if (run.TextBlob == null)
        {
            return;
        }

        canvas.DrawText(run.TextBlob, 0f, 0f, paint);

        var layerBounds = getTextRunLayerBounds(run.Bounds);
        if (layerBounds.Width <= 0f || layerBounds.Height <= 0f)
        {
            return;
        }

        using var overlayShaderLease = acquireNeutralNoiseOverlayShader(quantizedStrength, noise);
        if (overlayShaderLease.Shader == null)
        {
            return;
        }

        using var compositePaint = new SKPaint
        {
            BlendMode = SKBlendMode.Overlay,
            Color = SKColors.White.WithAlpha((byte)Math.Clamp((int)Math.Round(getIntrinsicGlyphNoiseOverlayOpacity(noise) * 255f), 0, 255))
        };
        using var overlayPaint = new SKPaint
        {
            IsAntialias = true,
            Style = SKPaintStyle.Fill,
            BlendMode = SKBlendMode.SrcIn,
            Shader = overlayShaderLease.Shader
        };

        canvas.SaveLayer(layerBounds, compositePaint);
        canvas.DrawText(run.TextBlob, 0f, 0f, paint);
        canvas.DrawPaint(overlayPaint);
        canvas.Restore();
    }

    private static int quantizeNoiseStrength(double noise)
    {
        return (int)Math.Round(Math.Clamp(noise, 0d, 1d) * 1000d);
    }

    private static ShaderLease acquireColorNoiseShader(SKColor color, int quantizedStrength, double normalizedNoise)
    {
        if (quantizedStrength <= 0)
        {
            return new ShaderLease(null);
        }

        var key = new ColorNoiseShaderKey(color.Red, color.Green, color.Blue, quantizedStrength);
        return ColorNoiseShaderCache.AcquireOrCreate(key, () => NoiseShaderHelper.CreateNoiseShader(color, normalizedNoise));
    }

    private static ShaderLease acquireNeutralNoiseOverlayShader(int quantizedStrength, double normalizedNoise)
    {
        if (quantizedStrength <= 0)
        {
            return new ShaderLease(null);
        }

        return NeutralNoiseShaderCache.AcquireOrCreate(quantizedStrength, () => NoiseShaderHelper.CreateNeutralNoiseOverlayShader(normalizedNoise));
    }

    private static double getIntrinsicGlyphNoiseOverlayOpacity(double noise)
    {
        return Math.Clamp((noise * 0.45d) + (noise * noise * 0.45d), 0d, 0.9d);
    }

    private static SKRect getTextRunLayerBounds(SKRect runBounds)
    {
        const float textRunLayerPadding = 2f;

        return new SKRect(
            runBounds.Left - textRunLayerPadding,
            runBounds.Top - textRunLayerPadding,
            runBounds.Right + textRunLayerPadding,
            runBounds.Bottom + textRunLayerPadding);
    }
}
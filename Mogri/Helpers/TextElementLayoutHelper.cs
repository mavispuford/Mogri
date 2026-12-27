using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using System.Globalization;
using System.Text;

namespace Mogri.Helpers;

/// <summary>
/// Provides shared text layout, HarfBuzz shaping cache, and bounds calculations for editable text elements.
/// </summary>
public static class TextElementLayoutHelper
{
    private const int MaxCachedLayouts = 64;

    private static readonly object CacheLock = new();
    private static readonly Dictionary<LayoutCacheKey, LinkedListNode<CacheEntry>> LayoutCache = new();
    private static readonly LinkedList<CacheEntry> LruOrder = new();

    private readonly record struct LayoutCacheKey(string Text, float BaseFontSize);

    private sealed class CacheEntry(LayoutCacheKey key, ShapedTextLayout layout)
    {
        public LayoutCacheKey Key { get; } = key;

        public ShapedTextLayout Layout { get; } = layout;
    }

    /// <summary>
    /// Represents a single shaped text run with a cached <see cref="SKTextBlob"/> and measured bounds.
    /// </summary>
    internal sealed class ShapedTextRun(SKTextBlob? textBlob, SKRect bounds, bool preserveIntrinsicGlyphDetails) : IDisposable
    {
        public SKTextBlob? TextBlob { get; } = textBlob;

        public SKRect Bounds { get; } = bounds;

        public bool PreserveIntrinsicGlyphDetails { get; } = preserveIntrinsicGlyphDetails;

        public void Dispose()
        {
            TextBlob?.Dispose();
        }
    }

    /// <summary>
    /// Represents a reference-counted shaped text layout shared safely across UI and background readers.
    /// </summary>
    internal sealed class ShapedTextLayout
    {
        private int _refCount = 1;

        public ShapedTextLayout(SKRect combinedBounds, IReadOnlyList<ShapedTextRun> runs)
        {
            CombinedBounds = combinedBounds;
            Runs = runs;
        }

        public SKRect CombinedBounds { get; }

        public IReadOnlyList<ShapedTextRun> Runs { get; }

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
                foreach (var run in Runs)
                {
                    run.Dispose();
                }
            }
        }
    }

    /// <summary>
    /// Scoped reference lease keeping a cached <see cref="ShapedTextLayout"/> alive while drawing or measuring.
    /// </summary>
    internal readonly struct ShapedTextLayoutLease(ShapedTextLayout? layout) : IDisposable
    {
        public ShapedTextLayout? Layout { get; } = layout;

        public void Dispose()
        {
            Layout?.Release();
        }
    }

    internal static ShapedTextLayoutLease AcquireShapedTextLayout(string? text, float baseFontSize)
    {
        if (string.IsNullOrEmpty(text))
        {
            return new ShapedTextLayoutLease(null);
        }

        var key = new LayoutCacheKey(text, baseFontSize);

        lock (CacheLock)
        {
            if (LayoutCache.TryGetValue(key, out var existingNode) && existingNode.Value.Layout.TryAcquire())
            {
                LruOrder.Remove(existingNode);
                LruOrder.AddFirst(existingNode);
                return new ShapedTextLayoutLease(existingNode.Value.Layout);
            }
        }

        var builtLayout = buildShapedTextLayout(text, baseFontSize);
        ShapedTextLayout? evictedLayout = null;

        lock (CacheLock)
        {
            if (LayoutCache.TryGetValue(key, out var existingNode) && existingNode.Value.Layout.TryAcquire())
            {
                LruOrder.Remove(existingNode);
                LruOrder.AddFirst(existingNode);
                builtLayout.Release();
                return new ShapedTextLayoutLease(existingNode.Value.Layout);
            }

            // Retain one reference for the cache and one for the returned lease.
            builtLayout.TryAcquire();

            var node = new LinkedListNode<CacheEntry>(new CacheEntry(key, builtLayout));
            LruOrder.AddFirst(node);
            LayoutCache[key] = node;

            if (LayoutCache.Count > MaxCachedLayouts && LruOrder.Last != null)
            {
                var lastNode = LruOrder.Last;
                LruOrder.RemoveLast();
                LayoutCache.Remove(lastNode.Value.Key);
                evictedLayout = lastNode.Value.Layout;
            }
        }

        evictedLayout?.Release();
        return new ShapedTextLayoutLease(builtLayout);
    }

    public static SKRect GetTextBoundsWithFallback(string text, float baseFontSize)
    {
        if (string.IsNullOrEmpty(text))
        {
            return SKRect.Empty;
        }

        using var layoutLease = AcquireShapedTextLayout(text, baseFontSize);
        return layoutLease.Layout?.CombinedBounds ?? SKRect.Empty;
    }

    public static SKRect GetAxisAlignedBounds(TextElementViewModel textElement)
    {
        if (string.IsNullOrWhiteSpace(textElement.Text))
        {
            return SKRect.Empty;
        }

        var bounds = GetTextBoundsWithFallback(textElement.Text, textElement.BaseFontSize);
        if (bounds.IsEmpty)
        {
            return SKRect.Empty;
        }

        var center = new SKPoint(bounds.MidX, bounds.MidY);
        var radians = textElement.Rotation * (MathF.PI / 180f);
        var cos = MathF.Cos(radians);
        var sin = MathF.Sin(radians);

        var c0 = transformCorner(bounds.Left, bounds.Top, center, textElement, cos, sin);
        var c1 = transformCorner(bounds.Right, bounds.Top, center, textElement, cos, sin);
        var c2 = transformCorner(bounds.Right, bounds.Bottom, center, textElement, cos, sin);
        var c3 = transformCorner(bounds.Left, bounds.Bottom, center, textElement, cos, sin);

        var left = MathF.Min(MathF.Min(c0.X, c1.X), MathF.Min(c2.X, c3.X));
        var top = MathF.Min(MathF.Min(c0.Y, c1.Y), MathF.Min(c2.Y, c3.Y));
        var right = MathF.Max(MathF.Max(c0.X, c1.X), MathF.Max(c2.X, c3.X));
        var bottom = MathF.Max(MathF.Max(c0.Y, c1.Y), MathF.Max(c2.Y, c3.Y));

        return new SKRect(left, top, right, bottom);
    }

    private static SKPoint transformCorner(
        float localX,
        float localY,
        SKPoint center,
        TextElementViewModel textElement,
        float cos,
        float sin)
    {
        var offsetX = (localX - center.X) * textElement.Scale * textElement.ScaleXMultiplier;
        var offsetY = (localY - center.Y) * textElement.Scale * textElement.ScaleYMultiplier;

        var rotatedX = offsetX * cos - offsetY * sin;
        var rotatedY = offsetX * sin + offsetY * cos;

        return new SKPoint(textElement.X + rotatedX, textElement.Y + rotatedY);
    }

    private static ShapedTextLayout buildShapedTextLayout(string text, float baseFontSize)
    {
        var textRuns = buildTextRunsWithFallback(text);
        var shapedRuns = new List<ShapedTextRun>(textRuns.Count);
        var combinedBounds = SKRect.Empty;
        var hasBounds = false;

        try
        {
            var currentX = 0f;

            foreach (var textRun in textRuns)
            {
                using var font = new SKFont(textRun.Typeface, baseFontSize)
                {
                    Edging = SKFontEdging.Antialias,
                    LinearMetrics = true,
                    Subpixel = true
                };
                using var paint = new SKPaint
                {
                    Color = SKColors.White,
                    IsAntialias = true,
                    Style = SKPaintStyle.Fill
                };
                using var shaper = new SKShaper(textRun.Typeface);

                var shapedText = shaper.Shape(textRun.Text, currentX, 0f, font);
                var codepoints = shapedText.Codepoints;
                var glyphs = new ushort[codepoints.Length];
                for (var i = 0; i < codepoints.Length; i++)
                {
                    glyphs[i] = (ushort)codepoints[i];
                }

                var glyphWidths = new float[glyphs.Length];
                var glyphBounds = new SKRect[glyphs.Length];

                if (glyphs.Length > 0)
                {
                    font.GetGlyphWidths(glyphs, glyphWidths, glyphBounds, paint);
                }

                var runBounds = getRunBounds(font, shapedText.Points, glyphBounds, glyphWidths, currentX);
                SKTextBlob? textBlob = null;
                var positionedCount = Math.Min(glyphs.Length, shapedText.Points.Length);
                if (positionedCount > 0)
                {
                    using var builder = new SKTextBlobBuilder();
                    builder.AddPositionedRun(glyphs.AsSpan(0, positionedCount), font, shapedText.Points.AsSpan(0, positionedCount));
                    textBlob = builder.Build();
                }

                shapedRuns.Add(new ShapedTextRun(textBlob, runBounds, textRun.PreserveIntrinsicGlyphDetails));

                if (!hasBounds)
                {
                    combinedBounds = runBounds;
                    hasBounds = true;
                }
                else
                {
                    combinedBounds = unionRects(combinedBounds, runBounds);
                }

                currentX += getRunAdvance(shapedText.Points, glyphWidths, currentX);
            }
        }
        catch
        {
            foreach (var shapedRun in shapedRuns)
            {
                shapedRun.Dispose();
            }

            throw;
        }
        finally
        {
            foreach (var textRun in textRuns)
            {
                textRun.Dispose();
            }
        }

        return new ShapedTextLayout(combinedBounds, shapedRuns);
    }

    private static List<TextRun> buildTextRunsWithFallback(string text)
    {
        var textRuns = new List<TextRun>();
        if (string.IsNullOrEmpty(text))
        {
            return textRuns;
        }

        var primaryTypeface = SKTypeface.Default;
        using var primaryFont = new SKFont(primaryTypeface, 12f);
        var currentText = new StringBuilder();
        SKTypeface? currentTypeface = null;
        var currentOwnsTypeface = false;
        var currentPreserveIntrinsicGlyphDetails = false;

        var textElementEnumerator = StringInfo.GetTextElementEnumerator(text);
        try
        {
            while (textElementEnumerator.MoveNext())
            {
                var textElement = textElementEnumerator.GetTextElement();
                var (typeface, ownsTypeface) = TextElementTypefaceHelper.GetTypefaceForTextElement(primaryTypeface, primaryFont, textElement);
                var preserveIntrinsicGlyphDetails = EmojiPresentationHelper.ShouldPreserveIntrinsicGlyphDetails(textElement);

                if (currentTypeface == null)
                {
                    currentText.Append(textElement);
                    currentTypeface = typeface;
                    currentOwnsTypeface = ownsTypeface;
                    currentPreserveIntrinsicGlyphDetails = preserveIntrinsicGlyphDetails;
                    continue;
                }

                if (currentPreserveIntrinsicGlyphDetails == preserveIntrinsicGlyphDetails
                    && areEquivalentTypefaces(currentTypeface, typeface))
                {
                    currentText.Append(textElement);

                    if (ownsTypeface && !ReferenceEquals(typeface, currentTypeface))
                    {
                        typeface.Dispose();
                    }

                    continue;
                }

                textRuns.Add(new TextRun(currentText.ToString(), currentTypeface, currentOwnsTypeface, currentPreserveIntrinsicGlyphDetails));
                currentText.Clear();
                currentText.Append(textElement);
                currentTypeface = typeface;
                currentOwnsTypeface = ownsTypeface;
                currentPreserveIntrinsicGlyphDetails = preserveIntrinsicGlyphDetails;
            }
        }
        catch
        {
            if (currentOwnsTypeface)
            {
                currentTypeface?.Dispose();
            }

            foreach (var textRun in textRuns)
            {
                textRun.Dispose();
            }

            throw;
        }

        if (currentTypeface != null && currentText.Length > 0)
        {
            textRuns.Add(new TextRun(currentText.ToString(), currentTypeface, currentOwnsTypeface, currentPreserveIntrinsicGlyphDetails));
        }

        return textRuns;
    }

    private static bool areEquivalentTypefaces(SKTypeface left, SKTypeface right)
    {
        return left.FamilyName == right.FamilyName && left.FontStyle == right.FontStyle;
    }

    private static SKRect getRunBounds(SKFont font, SKPoint[] glyphPoints, SKRect[] glyphBounds, float[] glyphWidths, float originX)
    {
        var hasBounds = false;
        var runBounds = SKRect.Empty;

        for (var i = 0; i < glyphBounds.Length; i++)
        {
            var positionedBounds = glyphBounds[i];
            if (i < glyphPoints.Length)
            {
                positionedBounds.Offset(glyphPoints[i]);
            }
            else
            {
                positionedBounds.Offset(originX, 0f);
            }

            if (!hasBounds)
            {
                runBounds = positionedBounds;
                hasBounds = true;
                continue;
            }

            runBounds = unionRects(runBounds, positionedBounds);
        }

        if (hasBounds)
        {
            return runBounds;
        }

        var advance = getRunAdvance(glyphPoints, glyphWidths, originX);
        var metrics = font.Metrics;
        return new SKRect(originX, metrics.Ascent, originX + advance, metrics.Descent);
    }

    private static float getRunAdvance(SKPoint[] glyphPoints, float[] glyphWidths, float originX)
    {
        var rightMost = originX;

        for (var i = 0; i < glyphWidths.Length; i++)
        {
            var pointX = i < glyphPoints.Length ? glyphPoints[i].X : originX;
            var candidateRight = pointX + glyphWidths[i];
            if (candidateRight > rightMost)
            {
                rightMost = candidateRight;
            }
        }

        return Math.Max(0f, rightMost - originX);
    }

    private static SKRect unionRects(SKRect left, SKRect right)
    {
        return new SKRect(
            Math.Min(left.Left, right.Left),
            Math.Min(left.Top, right.Top),
            Math.Max(left.Right, right.Right),
            Math.Max(left.Bottom, right.Bottom));
    }

    private sealed class TextRun(string text, SKTypeface typeface, bool ownsTypeface, bool preserveIntrinsicGlyphDetails) : IDisposable
    {
        public string Text { get; } = text;

        public SKTypeface Typeface { get; } = typeface;

        public bool PreserveIntrinsicGlyphDetails { get; } = preserveIntrinsicGlyphDetails;

        public void Dispose()
        {
            if (ownsTypeface)
            {
                Typeface.Dispose();
            }
        }
    }
}
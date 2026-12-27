using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Selects the most appropriate typeface for a text element, including emoji-aware fallback behavior.
/// </summary>
public static class TextElementTypefaceHelper
{
    private const int MaxCachedFallbackEntries = 256;

    private static readonly string[] EmojiLanguageTags = ["und-Zsye"];
    private static readonly object CacheLock = new();
    private static readonly Dictionary<FallbackCacheKey, SKTypeface?> FallbackCache = new();
    private static List<SKTypeface>? _cachedEmojiFamilyTypefaces;

    private readonly record struct FallbackCacheKey(
        string PrimaryFamilyName,
        int FontWeight,
        int FontWidth,
        SKFontStyleSlant FontSlant,
        int CodePoint,
        bool IsEmojiFallback);

    public static (SKTypeface Typeface, bool OwnsTypeface) GetTypefaceForTextElement(SKTypeface primaryTypeface, string textElement)
    {
        using var primaryFont = new SKFont(primaryTypeface, 12f);
        return GetTypefaceForTextElement(primaryTypeface, primaryFont, textElement);
    }

    public static (SKTypeface Typeface, bool OwnsTypeface) GetTypefaceForTextElement(
        SKTypeface primaryTypeface,
        SKFont primaryFont,
        string textElement)
    {
        var primaryContainsGlyphs = primaryFont.ContainsGlyphs(textElement);

        if (EmojiPresentationHelper.TryGetPreferredEmojiTypefaceFallbackCodePoint(textElement, out var emojiFallbackCodePoint))
        {
            var (emojiTypeface, ownsEmojiTypeface) = getOrResolveEmojiTypeface(primaryTypeface, emojiFallbackCodePoint);
            if (emojiTypeface != null)
            {
                return (emojiTypeface, ownsEmojiTypeface);
            }
        }

        if (primaryContainsGlyphs)
        {
            return (primaryTypeface, false);
        }

        var fallbackCodePoint = EmojiPresentationHelper.GetPreferredTypefaceFallbackCodePoint(textElement);
        if (fallbackCodePoint == 0)
        {
            return (primaryTypeface, false);
        }

        var (fallbackTypeface, ownsFallbackTypeface) = getOrResolveFallbackTypeface(primaryTypeface, fallbackCodePoint);
        if (fallbackTypeface == null)
        {
            return (primaryTypeface, false);
        }

        return (fallbackTypeface, ownsFallbackTypeface);
    }

    private static (SKTypeface? Typeface, bool OwnsTypeface) getOrResolveEmojiTypeface(SKTypeface primaryTypeface, int emojiFallbackCodePoint)
    {
        var key = createCacheKey(primaryTypeface, emojiFallbackCodePoint, isEmojiFallback: true);

        lock (CacheLock)
        {
            if (FallbackCache.TryGetValue(key, out var cached))
            {
                return (cached, false);
            }
        }

        var resolved = tryGetExplicitEmojiTypeface(primaryTypeface, emojiFallbackCodePoint);
        if (!resolved.HasValue)
        {
            lock (CacheLock)
            {
                if (FallbackCache.Count < MaxCachedFallbackEntries)
                {
                    FallbackCache[key] = null;
                }
            }

            return (null, false);
        }

        var (resolvedTypeface, isShared) = resolved.Value;
        if (isShared)
        {
            lock (CacheLock)
            {
                if (FallbackCache.Count < MaxCachedFallbackEntries)
                {
                    FallbackCache[key] = resolvedTypeface;
                }
            }

            return (resolvedTypeface, false);
        }

        return cacheOrReturnOwned(key, primaryTypeface, resolvedTypeface);
    }

    private static (SKTypeface? Typeface, bool OwnsTypeface) getOrResolveFallbackTypeface(SKTypeface primaryTypeface, int fallbackCodePoint)
    {
        var key = createCacheKey(primaryTypeface, fallbackCodePoint, isEmojiFallback: false);

        lock (CacheLock)
        {
            if (FallbackCache.TryGetValue(key, out var cached))
            {
                return (cached, false);
            }
        }

        var fallbackTypeface = SKFontManager.Default.MatchCharacter(fallbackCodePoint);
        if (fallbackTypeface == null)
        {
            lock (CacheLock)
            {
                if (FallbackCache.Count < MaxCachedFallbackEntries)
                {
                    FallbackCache[key] = null;
                }
            }

            return (null, false);
        }

        return cacheOrReturnOwned(key, primaryTypeface, fallbackTypeface);
    }

    private static (SKTypeface Typeface, bool OwnsTypeface) cacheOrReturnOwned(
        FallbackCacheKey key,
        SKTypeface primaryTypeface,
        SKTypeface resolvedTypeface)
    {
        if (ReferenceEquals(resolvedTypeface, primaryTypeface))
        {
            return (resolvedTypeface, false);
        }

        lock (CacheLock)
        {
            if (FallbackCache.TryGetValue(key, out var existing) && existing != null)
            {
                resolvedTypeface.Dispose();
                return (existing, false);
            }

            if (FallbackCache.Count < MaxCachedFallbackEntries)
            {
                FallbackCache[key] = resolvedTypeface;
                return (resolvedTypeface, false);
            }
        }

        return (resolvedTypeface, true);
    }

    private static FallbackCacheKey createCacheKey(SKTypeface primaryTypeface, int codePoint, bool isEmojiFallback)
    {
        var style = primaryTypeface.FontStyle;
        return new FallbackCacheKey(
            primaryTypeface.FamilyName ?? string.Empty,
            style.Weight,
            style.Width,
            style.Slant,
            codePoint,
            isEmojiFallback);
    }

    private static (SKTypeface Typeface, bool IsShared)? tryGetExplicitEmojiTypeface(SKTypeface primaryTypeface, int emojiFallbackCodePoint)
    {
        foreach (var familyTypeface in getCachedEmojiFamilyTypefaces())
        {
            if (hasGlyphCoverage(familyTypeface, emojiFallbackCodePoint))
            {
                return (familyTypeface, true);
            }
        }

        var emojiTypeface = SKFontManager.Default.MatchCharacter(string.Empty, primaryTypeface.FontStyle, EmojiLanguageTags, emojiFallbackCodePoint);
        if (emojiTypeface != null)
        {
            if (hasGlyphCoverage(emojiTypeface, emojiFallbackCodePoint))
            {
                return (emojiTypeface, false);
            }

            if (!ReferenceEquals(emojiTypeface, primaryTypeface))
            {
                emojiTypeface.Dispose();
            }
        }

        emojiTypeface = SKFontManager.Default.MatchCharacter(emojiFallbackCodePoint);
        if (emojiTypeface != null)
        {
            if (isEmojiTypeface(emojiTypeface) && hasGlyphCoverage(emojiTypeface, emojiFallbackCodePoint))
            {
                return (emojiTypeface, false);
            }

            if (!ReferenceEquals(emojiTypeface, primaryTypeface))
            {
                emojiTypeface.Dispose();
            }
        }

        return null;
    }

    private static List<SKTypeface> getCachedEmojiFamilyTypefaces()
    {
        lock (CacheLock)
        {
            if (_cachedEmojiFamilyTypefaces != null)
            {
                return _cachedEmojiFamilyTypefaces;
            }

            var typefaces = new List<SKTypeface>();
            foreach (var familyName in getPreferredEmojiFamilies())
            {
                var familyTypeface = SKTypeface.FromFamilyName(familyName);
                if (familyTypeface == null)
                {
                    continue;
                }

                if (isPreferredEmojiFamilyTypeface(familyTypeface, familyName))
                {
                    typefaces.Add(familyTypeface);
                }
                else
                {
                    familyTypeface.Dispose();
                }
            }

            _cachedEmojiFamilyTypefaces = typefaces;
            return _cachedEmojiFamilyTypefaces;
        }
    }

    private static bool hasGlyphCoverage(SKTypeface typeface, int codePoint)
    {
        using var font = new SKFont(typeface, 12f);
        return font.ContainsGlyph(codePoint);
    }

    private static bool isEmojiTypeface(SKTypeface typeface)
    {
        return typeface.FamilyName.Contains("Emoji", StringComparison.OrdinalIgnoreCase);
    }

    private static bool isPreferredEmojiFamilyTypeface(SKTypeface typeface, string requestedFamilyName)
    {
        return typeface.FamilyName.Equals(requestedFamilyName, StringComparison.OrdinalIgnoreCase)
            || isEmojiTypeface(typeface);
    }

    private static IReadOnlyList<string> getPreferredEmojiFamilies()
    {
        if (OperatingSystem.IsAndroid())
        {
            return ["Noto Color Emoji", "Noto Color Emoji Compat"];
        }

        if (OperatingSystem.IsIOS())
        {
            return ["Apple Color Emoji"];
        }

        return [];
    }
}
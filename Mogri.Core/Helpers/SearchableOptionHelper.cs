namespace Mogri.Helpers;

/// <summary>
/// Provides path splitting and multi-token search matching helpers for searchable option lists.
/// </summary>
public static class SearchableOptionHelper
{
    private static readonly char[] PathSeparators = ['/', '\\'];
    private static readonly char[] WhitespaceSeparators = [' ', '\t', '\r', '\n'];

    /// <summary>
    /// Splits a folder-prefixed display name or file path into a concise leaf title and optional folder subtitle.
    /// </summary>
    public static (string Title, string? Subtitle) SplitDisplayPath(string? rawName)
    {
        if (string.IsNullOrWhiteSpace(rawName))
        {
            return (string.Empty, null);
        }

        var segments = rawName
            .Trim()
            .Split(PathSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (segments.Length == 0)
        {
            return (string.Empty, null);
        }

        if (segments.Length == 1)
        {
            return (segments[0], null);
        }

        return (segments[^1], string.Join(" / ", segments[..^1]));
    }

    /// <summary>
    /// Splits a search query into trimmed, non-empty whitespace-delimited tokens.
    /// </summary>
    public static string[] SplitQueryTokens(string? query)
    {
        if (string.IsNullOrWhiteSpace(query))
        {
            return Array.Empty<string>();
        }

        return query.Split(WhitespaceSeparators, StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);
    }

    /// <summary>
    /// Returns <see langword="true"/> when every token in <paramref name="tokens"/>
    /// matches at least one non-empty entry in <paramref name="searchableFields"/> (case-insensitive).
    /// </summary>
    public static bool MatchesTokens(IReadOnlyList<string>? tokens, params string?[] searchableFields)
    {
        if (tokens is null || tokens.Count == 0)
        {
            return true;
        }

        if (searchableFields is null || searchableFields.Length == 0)
        {
            return false;
        }

        foreach (var token in tokens)
        {
            var matched = false;
            foreach (var field in searchableFields)
            {
                if (!string.IsNullOrEmpty(field) && field.Contains(token, StringComparison.OrdinalIgnoreCase))
                {
                    matched = true;
                    break;
                }
            }

            if (!matched)
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// Returns <see langword="true"/> when every whitespace-delimited token in <paramref name="query"/>
    /// matches at least one non-empty entry in <paramref name="searchableFields"/> (case-insensitive).
    /// </summary>
    public static bool MatchesQuery(string? query, params string?[] searchableFields)
    {
        return MatchesTokens(SplitQueryTokens(query), searchableFields);
    }
}

using System.Text;

namespace Mogri.Helpers;

/// <summary>
/// Sanitizes user-provided text into safe, length-bounded filenames.
/// </summary>
public static class FileNameHelper
{
    public const int DefaultMaxPromptLength = 90;
    public const string DefaultFallbackFileName = "image";

    private static readonly HashSet<char> InvalidFileNameChars = new(
        Path.GetInvalidFileNameChars().Concat(['/', '\\', ':', '*', '?', '"', '<', '>', '|']));

    /// <summary>
    /// Converts a prompt into a lowercase, filename-safe slug with collapsed underscores,
    /// a length cap that avoids splitting UTF-16 surrogate pairs, and a fallback when empty.
    /// </summary>
    public static string SanitizePrompt(string? prompt, int maxLength = DefaultMaxPromptLength)
    {
        if (maxLength <= 0)
        {
            throw new ArgumentOutOfRangeException(nameof(maxLength), "Maximum length must be greater than zero.");
        }

        if (string.IsNullOrWhiteSpace(prompt))
        {
            return DefaultFallbackFileName;
        }

        var builder = new StringBuilder(Math.Min(prompt.Length, maxLength));

        foreach (var c in prompt)
        {
            if (char.IsWhiteSpace(c) || c == '_')
            {
                if (builder.Length > 0 && builder[^1] != '_')
                {
                    builder.Append('_');
                }
            }
            else if (InvalidFileNameChars.Contains(c) || char.IsControl(c))
            {
                continue;
            }
            else
            {
                builder.Append(char.ToLowerInvariant(c));
            }
        }

        var sanitized = builder.ToString().Trim('_', '.');

        if (sanitized.Length > maxLength)
        {
            var cutLength = maxLength;
            if (cutLength > 0 && char.IsHighSurrogate(sanitized[cutLength - 1]))
            {
                cutLength--;
            }

            sanitized = sanitized[..cutLength].TrimEnd('_', '.');
        }

        return string.IsNullOrEmpty(sanitized) ? DefaultFallbackFileName : sanitized;
    }
}

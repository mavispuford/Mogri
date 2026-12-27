namespace Mogri.Helpers;

/// <summary>
/// Resolves canonical thumbnail filenames and default encoding parameters for history items.
/// </summary>
public static class HistoryThumbnailHelper
{
    public const int DefaultThumbnailSize = 256;
    public const int DefaultJpegQuality = 85;

    public static string GetJpegThumbnailFileName(string? imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
        {
            return string.Empty;
        }

        var fileName = Path.GetFileName(imageFileName);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return string.Empty;
        }

        return $"{Constants.ThumbnailPrefix}{Path.ChangeExtension(fileName, ".jpg")}";
    }

    public static string GetLegacyPngThumbnailFileName(string? imageFileName)
    {
        if (string.IsNullOrWhiteSpace(imageFileName))
        {
            return string.Empty;
        }

        var fileName = Path.GetFileName(imageFileName);
        if (string.IsNullOrWhiteSpace(fileName))
        {
            return string.Empty;
        }

        return $"{Constants.ThumbnailPrefix}{fileName}";
    }
}

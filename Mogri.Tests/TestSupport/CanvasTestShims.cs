using Mogri.ViewModels;
using SkiaSharp;

namespace Mogri.Helpers;

/// <summary>
/// Lightweight test shim replacing HarfBuzz-backed text layout in unit tests.
/// </summary>
public static class TextElementLayoutHelper
{
    public static SKRect GetAxisAlignedBounds(TextElementViewModel textElement)
    {
        if (string.IsNullOrWhiteSpace(textElement.Text))
        {
            return SKRect.Empty;
        }

        var halfSize = Math.Max(1f, textElement.BaseFontSize * textElement.Scale * 0.5f);
        return new SKRect(
            textElement.X - halfSize,
            textElement.Y - halfSize,
            textElement.X + halfSize,
            textElement.Y + halfSize);
    }
}

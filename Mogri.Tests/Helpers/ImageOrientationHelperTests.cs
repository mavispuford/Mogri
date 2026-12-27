using Mogri.Helpers;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ImageOrientationHelperTests
{
    [Fact]
    public void ApplyExifOrientation_WithoutRotation_ReturnsOriginalBytesUnchanged()
    {
        // Arrange
        using var bitmap = new SKBitmap(8, 6);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        var originalBytes = data.ToArray();
        using var inputStream = new MemoryStream(originalBytes);

        // Act
        var (resultStream, wasRotated) = ImageOrientationHelper.ApplyExifOrientation(inputStream);

        // Assert
        using (resultStream)
        {
            Assert.False(wasRotated);
            Assert.Equal(0, resultStream.Position);
            Assert.Equal(originalBytes, resultStream.ToArray());
        }
    }
}

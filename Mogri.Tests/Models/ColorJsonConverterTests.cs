using System.Text;
using System.Text.Json;
using Mogri.Models;
using Xunit;

namespace Mogri.Tests.Models;

public class ColorJsonConverterTests
{
    [Fact]
    public void Read_ValidHexString_ReturnsExpectedColor()
    {
        // Arrange
        var converter = new ColorJsonConverter();
        var options = new JsonSerializerOptions();
        var jsonBytes = Encoding.UTF8.GetBytes("\"#336699\"");
        var reader = new Utf8JsonReader(jsonBytes);
        reader.Read();

        // Act
        var result = converter.Read(ref reader, typeof(Color), options);

        // Assert
        Assert.Equal(Color.FromArgb("#336699"), result);
    }

    [Theory]
    [InlineData("null")]
    [InlineData("\"\"")]
    public void Read_NullOrEmptyToken_ReturnsFallbackColorWithoutThrowing(string jsonLiteral)
    {
        // Arrange
        var converter = new ColorJsonConverter();
        var options = new JsonSerializerOptions();
        var jsonBytes = Encoding.UTF8.GetBytes(jsonLiteral);
        var reader = new Utf8JsonReader(jsonBytes);
        reader.Read();

        // Act
        var result = converter.Read(ref reader, typeof(Color), options);

        // Assert
        Assert.Equal(Colors.Black, result);
    }

    [Fact]
    public void Write_ValidColor_WritesHexString()
    {
        // Arrange
        var converter = new ColorJsonConverter();
        var options = new JsonSerializerOptions();
        var color = Color.FromArgb("#FF112233");
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        // Act
        converter.Write(writer, color, options);
        writer.Flush();
        var json = Encoding.UTF8.GetString(stream.ToArray());

        // Assert
        Assert.Equal($"\"{color.ToArgbHex(true)}\"", json);
    }

    [Fact]
    public void WriteAndRead_SemiTransparentColor_PreservesAlpha()
    {
        // Arrange
        var converter = new ColorJsonConverter();
        var options = new JsonSerializerOptions();
        var color = Color.FromArgb("#80112233");
        using var stream = new MemoryStream();
        using var writer = new Utf8JsonWriter(stream);

        // Act
        converter.Write(writer, color, options);
        writer.Flush();
        var jsonBytes = stream.ToArray();
        var reader = new Utf8JsonReader(jsonBytes);
        reader.Read();
        var roundTripped = converter.Read(ref reader, typeof(Color), options);

        // Assert
        Assert.Equal($"\"{color.ToArgbHex(true)}\"", Encoding.UTF8.GetString(jsonBytes));
        Assert.Equal(color.ToArgbHex(true), roundTripped.ToArgbHex(true));
        Assert.Equal(color.Alpha, roundTripped.Alpha, 3);
    }
}

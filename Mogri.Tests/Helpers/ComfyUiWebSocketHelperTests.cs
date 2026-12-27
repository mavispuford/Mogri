using Mogri.Helpers;
using Xunit;

namespace Mogri.Tests.Helpers;

public class ComfyUiWebSocketHelperTests
{
    [Theory]
    [InlineData("http://localhost:8188", "abc-123", "ws://localhost:8188/ws?clientId=abc-123")]
    [InlineData("https://cloud.comfy.org", "abc-123", "wss://cloud.comfy.org/ws?clientId=abc-123")]
    [InlineData("HTTP://EXAMPLE.COM", "a b&c", "ws://example.com/ws?clientId=a%20b%26c")]
    [InlineData("HTTPS://EXAMPLE.COM:443/comfy/", "id-1", "wss://example.com/comfy/ws?clientId=id-1")]
    [InlineData("HTTP://EXAMPLE.COM:80/api", "id-2", "ws://example.com/api/ws?clientId=id-2")]
    [InlineData("ws://192.168.1.5:8188/", "id-3", "ws://192.168.1.5:8188/ws?clientId=id-3")]
    [InlineData("wss://proxy.local:8443/nested", "id-4", "wss://proxy.local:8443/nested/ws?clientId=id-4")]
    public void BuildWebSocketUri_ValidBaseUrls_ConvertsSchemeAndPreservesPathAndPort(
        string baseUrl,
        string clientId,
        string expected)
    {
        // Arrange

        // Act
        var result = ComfyUiWebSocketHelper.BuildWebSocketUri(baseUrl, clientId);

        // Assert
        Assert.Equal(expected, result.AbsoluteUri);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("not-a-url")]
    [InlineData("ftp://example.com")]
    public void BuildWebSocketUri_InvalidBaseUrls_ThrowsArgumentException(string baseUrl)
    {
        // Arrange

        // Act
        Action act = () => ComfyUiWebSocketHelper.BuildWebSocketUri(baseUrl, "client-1");

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    [Fact]
    public void GetWebSocketAuthHeader_WithApiKey_ReturnsApiKeyAndIgnoresCustomHeader()
    {
        // Arrange

        // Act
        var header = ComfyUiWebSocketHelper.GetWebSocketAuthHeader(" cloud-key ", "Authorization", "Bearer local");

        // Assert
        Assert.NotNull(header);
        Assert.Equal("X-API-Key", header.Value.Name);
        Assert.Equal("cloud-key", header.Value.Value);
    }

    [Fact]
    public void GetWebSocketAuthHeader_WithoutApiKeyAndWithCustomHeader_ReturnsCustomHeader()
    {
        // Arrange

        // Act
        var header = ComfyUiWebSocketHelper.GetWebSocketAuthHeader(null, " Authorization ", " Bearer local ");

        // Assert
        Assert.NotNull(header);
        Assert.Equal("Authorization", header.Value.Name);
        Assert.Equal("Bearer local", header.Value.Value);
    }

    [Theory]
    [InlineData(null, null, null)]
    [InlineData("", "Authorization", "")]
    [InlineData(" ", "", "Bearer token")]
    public void GetWebSocketAuthHeader_WithMissingOrIncompleteCredentials_ReturnsNull(
        string? apiKey,
        string? headerName,
        string? headerValue)
    {
        // Arrange

        // Act
        var header = ComfyUiWebSocketHelper.GetWebSocketAuthHeader(apiKey, headerName, headerValue);

        // Assert
        Assert.Null(header);
    }

    [Theory]
    [InlineData(1, 0)]
    [InlineData(1, -5)]
    [InlineData(double.NaN, 10)]
    [InlineData(5, double.NaN)]
    [InlineData(double.PositiveInfinity, 10)]
    [InlineData(5, double.PositiveInfinity)]
    public void TryCalculateProgress_WithInvalidInputs_ReturnsFalse(double value, double max)
    {
        // Arrange

        // Act
        var ok = ComfyUiWebSocketHelper.TryCalculateProgress(value, max, out var progress);

        // Assert
        Assert.False(ok);
        Assert.Equal(0, progress);
    }

    [Theory]
    [InlineData(0, 10, 0)]
    [InlineData(5, 10, 0.5)]
    [InlineData(10, 10, 0.99)]
    [InlineData(-2, 10, 0)]
    public void TryCalculateProgress_WithValidInputs_ReturnsClampedRatio(double value, double max, double expected)
    {
        // Arrange

        // Act
        var ok = ComfyUiWebSocketHelper.TryCalculateProgress(value, max, out var progress);

        // Assert
        Assert.True(ok);
        Assert.Equal(expected, progress, precision: 6);
    }

    [Theory]
    [InlineData(0, 2, 0.5, 0.25)]
    [InlineData(1, 2, 0.5, 0.75)]
    [InlineData(1, 2, 1.0, 0.99)]
    [InlineData(0, 0, 0.5, 0.5)]
    [InlineData(0, 2, double.NaN, 0)]
    public void ScaleBatchProgress_WithBatchState_ReturnsAggregateProgress(
        int batchIndex,
        int batchCount,
        double batchProgress,
        double expected)
    {
        // Arrange

        // Act
        var result = ComfyUiWebSocketHelper.ScaleBatchProgress(batchIndex, batchCount, batchProgress);

        // Assert
        Assert.Equal(expected, result, precision: 6);
    }

    [Theory]
    [InlineData(-1, 0, -1)]
    [InlineData(-1, 3, -1)]
    [InlineData(100, 0, 100)]
    [InlineData(100, 2, 102)]
    [InlineData(long.MaxValue, 1, long.MaxValue)]
    public void GetBatchIterationSeed_VariousSeeds_PreservesRandomAndAvoidsOverflow(
        long baseSeed,
        int batchIndex,
        long expected)
    {
        // Arrange

        // Act
        var result = ComfyUiWebSocketHelper.GetBatchIterationSeed(baseSeed, batchIndex);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public void TryExtractBinaryPreviewImage_WithPreviewEvent_ExtractsBase64FromOffsetEight()
    {
        // Arrange
        var imageBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xE0 };
        var payload = new byte[] { 0, 0, 0, 1, 0, 0, 0, 1, 0xFF, 0xD8, 0xFF, 0xE0 };

        // Act
        var ok = ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(payload, out var base64);

        // Assert
        Assert.True(ok);
        Assert.Equal(Convert.ToBase64String(imageBytes), base64);
    }

    [Fact]
    public void TryExtractBinaryPreviewImage_WithNonPreviewEvent_ReturnsFalse()
    {
        // Arrange
        var payload = new byte[] { 0, 0, 0, 2, 0, 0, 0, 1, 0xAA, 0xBB };

        // Act
        var ok = ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(payload, out var base64);

        // Assert
        Assert.False(ok);
        Assert.Null(base64);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(4)]
    [InlineData(8)]
    public void TryExtractBinaryPreviewImage_WithTooShortPayload_ReturnsFalse(int length)
    {
        // Arrange
        var payload = new byte[length];

        // Act
        var ok = ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(payload, out var base64);

        // Assert
        Assert.False(ok);
        Assert.Null(base64);
    }

    [Fact]
    public void TryExtractBinaryPreviewImage_WithReadOnlySpanPreviewEvent_ExtractsBase64FromOffsetEight()
    {
        // Arrange
        ReadOnlySpan<byte> payload = [0, 0, 0, 1, 0, 0, 0, 2, 0x89, 0x50, 0x4E, 0x47];
        var expected = Convert.ToBase64String(new byte[] { 0x89, 0x50, 0x4E, 0x47 });

        // Act
        var ok = ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(payload, out var base64);

        // Assert
        Assert.True(ok);
        Assert.Equal(expected, base64);
    }
}

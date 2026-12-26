using System.Net;
using Mogri.Helpers;
using Mogri.Models;
using Xunit;

namespace Mogri.Tests.Helpers;

public class BackendConnectionHelperTests
{
    [Theory]
    [InlineData("SD Forge Neo", "sd_forge_neo")]
    [InlineData("ComfyUI", "comfyui")]
    [InlineData("Comfy Cloud", "comfy_cloud")]
    [InlineData("  My   Custom--Backend!  ", "my_custom_backend")]
    public void NormalizeBackendKey_ValidNames_ReturnsNormalizedKey(string backendName, string expected)
    {
        // Arrange
        var input = backendName;

        // Act
        var result = BackendConnectionHelper.NormalizeBackendKey(input);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("!!!")]
    public void NormalizeBackendKey_InvalidNames_ThrowsArgumentException(string backendName)
    {
        // Arrange
        var input = backendName;

        // Act
        Action act = () => BackendConnectionHelper.NormalizeBackendKey(input);

        // Assert
        Assert.Throws<ArgumentException>(act);
    }

    [Theory]
    [InlineData("http://192.168.1.10:7860")]
    [InlineData("https://example.com/api")]
    [InlineData("  http://localhost:8188  ")]
    public void TryValidateServerUrl_ValidHttpUrls_ReturnsTrue(string serverUrl)
    {
        // Arrange
        var input = serverUrl;

        // Act
        var isValid = BackendConnectionHelper.TryValidateServerUrl(input, out var uri, out var errorMessage);

        // Assert
        Assert.True(isValid);
        Assert.NotNull(uri);
        Assert.Null(errorMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    [InlineData("192.168.1.10:7860")]
    [InlineData("ftp://example.com")]
    [InlineData("file:///tmp/http")]
    [InlineData("not-a-url-with-http")]
    [InlineData("http://")]
    public void TryValidateServerUrl_InvalidUrls_ReturnsFalseWithError(string serverUrl)
    {
        // Arrange
        var input = serverUrl;

        // Act
        var isValid = BackendConnectionHelper.TryValidateServerUrl(input, out var uri, out var errorMessage);

        // Assert
        Assert.False(isValid);
        Assert.Null(uri);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
    }

    [Fact]
    public void TryValidateCustomAuthHeader_BothEmpty_ReturnsTrue()
    {
        // Arrange
        const string headerName = "  ";
        const string headerValue = "";

        // Act
        var isValid = BackendConnectionHelper.TryValidateCustomAuthHeader(headerName, headerValue, out var errorMessage);

        // Assert
        Assert.True(isValid);
        Assert.Null(errorMessage);
    }

    [Theory]
    [InlineData("Authorization", "")]
    [InlineData("", "Bearer token")]
    public void TryValidateCustomAuthHeader_OnlyOneProvided_ReturnsFalse(string name, string value)
    {
        // Arrange
        var headerName = name;
        var headerValue = value;

        // Act
        var isValid = BackendConnectionHelper.TryValidateCustomAuthHeader(headerName, headerValue, out var errorMessage);

        // Assert
        Assert.False(isValid);
        Assert.Contains("Both Auth Header Name and Auth Header Value", errorMessage);
    }

    [Theory]
    [InlineData("Bad Header", "value")]
    [InlineData("X-Test:Invalid", "value")]
    [InlineData("Authorization", "Bearer bad\r\nvalue")]
    [InlineData("X-Bad\nName", "value")]
    [InlineData("Content-Type", "application/json")]
    public void TryValidateCustomAuthHeader_InvalidHeaderOrValue_ReturnsFalse(string name, string value)
    {
        // Arrange
        var headerName = name;
        var headerValue = value;

        // Act
        var isValid = BackendConnectionHelper.TryValidateCustomAuthHeader(headerName, headerValue, out var errorMessage);

        // Assert
        Assert.False(isValid);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
    }

    [Fact]
    public void TryValidateCustomAuthHeader_ValidHeader_ReturnsTrue()
    {
        // Arrange
        const string headerName = "Authorization";
        const string headerValue = "Bearer secret-token";

        // Act
        var isValid = BackendConnectionHelper.TryValidateCustomAuthHeader(headerName, headerValue, out var errorMessage);

        // Assert
        Assert.True(isValid);
        Assert.Null(errorMessage);
    }

    [Theory]
    [InlineData("")]
    [InlineData("valid-api-key-123")]
    public void TryValidateApiKey_EmptyOrValidKey_ReturnsTrue(string apiKey)
    {
        // Arrange
        var input = apiKey;

        // Act
        var isValid = BackendConnectionHelper.TryValidateApiKey(input, out var errorMessage);

        // Assert
        Assert.True(isValid);
        Assert.Null(errorMessage);
    }

    [Theory]
    [InlineData("bad\rkey")]
    [InlineData("bad\nkey")]
    [InlineData("bad\0key")]
    public void TryValidateApiKey_ControlCharacters_ReturnsFalse(string apiKey)
    {
        // Arrange
        var input = apiKey;

        // Act
        var isValid = BackendConnectionHelper.TryValidateApiKey(input, out var errorMessage);

        // Assert
        Assert.False(isValid);
        Assert.False(string.IsNullOrWhiteSpace(errorMessage));
    }

    [Fact]
    public void ConfigureComfyClientHeaders_SelfHostedComfyUi_NeverAttachesApiKey()
    {
        // Arrange
        using var client = new HttpClient();
        var settings = new BackendConnectionSettings
        {
            ServerUrl = "http://192.168.1.50:8188",
            AuthHeaderName = "Authorization",
            AuthHeaderValue = "Bearer local-token",
            ComfyCloudApiKey = "cloud-secret"
        };

        // Act
        BackendConnectionHelper.ConfigureComfyClientHeaders(client, isComfyCloud: false, settings);

        // Assert
        Assert.False(client.DefaultRequestHeaders.Contains("X-API-Key"));
        Assert.True(client.DefaultRequestHeaders.TryGetValues("Authorization", out var authValues));
        Assert.Equal("Bearer local-token", Assert.Single(authValues));
    }

    [Fact]
    public void ConfigureComfyClientHeaders_ComfyCloud_NeverAttachesCustomAuthHeader()
    {
        // Arrange
        using var client = new HttpClient();
        var settings = new BackendConnectionSettings
        {
            ServerUrl = "http://192.168.1.50:8188",
            AuthHeaderName = "Authorization",
            AuthHeaderValue = "Bearer local-token",
            ComfyCloudApiKey = "cloud-secret"
        };

        // Act
        BackendConnectionHelper.ConfigureComfyClientHeaders(client, isComfyCloud: true, settings);

        // Assert
        Assert.False(client.DefaultRequestHeaders.Contains("Authorization"));
        Assert.True(client.DefaultRequestHeaders.TryGetValues("X-API-Key", out var apiKeyValues));
        Assert.Equal("cloud-secret", Assert.Single(apiKeyValues));
    }

    [Fact]
    public void ApplyCustomAuthHeader_CalledTwice_ReplacesExistingHeaderValue()
    {
        // Arrange
        using var client = new HttpClient();

        // Act
        BackendConnectionHelper.ApplyCustomAuthHeader(client, "X-Auth", "first");
        BackendConnectionHelper.ApplyCustomAuthHeader(client, "X-Auth", "second");

        // Assert
        Assert.True(client.DefaultRequestHeaders.TryGetValues("X-Auth", out var values));
        Assert.Equal("second", Assert.Single(values));
    }

    [Fact]
    public void ApplyCustomAuthHeader_InvalidHeaderName_ThrowsInvalidOperationException()
    {
        // Arrange
        using var client = new HttpClient();

        // Act
        Action act = () => BackendConnectionHelper.ApplyCustomAuthHeader(client, "Invalid Header", "token");

        // Assert
        Assert.Throws<InvalidOperationException>(act);
    }

    [Theory]
    [InlineData("http://192.168.1.10:7860", "http://192.168.1.10:7860/sdapi/v1/options", true)]
    [InlineData("HTTP://EXAMPLE.COM:443", "http://example.com:443/img.png", true)]
    [InlineData("http://192.168.1.10:7860", "https://192.168.1.10:7860/img.png", false)]
    [InlineData("http://192.168.1.10:7860", "http://192.168.1.10:8188/img.png", false)]
    [InlineData("http://192.168.1.10:7860", "http://other.host:7860/img.png", false)]
    public void IsSameOrigin_ComparesSchemeHostAndPort(string baseUrl, string targetUrl, bool expected)
    {
        // Arrange
        var baseUri = new Uri(baseUrl);
        var targetUri = new Uri(targetUrl);

        // Act
        var result = BackendConnectionHelper.IsSameOrigin(baseUri, targetUri);

        // Assert
        Assert.Equal(expected, result);
    }

    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, null, true, "Authentication failed. Check your Comfy Cloud API key.")]
    [InlineData(HttpStatusCode.Forbidden, null, true, "Authentication failed. Check your Comfy Cloud API key.")]
    [InlineData(HttpStatusCode.Unauthorized, null, false, "Authentication failed. Check your auth header settings.")]
    [InlineData(HttpStatusCode.Forbidden, null, false, "Authentication failed. Check your auth header settings.")]
    [InlineData(HttpStatusCode.NotFound, "Not Found", false, "Server reachable, but the expected API endpoint was not found (404). Verify the selected backend and URL.")]
    [InlineData(HttpStatusCode.InternalServerError, "Server Error", false, "Server responded with HTTP 500 (Server Error).")]
    [InlineData(HttpStatusCode.BadGateway, "", false, "Server responded with HTTP 502.")]
    public void FormatConnectionTestHttpFailure_ReturnsClearUserMessage(
        HttpStatusCode statusCode,
        string? reasonPhrase,
        bool isComfyCloud,
        string expected)
    {
        // Arrange
        var code = statusCode;
        var reason = reasonPhrase;

        // Act
        var result = BackendConnectionHelper.FormatConnectionTestHttpFailure(code, reason, isComfyCloud);

        // Assert
        Assert.Equal(expected, result);
    }

    [Fact]
    public async Task ProbeConnectionAsync_SubpathBaseUrl_PreservesSubpathAndReturnsSuccess()
    {
        // Arrange
        Uri? capturedUri = null;
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            capturedUri = request.RequestUri;
            var response = new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);

        // Act
        var result = await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            new Uri("https://example.com/forge"),
            "sdapi/v1/options",
            fallbackOn404RelativePath: null,
            "SD Forge Neo",
            isComfyCloud: false,
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal("https://example.com/forge/sdapi/v1/options", capturedUri?.AbsoluteUri);
    }

    [Fact]
    public async Task ProbeConnectionAsync_HtmlResponseOn200_ReturnsFailure()
    {
        // Arrange
        using var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("<html>Login</html>", System.Text.Encoding.UTF8, "text/html")
            }));
        using var client = new HttpClient(handler);

        // Act
        var result = await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            new Uri("https://example.com"),
            "api/system_stats",
            "api/object_info",
            "ComfyUI",
            isComfyCloud: false,
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Contains("unexpected web page", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProbeConnectionAsync_RedirectResponse_ReturnsFailureWithoutFollowing()
    {
        // Arrange
        using var handler = new StubHttpMessageHandler((_, _) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.Found)));
        using var client = new HttpClient(handler);

        // Act
        var result = await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            new Uri("https://example.com"),
            "sdapi/v1/options",
            fallbackOn404RelativePath: null,
            "SD Forge Neo",
            isComfyCloud: false,
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Contains("redirected", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task ProbeConnectionAsync_Primary404_FallsBackToSecondaryPath()
    {
        // Arrange
        var requestedPaths = new List<string>();
        using var handler = new StubHttpMessageHandler((request, _) =>
        {
            requestedPaths.Add(request.RequestUri?.AbsolutePath ?? string.Empty);
            var status = request.RequestUri?.AbsolutePath.EndsWith("system_stats", StringComparison.Ordinal) == true
                ? HttpStatusCode.NotFound
                : HttpStatusCode.OK;
            var response = new HttpResponseMessage(status)
            {
                Content = new StringContent("{}", System.Text.Encoding.UTF8, "application/json")
            };
            return Task.FromResult(response);
        });
        using var client = new HttpClient(handler);

        // Act
        var result = await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            new Uri("https://example.com/comfy"),
            "api/system_stats",
            "api/object_info",
            "ComfyUI",
            isComfyCloud: false,
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        // Assert
        Assert.True(result.IsSuccess);
        Assert.Equal(["/comfy/api/system_stats", "/comfy/api/object_info"], requestedPaths);
    }

    [Fact]
    public async Task ProbeConnectionAsync_TimeoutOnComfyCloud_ReturnsCloudSpecificMessage()
    {
        // Arrange
        using var handler = new StubHttpMessageHandler((_, _) => throw new TaskCanceledException("Timed out"));
        using var client = new HttpClient(handler);

        // Act
        var result = await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            new Uri("https://cloud.comfy.org"),
            "api/system_stats",
            "api/object_info",
            "Comfy Cloud",
            isComfyCloud: true,
            TimeSpan.FromSeconds(5),
            CancellationToken.None);

        // Assert
        Assert.False(result.IsSuccess);
        Assert.Contains("Comfy Cloud", result.Message, StringComparison.Ordinal);
        Assert.DoesNotContain("server URL", result.Message, StringComparison.OrdinalIgnoreCase);
    }

    private sealed class StubHttpMessageHandler(Func<HttpRequestMessage, CancellationToken, Task<HttpResponseMessage>> handler) : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            return handler(request, cancellationToken);
        }
    }
}

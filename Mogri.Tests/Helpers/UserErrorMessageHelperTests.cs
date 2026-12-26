using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using Moq;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Xunit;

namespace Mogri.Tests.Helpers;

public class UserErrorMessageHelperTests
{
    [Theory]
    [InlineData(HttpStatusCode.Unauthorized, "Authentication Failed", "credentials")]
    [InlineData(HttpStatusCode.Forbidden, "Access Denied", "permission")]
    [InlineData(HttpStatusCode.NotFound, "Server Endpoint Not Found", "endpoint")]
    [InlineData(HttpStatusCode.RequestTimeout, "Request Timed Out", "too long")]
    [InlineData(HttpStatusCode.TooManyRequests, "Rate Limit Reached", "Too many requests")]
    [InlineData(HttpStatusCode.BadRequest, "Request Rejected", "rejected")]
    [InlineData(HttpStatusCode.UnprocessableEntity, "Request Rejected", "rejected")]
    [InlineData(HttpStatusCode.InternalServerError, "Server Error", "server logs")]
    [InlineData(HttpStatusCode.BadGateway, "Server Error", "server logs")]
    public void FromException_WithHttpStatusCode_ReturnsPlainLanguageMessageAndDetails(
        HttpStatusCode statusCode,
        string expectedTitle,
        string expectedSnippet)
    {
        // Arrange
        var ex = new HttpRequestException("Response status code does not indicate success.", null, statusCode);

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal(expectedTitle, result.Title);
        Assert.Contains(expectedSnippet, result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.NotNull(result.TechnicalDetails);
        Assert.Contains(((int)statusCode).ToString(), result.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void FromException_WithApiExceptionResponseStatusCode_MapsStatusCode()
    {
        // Arrange
        var ex = new FakeApiException(401, "Unauthorized body");

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Authentication Failed", result.Title);
        Assert.NotNull(result.TechnicalDetails);
        Assert.Contains("401", result.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void FromException_WithSocketException_ReturnsConnectionError()
    {
        // Arrange
        var ex = new HttpRequestException("Connection refused", new SocketException((int)SocketError.ConnectionRefused));

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Connection Error", result.Title);
        Assert.Contains("Unable to reach the server", result.Message, StringComparison.Ordinal);
        Assert.Equal("Connection refused", result.TechnicalDetails);
    }

    [Fact]
    public void FromException_WithWebSocketException_ReturnsConnectionInterrupted()
    {
        // Arrange
        var ex = new WebSocketException("Remote party closed the WebSocket connection.");

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Connection Interrupted", result.Title);
        Assert.Contains("connection to the server was lost", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ex.Message, result.TechnicalDetails);
    }

    [Fact]
    public void FromException_WithTimeoutOrTaskCanceled_ReturnsTimedOut()
    {
        // Arrange
        var timeoutEx = new TimeoutException("Timed out waiting for response.");
        var canceledEx = new TaskCanceledException("HttpClient timeout elapsed.");

        // Act
        var timeoutResult = UserErrorMessageHelper.FromException(timeoutEx);
        var canceledResult = UserErrorMessageHelper.FromException(canceledEx);

        // Assert
        Assert.Equal("Request Timed Out", timeoutResult.Title);
        Assert.Equal("Request Timed Out", canceledResult.Title);
    }

    [Fact]
    public void FromException_WithIoException_ReturnsStorageError()
    {
        // Arrange
        var ex = new IOException("Disk full");

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Storage Error", result.Title);
        Assert.Equal("Disk full", result.TechnicalDetails);
    }

    [Fact]
    public void FromException_WithOutOfMemoryMessage_ReturnsServerOutOfMemory()
    {
        // Arrange
        var ex = new InvalidOperationException("ComfyUI Error: CUDA out of memory. Tried to allocate 2.00 GiB");

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Server Out of Memory", result.Title);
        Assert.Contains("smaller resolution", result.Message, StringComparison.OrdinalIgnoreCase);
        Assert.Equal(ex.Message, result.TechnicalDetails);
    }

    [Fact]
    public void FromException_WithUnknownException_UsesFallbackAndPreservesDetails()
    {
        // Arrange
        var ex = new InvalidOperationException("Unexpected boom");

        // Act
        var result = UserErrorMessageHelper.FromException(ex, "Custom fallback message.", "Save Error");

        // Assert
        Assert.Equal("Save Error", result.Title);
        Assert.Equal("Custom fallback message.", result.Message);
        Assert.Equal("Unexpected boom", result.TechnicalDetails);
    }

    [Theory]
    [InlineData("SocketException: host unreachable", "Connection Error")]
    [InlineData("A network error occurred", "Connection Error")]
    [InlineData("WebException: failed", "Connection Error")]
    [InlineData("Invalid Workflow (400): bad node", "Request Rejected")]
    [InlineData("Connection closed unexpectedly before generation completed.", "Connection Interrupted")]
    [InlineData("CUDA out of memory", "Server Out of Memory")]
    [InlineData("HTTP 503 Service Unavailable", "Server Error")]
    [InlineData("Request timed out", "Request Timed Out")]
    public void FromErrorMessage_WithKnownRawErrors_ReturnsFriendlyTitle(string raw, string expectedTitle)
    {
        // Arrange & Act
        var result = UserErrorMessageHelper.FromErrorMessage(raw, "Fallback");

        // Assert
        Assert.Equal(expectedTitle, result.Title);
        Assert.Equal(raw, result.TechnicalDetails);
    }

    [Fact]
    public async Task DisplayErrorAsync_WithDetailsAndUserTapsDetails_ShowsDetailsDialog()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Server Error", "Friendly text", "Details", "OK"))
            .ReturnsAsync(true);
        popupService
            .Setup(p => p.DisplayAlertAsync("Error Details", "Raw stack hint", "OK"))
            .Returns(Task.CompletedTask);
        var error = new UserErrorMessage("Server Error", "Friendly text", "Raw stack hint");

        // Act
        await popupService.Object.DisplayErrorAsync(error);

        // Assert
        popupService.Verify(p => p.DisplayAlertAsync("Server Error", "Friendly text", "Details", "OK"), Times.Once);
        popupService.Verify(p => p.DisplayAlertAsync("Error Details", "Raw stack hint", "OK"), Times.Once);
    }

    [Fact]
    public async Task DisplayErrorAsync_WithDetailsAndUserTapsOk_DoesNotShowDetailsDialog()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Error", "Friendly text", "Details", "OK"))
            .ReturnsAsync(false);
        var error = new UserErrorMessage("Error", "Friendly text", "Raw hint");

        // Act
        await popupService.Object.DisplayErrorAsync(error);

        // Assert
        popupService.Verify(p => p.DisplayAlertAsync("Error", "Friendly text", "Details", "OK"), Times.Once);
        popupService.Verify(p => p.DisplayAlertAsync("Error Details", It.IsAny<string>(), "OK"), Times.Never);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("Friendly text")]
    public async Task DisplayErrorAsync_WithoutDistinctDetails_ShowsSingleOkAlert(string? details)
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Error", "Friendly text", "OK"))
            .Returns(Task.CompletedTask);
        var error = new UserErrorMessage("Error", "Friendly text", details);

        // Act
        await popupService.Object.DisplayErrorAsync(error);

        // Assert
        popupService.Verify(p => p.DisplayAlertAsync("Error", "Friendly text", "OK"), Times.Once);
        popupService.Verify(p => p.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), "Details", "OK"), Times.Never);
    }

    [Fact]
    public void FromException_WithHttp500AndOutOfMemory_PrioritizesOutOfMemory()
    {
        // Arrange
        var ex = new HttpRequestException("CUDA out of memory while allocating tensor", null, HttpStatusCode.InternalServerError);

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Server Out of Memory", result.Title);
    }

    [Fact]
    public void FromErrorMessage_WithParenthesizedDimension_DoesNotMisclassifyAsHttpStatusCode()
    {
        // Arrange
        var raw = "Expected shape(512, 768) in node(404)";

        // Act
        var result = UserErrorMessageHelper.FromErrorMessage(raw, "Fallback failure", "Generation Error");

        // Assert
        Assert.Equal("Generation Error", result.Title);
        Assert.Equal("Fallback failure", result.Message);
    }

    [Fact]
    public void FromException_WithUserCanceledOperation_ReturnsOperationCancelled()
    {
        // Arrange
        using var cts = new CancellationTokenSource();
        cts.Cancel();
        var ex = new OperationCanceledException("User cancelled", cts.Token);

        // Act
        var result = UserErrorMessageHelper.FromException(ex);

        // Assert
        Assert.Equal("Operation Cancelled", result.Title);
        Assert.Null(result.TechnicalDetails);
    }

    [Fact]
    public void FromException_WithWrappedGenericApiError_PreservesInnerMessage()
    {
        // Arrange
        var inner = new FakeApiException(500, "Model file corrupt");
        var outer = new Exception("ComfyUI API Error", inner);

        // Act
        var result = UserErrorMessageHelper.FromException(outer);

        // Assert
        Assert.Equal("Server Error", result.Title);
        Assert.NotNull(result.TechnicalDetails);
        Assert.Contains("ComfyUI API Error", result.TechnicalDetails, StringComparison.Ordinal);
        Assert.Contains("Model file corrupt", result.TechnicalDetails, StringComparison.Ordinal);
    }

    [Fact]
    public void FromException_WithCredentialsInMessage_RedactsSecretsAndTruncates()
    {
        // Arrange
        var padding = new string('x', 700);
        var ex = new InvalidOperationException($"Failed https://alice:secret@host.local?api_key=abc123 Authorization: Bearer my-token\n{padding}");

        // Act
        var result = UserErrorMessageHelper.FromException(ex, "Request failed.");

        // Assert
        Assert.NotNull(result.TechnicalDetails);
        Assert.DoesNotContain("secret", result.TechnicalDetails, StringComparison.Ordinal);
        Assert.DoesNotContain("abc123", result.TechnicalDetails, StringComparison.Ordinal);
        Assert.DoesNotContain("my-token", result.TechnicalDetails, StringComparison.Ordinal);
        Assert.EndsWith("...", result.TechnicalDetails, StringComparison.Ordinal);
    }

    private sealed class FakeApiException(int statusCode, string message) : Exception(message)
    {
        public int ResponseStatusCode { get; } = statusCode;
    }
}

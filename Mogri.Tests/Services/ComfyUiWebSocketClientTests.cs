using Mogri.Services.ComfyUi;
using Xunit;

namespace Mogri.Tests.Services;

public class ComfyUiWebSocketClientTests
{
    [Fact]
    public async Task Dispose_WhenCalledMultipleTimes_IsIdempotentAndBlocksConnectAsync()
    {
        // Arrange
        var client = new ComfyUiWebSocketClient("http://localhost:8188", "test-client");

        // Act
        client.Dispose();
        var secondDisposeException = Record.Exception(client.Dispose);
        var connectException = await Record.ExceptionAsync(() => client.ConnectAsync(CancellationToken.None));

        // Assert
        Assert.Null(secondDisposeException);
        Assert.IsType<ObjectDisposedException>(connectException);
    }

    [Fact]
    public async Task DisposeAsync_WhenCalledMultipleTimes_IsIdempotentAndBlocksConnectAsync()
    {
        // Arrange
        var client = new ComfyUiWebSocketClient("http://localhost:8188", "test-client");

        // Act
        await client.DisposeAsync();
        var secondDisposeException = await Record.ExceptionAsync(() => client.DisposeAsync().AsTask());
        var connectException = await Record.ExceptionAsync(() => client.ConnectAsync(CancellationToken.None));

        // Assert
        Assert.Null(secondDisposeException);
        Assert.IsType<ObjectDisposedException>(connectException);
    }
}

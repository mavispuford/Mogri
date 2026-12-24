using System.Runtime.CompilerServices;
using Moq;
using Mogri.Coordinators;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.Platforms.iOS.Coordinators;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class GenerationTaskCoordinatorTests
{
    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelAsync_DuringActiveGeneration_CancelsTokenAndInterruptsBackend(bool useIosCoordinator)
    {
        // Arrange
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var tokenCancelled = false;

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator
            .Setup(c => c.SubmitImageRequestAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns((PromptSettings _, CancellationToken ct) => WaitForCancellationStreamAsync(started, () => tokenCancelled = true, ct));
        imageGenerationCoordinator
            .Setup(c => c.CancelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var coordinator = CreateCoordinator(useIosCoordinator, imageGenerationCoordinator.Object);
        var request = CreateRequest();

        // Act
        var startTask = coordinator.StartAsync(request);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        await coordinator.CancelAsync();
        await startTask.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.True(tokenCancelled);
        Assert.False(coordinator.IsRunning);
        Assert.NotNull(coordinator.LastResult);
        Assert.False(coordinator.LastResult!.Success);
        Assert.Equal("Generation cancelled.", coordinator.LastResult.ErrorMessage);
        imageGenerationCoordinator.Verify(c => c.CancelAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelAsync_RacingWithCompletion_DoesNotThrow(bool useIosCoordinator)
    {
        // Arrange
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator
            .Setup(c => c.SubmitImageRequestAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns((PromptSettings _, CancellationToken _) => EmptyStreamAsync());
        imageGenerationCoordinator
            .Setup(c => c.CancelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        var coordinator = CreateCoordinator(useIosCoordinator, imageGenerationCoordinator.Object);
        var request = CreateRequest();

        // Act
        await coordinator.StartAsync(request);
        var exception = await Record.ExceptionAsync(coordinator.CancelAsync);

        // Assert
        Assert.Null(exception);
        Assert.False(coordinator.IsRunning);
        imageGenerationCoordinator.Verify(c => c.CancelAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task CancelAsync_WhenBackendInterruptThrows_DoesNotThrow(bool useIosCoordinator)
    {
        // Arrange
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator
            .Setup(c => c.SubmitImageRequestAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns((PromptSettings _, CancellationToken ct) => WaitForCancellationStreamAsync(started, () => { }, ct));
        imageGenerationCoordinator
            .Setup(c => c.CancelAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Backend unavailable"));

        var coordinator = CreateCoordinator(useIosCoordinator, imageGenerationCoordinator.Object);
        var request = CreateRequest();

        // Act
        var startTask = coordinator.StartAsync(request);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var exception = await Record.ExceptionAsync(coordinator.CancelAsync);
        await startTask.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.Null(exception);
        Assert.False(coordinator.IsRunning);
        Assert.NotNull(coordinator.LastResult);
        Assert.False(coordinator.LastResult!.Success);
        imageGenerationCoordinator.Verify(c => c.CancelAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    private static IGenerationTaskCoordinator CreateCoordinator(
        bool useIosCoordinator,
        IImageGenerationCoordinator imageGenerationCoordinator)
    {
        var fileService = new Mock<IFileService>();
        var imageService = new Mock<IImageService>();

        return useIosCoordinator
            ? new IosGenerationTaskCoordinator(imageGenerationCoordinator, fileService.Object, imageService.Object)
            : new GenerationTaskCoordinator(imageGenerationCoordinator, fileService.Object, imageService.Object);
    }

    private static GenerationTaskRequest CreateRequest() => new()
    {
        Settings = new PromptSettings(),
        SanitizedPrompt = "test"
    };

    private static async IAsyncEnumerable<ApiResponse> WaitForCancellationStreamAsync(
        TaskCompletionSource<bool> started,
        Action onCancelled,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        started.TrySetResult(true);

        try
        {
            await Task.Delay(Timeout.Infinite, cancellationToken);
        }
        catch (OperationCanceledException)
        {
            onCancelled();
            throw;
        }

        yield break;
    }

    private static async IAsyncEnumerable<ApiResponse> EmptyStreamAsync()
    {
        await Task.CompletedTask;
        yield break;
    }
}

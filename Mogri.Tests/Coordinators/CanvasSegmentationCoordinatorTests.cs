using Moq;
using Mogri.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class CanvasSegmentationCoordinatorTests
{
    [Fact]
    public async Task SetImageAsync_WhenLatestRequestWins_PublishesLatestStateAndCancelsPreviousRequest()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var firstBitmap = CreateBitmap(SKColors.Red);
        using var secondBitmap = CreateBitmap(SKColors.Blue);
        var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondCompleted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var firstToken = CancellationToken.None;
        var callCount = 0;
        CanvasSegmentationImageStateChangedEventArgs? lastState = null;

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, token) =>
            {
                callCount++;

                if (callCount == 1)
                {
                    firstToken = token;
                    firstStarted.TrySetResult(true);
                    await releaseFirst.Task;
                    return true;
                }

                secondCompleted.TrySetResult(true);
                return false;
            });

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        coordinator.ImageStateChanged += (_, args) => lastState = args;

        // Act
        var firstTask = coordinator.SetImageAsync(firstBitmap);
        await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        var secondTask = coordinator.SetImageAsync(secondBitmap);
        await secondCompleted.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await secondTask;

        releaseFirst.TrySetResult(true);
        await firstTask;

        // Assert
        Assert.True(firstToken.IsCancellationRequested);
        Assert.NotNull(lastState);
        Assert.False(lastState!.IsSettingImage);
        Assert.False(lastState.HasSegmentationImage);
    }

    [Fact]
    public async Task DoSegmentationAsync_WithExistingMaskAndRemoveMode_RemovesReturnedPixels()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var currentBitmap = CreateBitmap(SKColors.White);
        using var deltaBitmap = CreateMaskBitmap();

        segmentationService
            .Setup(service => service.DoSegmentation(It.IsAny<SKPoint[]>(), false))
            .ReturnsAsync(deltaBitmap.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationRequest
        {
            Points = [new SKPoint(1, 1)],
            CurrentSegmentationBitmap = currentBitmap,
            SegmentationAdd = false
        };

        // Act
        var result = await coordinator.DoSegmentationAsync(request);

        // Assert
        Assert.NotNull(result);
        using var mergedBitmap = result!.SegmentationBitmap;
        Assert.Equal((byte)255, mergedBitmap.GetPixel(0, 0).Alpha);
        Assert.Equal((byte)0, mergedBitmap.GetPixel(1, 1).Alpha);
    }

    [Fact]
    public async Task InvertMaskAsync_WithoutExistingMask_ReturnsFullMaskUsingServiceColor()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        segmentationService.SetupGet(service => service.MaskColor).Returns(SKColors.Green);

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationInvertRequest
        {
            CurrentSegmentationBitmap = null,
            SourceImageInfo = new SKImageInfo(2, 2)
        };

        // Act
        var result = await coordinator.InvertMaskAsync(request);

        // Assert
        Assert.NotNull(result);
        using var bitmap = result!.SegmentationBitmap;
        Assert.Equal(SKColors.Green, bitmap.GetPixel(0, 0));
        Assert.Equal(SKColors.Green, bitmap.GetPixel(1, 1));
    }

    [Fact]
    public async Task CreateMaskBitmapFromSegmentationAsync_WithBitmap_DelegatesToCanvasBitmapService()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var segmentationBitmap = CreateBitmap(SKColors.White);
        using var maskBitmap = CreateMaskBitmap();

        canvasBitmapService
            .Setup(service => service.CreateMaskBitmapFromSegmentationMask(segmentationBitmap))
            .Returns(maskBitmap.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);

        // Act
        var result = await coordinator.CreateMaskBitmapFromSegmentationAsync(segmentationBitmap);

        // Assert
        Assert.NotNull(result);
        using var ownedResult = result;
        canvasBitmapService.Verify(service => service.CreateMaskBitmapFromSegmentationMask(segmentationBitmap), Times.Once);
    }

    [Fact]
    public void Reset_WhenCalled_DelegatesToSegmentationServiceReset()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);

        // Act
        coordinator.Reset();

        // Assert
        segmentationService.Verify(service => service.Reset(), Times.Once);
    }

    [Fact]
    public async Task ApplyPadding_WhenNoSegmentationDone_ReturnsNull()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);

        // Act
        var result = await coordinator.ApplyPaddingAsync(3);

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task ApplyPadding_WhenMaskExists_DelegatesToCanvasBitmapService()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var deltaBitmap = CreateMaskBitmap();
        using var paddedBitmap = CreateMaskBitmap();

        segmentationService
            .Setup(service => service.DoSegmentation(It.IsAny<SKPoint[]>(), false))
            .ReturnsAsync(deltaBitmap.Copy());

        canvasBitmapService
            .Setup(service => service.ApplyMaskPadding(It.IsAny<SKBitmap>(), 3))
            .Returns(paddedBitmap.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationRequest
        {
            Points = [new SKPoint(1, 1)],
            Padding = 2
        };

        // Do initial segmentation
        await coordinator.DoSegmentationAsync(request);

        // Act
        using var result = await coordinator.ApplyPaddingAsync(3);

        // Assert
        Assert.NotNull(result);
        canvasBitmapService.Verify(service => service.ApplyMaskPadding(It.IsAny<SKBitmap>(), 3), Times.Once);
    }

    [Fact]
    public async Task InvertMaskAsync_WithExistingMask_InvertsAndReturnsPaddedMask()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var initialMask = CreateBitmap(SKColors.Red);
        using var invertedMask = CreateBitmap(SKColors.Blue);

        segmentationService
            .Setup(service => service.InvertMask(It.IsAny<SKBitmap>()))
            .Returns(() => invertedMask.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationInvertRequest
        {
            CurrentSegmentationBitmap = initialMask,
            Padding = 0
        };

        // Act
        var result = await coordinator.InvertMaskAsync(request);

        // Assert
        Assert.NotNull(result);
        using var resultBitmap = result!.SegmentationBitmap;
        Assert.Equal(SKColors.Blue, resultBitmap.GetPixel(0, 0));
        segmentationService.Verify(service => service.Reset(), Times.Once);
    }

    [Fact]
    public async Task InvertMaskAsync_WhenServiceReturnsNull_ReturnsNull()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var currentMask = CreateBitmap(SKColors.Red);

        segmentationService
            .Setup(service => service.InvertMask(It.IsAny<SKBitmap>()))
            .Returns((SKBitmap)null!);

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationInvertRequest
        {
            CurrentSegmentationBitmap = currentMask,
            Padding = 0
        };

        // Act
        var result = await coordinator.InvertMaskAsync(request);

        // Assert
        Assert.Null(result);
        segmentationService.Verify(service => service.Reset(), Times.Once);
    }

    [Fact]
    public async Task InvertMaskAsync_WhenResetRacesWithInvert_DoesNotThrow()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var currentMask = CreateBitmap(SKColors.Red);
        using var invertedMask = CreateBitmap(SKColors.Blue);

        segmentationService
            .Setup(service => service.InvertMask(It.IsAny<SKBitmap>()))
            .Returns(() => invertedMask.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var request = new CanvasSegmentationInvertRequest
        {
            CurrentSegmentationBitmap = currentMask,
            Padding = 0
        };

        // Act
        CanvasSegmentationMaskUpdateResult? result = null;
        var exception = await Record.ExceptionAsync(async () =>
        {
            var invertTask = coordinator.InvertMaskAsync(request);
            coordinator.Reset();
            result = await invertTask;
        });

        // Assert
        Assert.Null(exception);
        result?.SegmentationBitmap.Dispose();
    }

    [Fact]
    public async Task Dispose_CancelsActiveSetImageAndClearsCachedMask()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var bitmap = CreateBitmap(SKColors.Red);
        using var deltaMask = CreateMaskBitmap();
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var capturedToken = CancellationToken.None;

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, token) =>
            {
                capturedToken = token;
                started.TrySetResult(true);
                await release.Task;
                return true;
            });

        segmentationService
            .Setup(service => service.DoSegmentation(It.IsAny<SKPoint[]>(), false))
            .ReturnsAsync(deltaMask.Copy());

        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var setImageTask = coordinator.SetImageAsync(bitmap);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        coordinator.Dispose();
        release.TrySetResult(true);
        await setImageTask;
        var paddedAfterDispose = await coordinator.ApplyPaddingAsync(2);

        // Assert
        Assert.True(capturedToken.IsCancellationRequested);
        Assert.Null(paddedAfterDispose);
    }

    [Fact]
    public async Task InvertMaskAsync_AfterDispose_ReturnsNull()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        coordinator.Dispose();

        // Act
        var result = await coordinator.InvertMaskAsync(new CanvasSegmentationInvertRequest
        {
            SourceImageInfo = new SKImageInfo(2, 2)
        });

        // Assert
        Assert.Null(result);
    }

    [Fact]
    public async Task WaitForPendingSetImageAsync_WhenSetImageInProgress_WaitsUntilComplete()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var bitmap = CreateBitmap(SKColors.Red);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, _) =>
            {
                started.TrySetResult(true);
                await release.Task;
                return true;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var setImageTask = coordinator.SetImageAsync(bitmap);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        var waitTask = coordinator.WaitForPendingSetImageAsync(CancellationToken.None);
        Assert.False(waitTask.IsCompleted);

        release.TrySetResult(true);
        await waitTask.WaitAsync(TimeSpan.FromSeconds(2));
        await setImageTask;

        // Assert
        Assert.True(waitTask.IsCompletedSuccessfully);
    }

    [Fact]
    public async Task WaitForPendingSetImageAsync_WhenCancelled_ThrowsOperationCanceledException()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var bitmap = CreateBitmap(SKColors.Red);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, _) =>
            {
                started.TrySetResult(true);
                await release.Task;
                return true;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var setImageTask = coordinator.SetImageAsync(bitmap);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        using var cts = new CancellationTokenSource();
        cts.Cancel();

        // Act & Assert
        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => coordinator.WaitForPendingSetImageAsync(cts.Token));

        release.TrySetResult(true);
        await setImageTask;
    }

    [Fact]
    public async Task DoSegmentationAsync_AddThenSubtractWithoutReset_PreservesRawMaskWithoutDoublePadding()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var firstMask = CreateBitmap(SKColors.Transparent);
        firstMask.SetPixel(0, 0, SKColors.Red);
        using var secondMask = CreateBitmap(SKColors.Transparent);
        secondMask.SetPixel(1, 1, SKColors.Red);
        var paddedInputs = new List<SKColor>();
        var callCount = 0;

        segmentationService
            .Setup(service => service.DoSegmentation(It.IsAny<SKPoint[]>(), false))
            .ReturnsAsync(() => ++callCount == 1 ? firstMask.Copy() : secondMask.Copy());

        canvasBitmapService
            .Setup(service => service.ApplyMaskPadding(It.IsAny<SKBitmap>(), 2))
            .Returns<SKBitmap, int>((raw, _) =>
            {
                // Record a sentinel pixel at (1, 0) that padding adds, so double-padding would carry it into the next call.
                paddedInputs.Add(raw.GetPixel(1, 0));
                var padded = raw.Copy();
                padded.SetPixel(1, 0, SKColors.Red);
                return padded;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);

        // Act
        using var firstResult = (await coordinator.DoSegmentationAsync(new CanvasSegmentationRequest
        {
            Points = [new SKPoint(0, 0)],
            SegmentationAdd = true,
            Padding = 2
        }))!.SegmentationBitmap;

        using var secondResult = (await coordinator.DoSegmentationAsync(new CanvasSegmentationRequest
        {
            Points = [new SKPoint(1, 1)],
            CurrentSegmentationBitmap = firstResult,
            SegmentationAdd = false,
            Padding = 2
        }))!.SegmentationBitmap;

        // Assert
        Assert.Equal(2, paddedInputs.Count);
        Assert.Equal((byte)0, paddedInputs[0].Alpha);
        Assert.Equal((byte)0, paddedInputs[1].Alpha);
    }

    [Fact]
    public async Task InvalidateImage_CancelsPendingSetImageAndClearsState()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var bitmap = CreateBitmap(SKColors.Red);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var capturedToken = CancellationToken.None;
        CanvasSegmentationImageStateChangedEventArgs? lastState = null;

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, token) =>
            {
                capturedToken = token;
                started.TrySetResult(true);
                await release.Task;
                return true;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        coordinator.ImageStateChanged += (_, args) => lastState = args;

        var setImageTask = coordinator.SetImageAsync(bitmap);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        coordinator.InvalidateImage();
        release.TrySetResult(true);
        await setImageTask;

        // Assert
        Assert.True(capturedToken.IsCancellationRequested);
        Assert.False(coordinator.HasSegmentationImage);
        Assert.NotNull(lastState);
        Assert.False(lastState!.HasSegmentationImage);
        Assert.False(lastState.IsSettingImage);
    }

    [Fact]
    public async Task UnloadAsync_CancelsPendingSetImageAndCallsUnloadModel()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var bitmap = CreateBitmap(SKColors.Red);
        var started = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var release = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var capturedToken = CancellationToken.None;

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, token) =>
            {
                capturedToken = token;
                started.TrySetResult(true);
                await release.Task;
                return false;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var setImageTask = coordinator.SetImageAsync(bitmap);
        await started.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        var unloadTask = coordinator.UnloadAsync();
        await Task.Delay(25);
        Assert.True(capturedToken.IsCancellationRequested);
        segmentationService.Verify(service => service.UnloadModel(), Times.Never);

        release.TrySetResult(true);
        await unloadTask.WaitAsync(TimeSpan.FromSeconds(2));
        await setImageTask;

        // Assert
        Assert.False(coordinator.HasSegmentationImage);
        segmentationService.Verify(service => service.UnloadModel(), Times.Once);
    }

    [Fact]
    public async Task UnloadAsync_WhenNewSetImageStartsBeforeUnloadRuns_SkipsStaleUnload()
    {
        // Arrange
        var canvasBitmapService = new Mock<ICanvasBitmapService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var firstBitmap = CreateBitmap(SKColors.Red);
        using var secondBitmap = CreateBitmap(SKColors.Blue);
        var firstStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseFirst = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var callCount = 0;

        segmentationService
            .Setup(service => service.SetImage(It.IsAny<SKBitmap>(), It.IsAny<CancellationToken>()))
            .Returns<SKBitmap, CancellationToken>(async (_, _) =>
            {
                if (Interlocked.Increment(ref callCount) == 1)
                {
                    firstStarted.TrySetResult(true);
                    await releaseFirst.Task;
                    return false;
                }

                return true;
            });

        using var coordinator = new CanvasSegmentationCoordinator(canvasBitmapService.Object, segmentationService.Object);
        var firstSetTask = coordinator.SetImageAsync(firstBitmap);
        await firstStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        var unloadTask = coordinator.UnloadAsync();
        var secondSetTask = coordinator.SetImageAsync(secondBitmap);
        releaseFirst.TrySetResult(true);
        await Task.WhenAll(firstSetTask, unloadTask, secondSetTask).WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        segmentationService.Verify(service => service.UnloadModel(), Times.Never);
        Assert.True(coordinator.HasSegmentationImage);
    }

    private static SKBitmap CreateBitmap(SKColor color)
    {
        var bitmap = new SKBitmap(2, 2);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(color);
        return bitmap;
    }

    private static SKBitmap CreateMaskBitmap()
    {
        var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.White);
        bitmap.SetPixel(0, 0, SKColors.Transparent);
        return bitmap;
    }
}
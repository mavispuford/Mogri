using System.Runtime.CompilerServices;
using Moq;
using Mogri.Coordinators;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.Platforms.iOS.Coordinators;
using Mogri.ViewModels;
using SkiaSharp;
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

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenBatchReturnsFewerSeedsThanImages_RecordsSequentialSeedsInMetadata(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var response = CreateGenerationResponse(imageCount: 3, seeds: [100]);
        var coordinator = CreateCoordinator(useIosCoordinator, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: 100);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([100L, 101L, 102L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(3, savedFiles.Count);
        Assert.Equal(100L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(101L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
        Assert.Equal(102L, (await ReadSettingsAsync(savedFiles[2].Bytes))?.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenRandomRequestSeedAndSingleReturnedSeed_IncrementsFromReturnedSeed(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var response = CreateGenerationResponse(imageCount: 3, seeds: [987654]);
        var coordinator = CreateCoordinator(useIosCoordinator, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: -1);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([987654L, 987655L, 987656L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(987654L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(987655L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
        Assert.Equal(987656L, (await ReadSettingsAsync(savedFiles[2].Bytes))?.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenSeedsListIsEmpty_FallsBackToSequentialRequestSeed(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var response = CreateGenerationResponse(imageCount: 3, seeds: []);
        var coordinator = CreateCoordinator(useIosCoordinator, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: 500);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([500L, 501L, 502L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(500L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(501L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
        Assert.Equal(502L, (await ReadSettingsAsync(savedFiles[2].Bytes))?.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenSeedsNullAndRequestSeedIsRandom_PreservesRandomSeed(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var response = CreateGenerationResponse(imageCount: 2, seeds: null);
        var coordinator = CreateCoordinator(useIosCoordinator, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: -1);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([-1L, -1L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(-1L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(-1L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenHttpTimeoutOccurs_ReportsTimedOutErrorInsteadOfCancelled(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var generationCoordinator = new Mock<IImageGenerationCoordinator>();
        generationCoordinator
            .Setup(c => c.SubmitImageRequestAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns(ThrowTimeoutAsync());
        var coordinator = CreateCoordinator(useIosCoordinator, generationCoordinator.Object, savedFiles);
        var request = CreateRequest(seed: 1);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.False(result!.Success);
        Assert.Equal("Request Timed Out", result.ErrorTitle);
        Assert.NotEqual("Generation cancelled.", result.ErrorMessage);
        Assert.Empty(savedFiles);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task StartAsync_WhenBackendReturnsAllSeeds_UsesExactReturnedSeeds(bool useIosCoordinator)
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var response = CreateGenerationResponse(imageCount: 3, seeds: [10, 20, 30]);
        var coordinator = CreateCoordinator(useIosCoordinator, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: 1);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([10L, 20L, 30L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(10L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(20L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
        Assert.Equal(30L, (await ReadSettingsAsync(savedFiles[2].Bytes))?.Seed);
    }

    [Fact]
    public async Task StartAsync_WithBinaryImageBytes_SavesImagesWithResolvedSeedsAndMetadata()
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var pngBytes = CreateTinyPngBytes();
        var response = new ApiResponse
        {
            Progress = 1.0,
            ResponseObject = new GenerationResponse
            {
                ImageBytes = [pngBytes, pngBytes],
                Seeds = [77, 88]
            }
        };
        var coordinator = CreateCoordinator(useIosCoordinator: false, CreateSingleResponseCoordinator(response), savedFiles);
        var request = CreateRequest(seed: 1);

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal([77L, 88L], result.Images.Select(i => i.Settings.Seed).ToArray());
        Assert.Equal(2, savedFiles.Count);
        Assert.Equal(77L, (await ReadSettingsAsync(savedFiles[0].Bytes))?.Seed);
        Assert.Equal(88L, (await ReadSettingsAsync(savedFiles[1].Bytes))?.Seed);
    }

    [Fact]
    public void ResolveImageSeed_WhenIncrementWouldOverflowLongMaxValue_ReturnsBaseSeedWithoutOverflow()
    {
        // Arrange
        var fromReturnedSeed = 0L;
        var fromRequestSeed = 0L;

        // Act
        fromReturnedSeed = GenerationTaskResultHelper.ResolveImageSeed([long.MaxValue], 0, responseImageIndex: 2, overallImageIndex: 2);
        fromRequestSeed = GenerationTaskResultHelper.ResolveImageSeed(null, long.MaxValue, responseImageIndex: 1, overallImageIndex: 1);

        // Assert
        Assert.Equal(long.MaxValue, fromReturnedSeed);
        Assert.Equal(long.MaxValue, fromRequestSeed);
    }

    [Fact]
    public async Task StartAsync_SavesJpegThumbnailAndRecordsHistoryEntityWithCombinedPrompts()
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var addedEntities = new List<HistoryEntity>();
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>()))
            .ReturnsAsync((string fileName, Stream stream) =>
            {
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                savedFiles.Add((fileName, copy.ToArray()));
                return $"/cache/{fileName}";
            });
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(It.IsAny<string>(), It.IsAny<byte[]>()))
            .ReturnsAsync((string fileName, byte[] bytes) =>
            {
                savedFiles.Add((fileName, bytes));
                return $"/cache/{fileName}";
            });

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(s => s.CreateJpegThumbnailBytes(It.IsAny<Stream>(), HistoryThumbnailHelper.DefaultThumbnailSize, HistoryThumbnailHelper.DefaultThumbnailSize, HistoryThumbnailHelper.DefaultJpegQuality))
            .Returns(jpegBytes);

        var historyService = new Mock<IHistoryService>();
        historyService
            .Setup(h => h.AddItemAsync(It.IsAny<HistoryEntity>()))
            .Callback<HistoryEntity>(addedEntities.Add)
            .Returns(Task.CompletedTask);

        var response = CreateGenerationResponse(imageCount: 1, seeds: [42]);
        var coordinator = new GenerationTaskCoordinator(
            CreateSingleResponseCoordinator(response),
            fileService.Object,
            imageService.Object,
            historyService.Object);

        var request = new GenerationTaskRequest
        {
            SanitizedPrompt = "sunset",
            Settings = new PromptSettings
            {
                Seed = 42,
                Prompt = "a sunset",
                NegativePrompt = "blurry",
                PromptStyles =
                [
                    new PromptStyleViewModel { Name = "Style", Prompt = "cinematic", NegativePrompt = "watermark" }
                ]
            }
        };

        // Act
        await coordinator.StartAsync(request);

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Equal(2, savedFiles.Count);
        var imageFileName = savedFiles[0].FileName;
        var expectedThumbName = HistoryThumbnailHelper.GetJpegThumbnailFileName(imageFileName);
        Assert.Equal(expectedThumbName, savedFiles[1].FileName);
        Assert.Equal(jpegBytes, savedFiles[1].Bytes);

        var entity = Assert.Single(addedEntities);
        Assert.Equal(imageFileName, entity.ImageFileName);
        Assert.Equal(expectedThumbName, entity.ThumbnailFileName);
        Assert.Contains("a sunset", entity.UserPrompt);
        Assert.Contains("cinematic", entity.UserPrompt);
        Assert.Contains("blurry", entity.NegativePrompt);
        Assert.Contains("watermark", entity.NegativePrompt);
        Assert.False(entity.IsHidden);
    }

    [Fact]
    public async Task StartAsync_WhenThumbnailAndHistoryFail_StillCompletesGenerationSuccessfully()
    {
        // Arrange
        var savedFiles = new List<(string FileName, byte[] Bytes)>();
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>()))
            .ReturnsAsync((string fileName, Stream stream) =>
            {
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                savedFiles.Add((fileName, copy.ToArray()));
                return $"/cache/{fileName}";
            });

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(s => s.CreateJpegThumbnailBytes(It.IsAny<Stream>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()))
            .Throws(new InvalidOperationException("Thumbnail failed"));

        var historyService = new Mock<IHistoryService>();
        historyService
            .Setup(h => h.AddItemAsync(It.IsAny<HistoryEntity>()))
            .ThrowsAsync(new InvalidOperationException("DB failed"));

        var response = CreateGenerationResponse(imageCount: 1, seeds: [99]);
        var coordinator = new GenerationTaskCoordinator(
            CreateSingleResponseCoordinator(response),
            fileService.Object,
            imageService.Object,
            historyService.Object);

        // Act
        await coordinator.StartAsync(CreateRequest(seed: 99));

        // Assert
        var result = coordinator.LastResult;
        Assert.NotNull(result);
        Assert.True(result!.Success);
        Assert.Single(result.Images);
        Assert.Single(savedFiles);
    }

    private static async IAsyncEnumerable<ApiResponse> ThrowTimeoutAsync()
    {
        await Task.Yield();
        throw new TaskCanceledException("The request was canceled due to the configured HttpClient.Timeout.");
#pragma warning disable CS0162
        yield break;
#pragma warning restore CS0162
    }

    private static IGenerationTaskCoordinator CreateCoordinator(
        bool useIosCoordinator,
        IImageGenerationCoordinator imageGenerationCoordinator,
        List<(string FileName, byte[] Bytes)>? savedFiles = null)
    {
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(It.IsAny<string>(), It.IsAny<byte[]>()))
            .ReturnsAsync((string fileName, byte[] bytes) =>
            {
                savedFiles?.Add((fileName, bytes));
                return $"/cache/{fileName}";
            });
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>()))
            .ReturnsAsync((string fileName, Stream stream) =>
            {
                using var copy = new MemoryStream();
                stream.CopyTo(copy);
                savedFiles?.Add((fileName, copy.ToArray()));
                return $"/cache/{fileName}";
            });

        var imageService = new Mock<IImageService>();
        var historyService = new Mock<IHistoryService>();

        return useIosCoordinator
            ? new IosGenerationTaskCoordinator(imageGenerationCoordinator, fileService.Object, imageService.Object, historyService.Object)
            : new GenerationTaskCoordinator(imageGenerationCoordinator, fileService.Object, imageService.Object, historyService.Object);
    }

    private static IImageGenerationCoordinator CreateSingleResponseCoordinator(ApiResponse response)
    {
        var mock = new Mock<IImageGenerationCoordinator>();
        mock.Setup(c => c.SubmitImageRequestAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns((PromptSettings _, CancellationToken _) => SingleResponseStreamAsync(response));
        return mock.Object;
    }

    private static GenerationTaskRequest CreateRequest(long seed = -1) => new()
    {
        Settings = new PromptSettings { Seed = seed },
        SanitizedPrompt = "test"
    };

    private static ApiResponse CreateGenerationResponse(int imageCount, List<long>? seeds)
    {
        var pngBase64 = CreateTinyPngBase64();
        return new ApiResponse
        {
            Progress = 1.0,
            ResponseObject = new GenerationResponse
            {
                Images = Enumerable.Repeat(pngBase64, imageCount).ToList(),
                Seeds = seeds
            }
        };
    }

    private static byte[] CreateTinyPngBytes()
    {
        using var bitmap = new SKBitmap(1, 1);
        using var image = SKImage.FromBitmap(bitmap);
        using var data = image.Encode(SKEncodedImageFormat.Png, 100);
        return data.ToArray();
    }

    private static string CreateTinyPngBase64()
    {
        return Convert.ToBase64String(CreateTinyPngBytes());
    }

    private static async Task<PromptSettings?> ReadSettingsAsync(byte[] pngBytes)
    {
        using var stream = new MemoryStream(pngBytes);
        return await PngMetadataHelper.ReadSettingsFromStreamAsync(stream);
    }

    private static async IAsyncEnumerable<ApiResponse> SingleResponseStreamAsync(ApiResponse response)
    {
        await Task.CompletedTask;
        yield return response;
    }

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

using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Models;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui.Controls;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class ResourceLifecycleTests
{
    [Fact]
    public async Task HistoryItemSave_WithStream_DisposesStream()
    {
        // Arrange
        var stream = new DisposableTrackingMemoryStream([1, 2, 3]);
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("history.png"))
            .ReturnsAsync(stream);
        fileService
            .Setup(service => service.WriteImageFileToExternalStorageAsync("history.png", stream, true))
            .Returns(Task.CompletedTask);

        var historyItem = CreateHistoryItem("history.png");
        var viewModel = CreateHistoryItemPopupViewModel(fileService: fileService);
        viewModel.HistoryItem = historyItem.Object;

        // Act
        await viewModel.SaveCommand.ExecuteAsync(null);

        // Assert
        Assert.True(stream.IsDisposed);
    }

    [Fact]
    public async Task HistoryItemSendToCanvas_WithStream_DisposesStream()
    {
        // Arrange
        var stream = new DisposableTrackingMemoryStream([1, 2, 3]);
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("history.png"))
            .ReturnsAsync(stream);

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()))
            .Returns(Task.CompletedTask);

        var historyItem = CreateHistoryItem("history.png");
        var viewModel = CreateHistoryItemPopupViewModel(popupService: popupService, fileService: fileService);
        viewModel.HistoryItem = historyItem.Object;

        // Act
        await viewModel.SendToCanvasCommand.ExecuteAsync(null);

        // Assert
        Assert.True(stream.IsDisposed);
    }

    [Fact]
    public async Task HistoryItemSwipe_WhenReplacingFullImageSource_DisposesPreviousBitmap()
    {
        // Arrange
        var firstItem = CreateHistoryItem("first.png");
        var secondItem = CreateHistoryItem("second.png");
        var firstBitmap = new SKBitmap(32, 32);
        var secondBitmap = new SKBitmap(32, 32);
        var firstLoaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("first.png"))
            .ReturnsAsync(() => new MemoryStream([1]));
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("second.png"))
            .ReturnsAsync(() => new MemoryStream([2]));

        var imageService = new Mock<IImageService>();
        imageService
            .SetupSequence(service => service.GetSkBitmapFromStream(It.IsAny<Stream>()))
            .Returns(firstBitmap)
            .Returns(secondBitmap);
        imageService
            .Setup(service => service.GetResizedSKBitmap(It.IsAny<SKBitmap>(), It.IsAny<int>(), It.IsAny<int>(), true, true))
            .Returns<SKBitmap, int, int, bool, bool>((bitmap, _, _, _, _) => bitmap);

        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                return Task.CompletedTask;
            });

        var viewModel = CreateHistoryItemPopupViewModel(
            fileService: fileService,
            imageService: imageService,
            mainThreadService: mainThreadService);
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(HistoryItemPopupViewModel.FullImageSource) &&
                viewModel.FullImageSource is SKBitmapImageSource skSource)
            {
                if (ReferenceEquals(skSource.Bitmap, firstBitmap))
                {
                    firstLoaded.TrySetResult(true);
                }
                else if (ReferenceEquals(skSource.Bitmap, secondBitmap))
                {
                    secondLoaded.TrySetResult(true);
                }
            }
        };

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.HistoryItems, new List<IHistoryItemViewModel> { firstItem.Object, secondItem.Object } },
            { NavigationParams.HistoryItem, firstItem.Object }
        });

        await firstLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        viewModel.NextItemCommand.Execute(null);
        await secondLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.Equal(IntPtr.Zero, firstBitmap.Handle);
        Assert.NotEqual(IntPtr.Zero, secondBitmap.Handle);

        await viewModel.OnDisappearingAsync();
    }

    [Fact]
    public async Task HistoryItemOnDisappearingAsync_WithLoadedBitmap_DisposesBitmapAndClearsSource()
    {
        // Arrange
        var bitmap = new SKBitmap(32, 32);
        var loaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("item.png"))
            .ReturnsAsync(() => new MemoryStream([1]));

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetSkBitmapFromStream(It.IsAny<Stream>()))
            .Returns(bitmap);
        imageService
            .Setup(service => service.GetResizedSKBitmap(It.IsAny<SKBitmap>(), It.IsAny<int>(), It.IsAny<int>(), true, true))
            .Returns<SKBitmap, int, int, bool, bool>((source, _, _, _, _) => source);

        var viewModel = CreateHistoryItemPopupViewModel(fileService: fileService, imageService: imageService);
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName == nameof(HistoryItemPopupViewModel.FullImageSource) &&
                viewModel.FullImageSource != null)
            {
                loaded.TrySetResult(true);
            }
        };

        viewModel.HistoryItem = CreateHistoryItem("item.png").Object;
        await loaded.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        await viewModel.OnDisappearingAsync();

        // Assert
        Assert.Null(viewModel.FullImageSource);
        Assert.Equal(IntPtr.Zero, bitmap.Handle);
    }

    [Fact]
    public async Task ResultItemSave_WithStream_DisposesStream()
    {
        // Arrange
        var stream = new DisposableTrackingMemoryStream([1, 2, 3]);
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("result.png"))
            .ReturnsAsync(stream);
        fileService
            .Setup(service => service.WriteImageFileToExternalStorageAsync("result.png", stream, true))
            .Returns(Task.CompletedTask);

        var resultItem = CreateResultItem("result.png");
        var viewModel = new ResultItemPopupViewModel(
            new Mock<IPopupService>().Object,
            fileService.Object,
            new Mock<IToastService>().Object)
        {
            ResultItem = resultItem.Object
        };

        // Act
        await viewModel.SaveCommand.ExecuteAsync(null);

        // Assert
        Assert.True(stream.IsDisposed);
    }

    [Fact]
    public async Task ResultItemImageToImage_WithStream_DisposesStream()
    {
        // Arrange
        var stream = new DisposableTrackingMemoryStream([1, 2, 3]);
        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.GetFileStreamFromInternalStorageAsync("result.png"))
            .ReturnsAsync(stream);

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()))
            .Returns(Task.CompletedTask);

        var resultItem = CreateResultItem("result.png");
        var viewModel = new ResultItemPopupViewModel(
            popupService.Object,
            fileService.Object,
            new Mock<IToastService>().Object)
        {
            ResultItem = resultItem.Object
        };

        // Act
        await viewModel.ImageToImageCommand.ExecuteAsync(null);

        // Assert
        Assert.True(stream.IsDisposed);
    }

    [Fact]
    public async Task ImageToImageSettingsOnNavigatedToAsync_MarshalsPropertyUpdatesOnMainThread()
    {
        // Arrange
        var initBitmap = new SKBitmap(16, 16);
        var maskBitmap = new SKBitmap(16, 16);
        var mainThreadCallCount = 0;

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("init-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = initBitmap });
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("mask-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = maskBitmap });

        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                Interlocked.Increment(ref mainThreadCallCount);
                action();
                return Task.CompletedTask;
            });

        var viewModel = new ImageToImageSettingsPageViewModel(
            new Mock<IFileService>().Object,
            imageService.Object,
            new Mock<IPopupService>().Object,
            mainThreadService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", Mask = "mask-data" } }
        });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Equal(6, mainThreadCallCount);
        Assert.False(viewModel.IsLoadingInitImage);
        Assert.False(viewModel.IsLoadingMaskImage);
        Assert.NotNull(viewModel.InitImageSource);
        Assert.NotNull(viewModel.MaskImageSource);

        await viewModel.OnNavigatedFromAsync();
    }

    [Fact]
    public async Task ImageToImageSettingsOnNavigatedFromAsync_CancelsInFlightLoadAndDisposesBitmaps()
    {
        // Arrange
        var initStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var initTokenCanceled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var releaseInit = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var initBitmap = new SKBitmap(16, 16);

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("init-data", It.IsAny<CancellationToken>()))
            .Returns<string?, CancellationToken>(async (_, token) =>
            {
                initStarted.TrySetResult(true);
                using var registration = token.Register(() => initTokenCanceled.TrySetResult(true));
                await releaseInit.Task;
                return new SKBitmapImageSource { Bitmap = initBitmap };
            });
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync(null, It.IsAny<CancellationToken>()))
            .ReturnsAsync((ImageSource?)null);

        var viewModel = new ImageToImageSettingsPageViewModel(
            new Mock<IFileService>().Object,
            imageService.Object,
            new Mock<IPopupService>().Object,
            CreateMainThreadService().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data" } }
        });

        var navigationTask = viewModel.OnNavigatedToAsync();
        await initStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        await viewModel.OnNavigatedFromAsync();
        releaseInit.TrySetResult(true);
        await navigationTask;

        // Assert
        Assert.True(initTokenCanceled.Task.IsCompletedSuccessfully);
        Assert.Null(viewModel.InitImageSource);
        Assert.False(viewModel.IsLoadingInitImage);
        Assert.Equal(IntPtr.Zero, initBitmap.Handle);
    }

    [Fact]
    public async Task ImageToImageSettingsResetValues_WithLoadedBitmaps_DisposesBitmaps()
    {
        // Arrange
        var initBitmap = new SKBitmap(16, 16);
        var maskBitmap = new SKBitmap(16, 16);

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("init-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = initBitmap });
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("mask-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = maskBitmap });

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync("Confirm Reset", It.IsAny<string>(), "RESET", "Cancel"))
            .ReturnsAsync(true);

        var viewModel = new ImageToImageSettingsPageViewModel(
            new Mock<IFileService>().Object,
            imageService.Object,
            popupService.Object,
            CreateMainThreadService().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", Mask = "mask-data" } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ResetValuesCommand.ExecuteAsync(null);

        // Assert
        Assert.Null(viewModel.InitImageSource);
        Assert.Null(viewModel.MaskImageSource);
        Assert.Equal(IntPtr.Zero, initBitmap.Handle);
        Assert.Equal(IntPtr.Zero, maskBitmap.Handle);
    }

    [Fact]
    public async Task HistoryPageSearchText_WhenChangedRapidly_ExecutesOnlyFinalSearch()
    {
        // Arrange
        var initialLoadDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var finalSearchDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var historyService = new Mock<IHistoryService>();
        historyService
            .Setup(service => service.InitializeAsync())
            .ReturnsAsync(false);
        historyService
            .Setup(service => service.SearchAsync(string.Empty, 0, 48, false))
            .Callback(() => initialLoadDone.TrySetResult(true))
            .ReturnsAsync(Array.Empty<HistoryEntity>());
        historyService
            .Setup(service => service.SearchAsync("final", 0, 48, false))
            .Callback(() => finalSearchDone.TrySetResult(true))
            .ReturnsAsync(Array.Empty<HistoryEntity>());

        var viewModel = CreateHistoryPageViewModel(historyService: historyService);
        await viewModel.OnNavigatedToAsync();
        await initialLoadDone.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        viewModel.SearchText = "f";
        viewModel.SearchText = "fi";
        viewModel.SearchText = "fin";
        viewModel.SearchText = "fina";
        viewModel.SearchText = "final";

        await finalSearchDone.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        historyService.Verify(service => service.SearchAsync("f", 0, 48, false), Times.Never);
        historyService.Verify(service => service.SearchAsync("fi", 0, 48, false), Times.Never);
        historyService.Verify(service => service.SearchAsync("fin", 0, 48, false), Times.Never);
        historyService.Verify(service => service.SearchAsync("fina", 0, 48, false), Times.Never);
        historyService.Verify(service => service.SearchAsync("final", 0, 48, false), Times.Once);
    }

    [Fact]
    public async Task HistoryPageOnNavigatedToAsync_MarshalsIsLoadingFalseOnMainThread()
    {
        // Arrange
        var isLoadingClearedOnMainThread = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var historyService = new Mock<IHistoryService>();
        historyService
            .Setup(service => service.InitializeAsync())
            .ReturnsAsync(false);
        historyService
            .Setup(service => service.SearchAsync(string.Empty, 0, 48, false))
            .ReturnsAsync(Array.Empty<HistoryEntity>());

        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Func<Task>>()))
            .Returns<Func<Task>>(action => action());
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                isLoadingClearedOnMainThread.TrySetResult(true);
                return Task.CompletedTask;
            });

        var viewModel = CreateHistoryPageViewModel(historyService: historyService, mainThreadService: mainThreadService);

        // Act
        await viewModel.OnNavigatedToAsync();
        await isLoadingClearedOnMainThread.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.False(viewModel.IsLoading);
        mainThreadService.Verify(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()), Times.Once);
    }

    private static HistoryItemPopupViewModel CreateHistoryItemPopupViewModel(
        Mock<IPopupService>? popupService = null,
        Mock<IFileService>? fileService = null,
        Mock<IImageService>? imageService = null,
        Mock<IMainThreadService>? mainThreadService = null)
    {
        return new HistoryItemPopupViewModel(
            (popupService ?? new Mock<IPopupService>()).Object,
            (fileService ?? new Mock<IFileService>()).Object,
            new Mock<IHistoryService>().Object,
            (imageService ?? new Mock<IImageService>()).Object,
            new Mock<IImageGenerationCoordinator>().Object,
            new Mock<IToastService>().Object,
            (mainThreadService ?? CreateMainThreadService()).Object);
    }

    private static HistoryPageViewModel CreateHistoryPageViewModel(
        Mock<IHistoryService>? historyService = null,
        Mock<IMainThreadService>? mainThreadService = null)
    {
        var resolvedMainThreadService = mainThreadService ?? CreateMainThreadService();
        return new HistoryPageViewModel(
            new Mock<IFileService>().Object,
            new Mock<IImageService>().Object,
            (historyService ?? new Mock<IHistoryService>()).Object,
            new Mock<IServiceProvider>().Object,
            new Mock<IPopupService>().Object,
            new Mock<IToastService>().Object,
            new Mock<IHapticsService>().Object,
            resolvedMainThreadService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);
    }

    private static Mock<IMainThreadService> CreateMainThreadService()
    {
        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                return Task.CompletedTask;
            });
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Func<Task>>()))
            .Returns<Func<Task>>(action => action());
        return mainThreadService;
    }

    private static Mock<IHistoryItemViewModel> CreateHistoryItem(string fileName)
    {
        var item = new Mock<IHistoryItemViewModel>();
        item.SetupProperty(value => value.FileName, fileName);
        item.SetupProperty(value => value.Entity, new HistoryEntity { ImageFileName = fileName });
        item.SetupProperty(value => value.Settings, new PromptSettings());
        return item;
    }

    private static Mock<IResultItemViewModel> CreateResultItem(string internalUri)
    {
        var item = new Mock<IResultItemViewModel>();
        item.SetupProperty(value => value.InternalUri, internalUri);
        return item;
    }

    private sealed class DisposableTrackingMemoryStream : MemoryStream
    {
        public DisposableTrackingMemoryStream(byte[] buffer) : base(buffer)
        {
        }

        public bool IsDisposed { get; private set; }

        protected override void Dispose(bool disposing)
        {
            IsDisposed = true;
            base.Dispose(disposing);
        }
    }
}

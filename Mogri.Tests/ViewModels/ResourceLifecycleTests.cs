using System.Collections.ObjectModel;
using CommunityToolkit.Mvvm.Messaging;
using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Messages;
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
            .Setup(service => service.WriteImageFileToExternalStorageAsync("history.png", stream, false))
            .ReturnsAsync("history.png");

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
            .Setup(service => service.GetResizedSKBitmap(It.IsAny<SKBitmap>(), It.IsAny<int>(), It.IsAny<int>(), false, true, true))
            .Returns<SKBitmap, int, int, bool, bool, bool>((bitmap, _, _, _, _, _) => bitmap);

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
            .Setup(service => service.GetResizedSKBitmap(It.IsAny<SKBitmap>(), It.IsAny<int>(), It.IsAny<int>(), false, true, true))
            .Returns<SKBitmap, int, int, bool, bool, bool>((source, _, _, _, _, _) => source);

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
            .Setup(service => service.WriteImageFileToExternalStorageAsync("result.png", stream, false))
            .ReturnsAsync("result.png");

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

    [Fact]
    public async Task CanvasHistoryPopupOnDisappearingAsync_DisposesItemsUnsubscribesActionsAndUnregistersMessenger()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var createdItems = new List<ICanvasHistoryItemViewModel>();
        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(provider => provider.GetService(typeof(ICanvasHistoryItemViewModel)))
            .Returns(() =>
            {
                var item = new CanvasHistoryItemViewModel(popupService.Object);
                createdItems.Add(item);
                return item;
            });

        using var maskLine = new MaskLineViewModel
        {
            Order = 1,
            MaskEffect = MaskEffect.Paint,
            Color = Colors.Red,
            Alpha = 0.5f,
            BrushSize = 10f
        };
        var textElement = new TextElementViewModel("text-1", 2)
        {
            Text = "Original",
            Color = Colors.White,
            Alpha = 0.8f
        };

        var viewModel = new CanvasHistoryPopupViewModel(
            popupService.Object,
            serviceProvider.Object,
            new Mock<ICanvasHistoryService>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { "Actions", new ObservableCollection<CanvasActionViewModel> { maskLine } },
            { "TextElements", new ObservableCollection<TextElementViewModel> { textElement } }
        });

        var capturedItems = createdItems.ToList();
        var originalDescriptions = capturedItems.Select(item => item.Description).ToList();

        // Act
        await viewModel.OnDisappearingAsync();
        maskLine.BrushSize = 30f;
        maskLine.Alpha = 0.9f;
        textElement.Text = "Updated";
        textElement.Alpha = 0.2f;
        WeakReferenceMessenger.Default.Send(new MaskSliderDragMessage(true));

        // Assert
        Assert.Equal(2, capturedItems.Count);
        Assert.Empty(viewModel.Items);
        Assert.Equal(originalDescriptions, capturedItems.Select(item => item.Description).ToList());
        Assert.Equal(1.0, viewModel.ContentOpacity);
    }

    [Fact]
    public async Task CanvasHistoryPopupDelete_WhenCallbackThrows_DisplaysErrorAlertWithoutThrowing()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync("Error", "Failed to delete item.", "OK"))
            .Returns(Task.CompletedTask);

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(provider => provider.GetService(typeof(ICanvasHistoryItemViewModel)))
            .Returns(() => new CanvasHistoryItemViewModel(popupService.Object));

        using var maskLine = new MaskLineViewModel
        {
            Order = 1,
            MaskEffect = MaskEffect.Paint,
            Color = Colors.Blue,
            Alpha = 0.5f,
            BrushSize = 12f
        };

        var viewModel = new CanvasHistoryPopupViewModel(
            popupService.Object,
            serviceProvider.Object,
            new Mock<ICanvasHistoryService>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { "Actions", new ObservableCollection<CanvasActionViewModel> { maskLine } },
            { "OnActionDelete", new Func<CanvasActionViewModel, Task>(_ => throw new InvalidOperationException("Delete failed")) }
        });

        var item = Assert.Single(viewModel.Items);

        // Act
        var exception = await Record.ExceptionAsync(() => item.DeleteCommand.ExecuteAsync(null));

        // Assert
        Assert.Null(exception);
        popupService.Verify(service => service.DisplayAlertAsync("Error", "Failed to delete item.", "OK"), Times.Once);

        await viewModel.OnDisappearingAsync();
    }

    [Fact]
    public async Task ImageToImageSettingsShowMediaPicker_WhenThumbnailGenerationThrows_DisposesDecodedBitmap()
    {
        // Arrange
        var bitmap = new SKBitmap(16, 16);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.PickSinglePhotoAsync())
            .ReturnsAsync(new FileResult("test.png"));
        popupService
            .Setup(service => service.DisplayAlertAsync("Error", "Failed to load image. Please try again.", "Details", "OK"))
            .ReturnsAsync(false);

        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.OpenNormalizedPhotoStreamAsync(It.IsAny<FileResult>()))
            .ReturnsAsync((new MemoryStream([1, 2, 3]), "image/png"));

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetSkBitmapFromStream(It.IsAny<Stream>()))
            .Returns(bitmap);
        imageService
            .Setup(service => service.GetThumbnailString(bitmap, "image/png", 256, 256))
            .Throws(new InvalidOperationException("Thumbnail failed"));

        var viewModel = new ImageToImageSettingsPageViewModel(
            fileService.Object,
            imageService.Object,
            popupService.Object,
            CreateMainThreadService().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings() }
        });

        // Act
        await viewModel.ShowMediaPickerCommand.ExecuteAsync(true);

        // Assert
        Assert.Equal(IntPtr.Zero, bitmap.Handle);
        Assert.False(viewModel.IsLoadingInitImage);
        popupService.Verify(service => service.DisplayAlertAsync("Error", "Failed to load image. Please try again.", "Details", "OK"), Times.Once);
    }

    [Fact]
    public async Task HistoryItemPopup_WhenMetadataCompletesAfterSwipe_DoesNotRaiseHistoryItemChangedForNewItem()
    {
        // Arrange
        var firstItem = CreateHistoryItem("first.png");
        firstItem.Object.Settings = null;
        var secondItem = CreateHistoryItem("second.png");
        var firstBitmap = new SKBitmap(16, 16);
        var secondBitmap = new SKBitmap(16, 16);
        var firstLoaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var secondLoaded = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var metadataStarted = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var metadataResult = new TaskCompletionSource<PromptSettings?>(TaskCreationOptions.RunContinuationsAsynchronously);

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
            .Setup(service => service.GetResizedSKBitmap(It.IsAny<SKBitmap>(), It.IsAny<int>(), It.IsAny<int>(), false, true, true))
            .Returns<SKBitmap, int, int, bool, bool, bool>((source, _, _, _, _, _) => source);

        var generationCoordinator = new Mock<IImageGenerationCoordinator>();
        generationCoordinator
            .Setup(service => service.GetImageInfoAsync(It.IsAny<Stream>(), It.IsAny<CancellationToken>()))
            .Returns(() =>
            {
                metadataStarted.TrySetResult(true);
                return metadataResult.Task;
            });

        var mainThreadService = CreateMainThreadService();

        var viewModel = new HistoryItemPopupViewModel(
            new Mock<IPopupService>().Object,
            fileService.Object,
            new Mock<IHistoryService>().Object,
            imageService.Object,
            generationCoordinator.Object,
            new Mock<IToastService>().Object,
            mainThreadService.Object,
            new Mock<IClipboardService>().Object);

        var historyItemChangedCountAfterSwipe = 0;
        var hasSwiped = false;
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
            else if (args.PropertyName == nameof(HistoryItemPopupViewModel.HistoryItem) && hasSwiped)
            {
                Interlocked.Increment(ref historyItemChangedCountAfterSwipe);
            }
        };

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.HistoryItems, new List<IHistoryItemViewModel> { firstItem.Object, secondItem.Object } },
            { NavigationParams.HistoryItem, firstItem.Object }
        });

        await firstLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await metadataStarted.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Act
        viewModel.NextItemCommand.Execute(null);
        hasSwiped = true;
        await secondLoaded.Task.WaitAsync(TimeSpan.FromSeconds(2));
        metadataResult.TrySetResult(new PromptSettings { Prompt = "loaded late" });
        await Task.Delay(50);

        // Assert
        Assert.Same(secondItem.Object, viewModel.HistoryItem);
        Assert.Equal(0, historyItemChangedCountAfterSwipe);

        await viewModel.OnDisappearingAsync();
    }

    [Fact]
    public async Task HistoryPageSearchText_WhenNavigatedFromAfterSearchCompletes_DoesNotThrow()
    {
        // Arrange
        var initialLoadDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var searchDone = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var historyService = new Mock<IHistoryService>();
        historyService
            .Setup(service => service.InitializeAsync())
            .ReturnsAsync(false);
        historyService
            .Setup(service => service.SearchAsync(string.Empty, 0, 48, false))
            .Callback(() => initialLoadDone.TrySetResult(true))
            .ReturnsAsync(Array.Empty<HistoryEntity>());
        historyService
            .Setup(service => service.SearchAsync("done", 0, 48, false))
            .Callback(() => searchDone.TrySetResult(true))
            .ReturnsAsync(Array.Empty<HistoryEntity>());

        var viewModel = CreateHistoryPageViewModel(historyService: historyService);
        await viewModel.OnNavigatedToAsync();
        await initialLoadDone.Task.WaitAsync(TimeSpan.FromSeconds(2));

        viewModel.SearchText = "done";
        await searchDone.Task.WaitAsync(TimeSpan.FromSeconds(2));
        await Task.Delay(50);

        // Act
        var exception = await Record.ExceptionAsync(() => viewModel.OnNavigatedFromAsync());

        // Assert
        Assert.Null(exception);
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
            (mainThreadService ?? CreateMainThreadService()).Object,
            new Mock<IClipboardService>().Object);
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
        item.SetupProperty(value => value.Entity, new HistoryEntity { ImageFileName = fileName, ThumbnailFileName = $"t.{fileName}" });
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

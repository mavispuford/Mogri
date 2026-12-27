using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui.Controls;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class ImageToImageSettingsPageViewModelTests
{
    [Theory]
    [InlineData(-0.2, 0.0, "0.00", true, false, true)]
    [InlineData(0.0, 0.0, "0.00", true, false, true)]
    [InlineData(0.556, 0.56, "0.56", false, true, true)]
    [InlineData(0.75, 0.75, "0.75", false, true, true)]
    [InlineData(1.4, 1.0, "1.00", false, true, false)]
    public void Strength_ClampsAndUpdatesTextAndButtonStates(
        double input,
        double expectedStrength,
        string expectedText,
        bool expectedIsOriginal,
        bool expectedCanDecrement,
        bool expectedCanIncrement)
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.Strength = input;

        // Assert
        Assert.Equal(expectedStrength, viewModel.Strength);
        Assert.Equal(expectedText, viewModel.StrengthText);
        Assert.Equal(expectedIsOriginal, viewModel.IsOriginalStrength);
        Assert.Equal(expectedCanDecrement, viewModel.CanDecrementStrength);
        Assert.Equal(expectedCanIncrement, viewModel.CanIncrementStrength);
    }

    [Fact]
    public void IncrementStrengthCommand_IncreasesByOneHundredthAndClampsAtOne()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.Strength = 0.99;

        // Act
        viewModel.IncrementStrengthCommand.Execute(null);
        viewModel.IncrementStrengthCommand.Execute(null);

        // Assert
        Assert.Equal(1.0, viewModel.Strength);
        Assert.Equal("1.00", viewModel.StrengthText);
        Assert.False(viewModel.CanIncrementStrength);
        Assert.True(viewModel.CanDecrementStrength);
    }

    [Fact]
    public void DecrementStrengthCommand_DecreasesByOneHundredthAndClampsAtZero()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.Strength = 0.01;

        // Act
        viewModel.DecrementStrengthCommand.Execute(null);
        viewModel.DecrementStrengthCommand.Execute(null);

        // Assert
        Assert.Equal(0.0, viewModel.Strength);
        Assert.Equal("0.00", viewModel.StrengthText);
        Assert.True(viewModel.IsOriginalStrength);
        Assert.False(viewModel.CanDecrementStrength);
        Assert.True(viewModel.CanIncrementStrength);
    }

    [Fact]
    public void StrengthText_TypingArbitraryHundredthValue_UpdatesStrength()
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.StrengthText = "0.47";

        // Assert
        Assert.Equal(0.47, viewModel.Strength);
        Assert.Equal("0.47", viewModel.StrengthText);
        Assert.False(viewModel.IsOriginalStrength);
        Assert.True(viewModel.CanDecrementStrength);
        Assert.True(viewModel.CanIncrementStrength);
    }

    [Fact]
    public void CommitStrengthTextCommand_InvalidOrPartialText_NormalizesToFormattedStrength()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.Strength = 0.42;
        viewModel.StrengthText = "abc";

        // Act
        viewModel.CommitStrengthTextCommand.Execute(null);

        // Assert
        Assert.Equal(0.42, viewModel.Strength);
        Assert.Equal("0.42", viewModel.StrengthText);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_PreservesZeroStrengthAndClientSideResize()
    {
        // Arrange
        IDictionary<string, object>? navigatedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => navigatedParams = parameters)
            .Returns(Task.CompletedTask);

        var viewModel = CreateViewModel(navigationService: navigationService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { DenoisingStrength = 0.6, FitClientSide = true } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Strength = 0.0;
        viewModel.FitImageClientSide = false;
        viewModel.MaskBlur = "12";
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(navigatedParams);
        var saved = Assert.IsType<PromptSettings>(navigatedParams[NavigationParams.PromptSettings]);
        Assert.Equal(0.0, saved.DenoisingStrength);
        Assert.False(saved.FitClientSide);
        Assert.Equal(12, saved.MaskBlur);
    }

    [Fact]
    public async Task OnNavigatedToAsync_SetsMaskBlurPlaceholderAndVisibilityStates()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings() }
        });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Equal("5", viewModel.MaskBlurPlaceholder);
        Assert.False(viewModel.HasInitImage);
        Assert.False(viewModel.HasMaskImage);
        Assert.False(viewModel.IsMaskSectionVisible);
        Assert.Equal("Auto-resize before upload: On", viewModel.AdvancedSummaryText);
    }

    [Fact]
    public async Task ClearInitImageCommand_ClearsOnlySourceImageAndDisposesBitmap()
    {
        // Arrange
        var initBitmap = new SKBitmap(16, 16);
        var maskBitmap = new SKBitmap(16, 16);
        var imageService = CreateImageServiceWithBitmaps(initBitmap, maskBitmap);
        var viewModel = CreateViewModel(imageService: imageService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", InitImageThumbnail = "thumb-data", Mask = "mask-data" } }
        });
        await viewModel.OnNavigatedToAsync();

        try
        {
            // Act
            viewModel.ClearInitImageCommand.Execute(null);

            // Assert
            Assert.False(viewModel.HasInitImage);
            Assert.True(viewModel.HasMaskImage);
            Assert.True(viewModel.IsMaskSectionVisible);
            Assert.Null(viewModel.InitImageSource);
            Assert.NotNull(viewModel.MaskImageSource);
            Assert.Equal(IntPtr.Zero, initBitmap.Handle);
            Assert.NotEqual(IntPtr.Zero, maskBitmap.Handle);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ClearMaskImageCommand_ClearsOnlyMaskImageAndDisposesBitmap()
    {
        // Arrange
        var initBitmap = new SKBitmap(16, 16);
        var maskBitmap = new SKBitmap(16, 16);
        var imageService = CreateImageServiceWithBitmaps(initBitmap, maskBitmap);
        var viewModel = CreateViewModel(imageService: imageService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", Mask = "mask-data" } }
        });
        await viewModel.OnNavigatedToAsync();

        try
        {
            // Act
            viewModel.ClearMaskImageCommand.Execute(null);

            // Assert
            Assert.True(viewModel.HasInitImage);
            Assert.False(viewModel.HasMaskImage);
            Assert.True(viewModel.IsMaskSectionVisible);
            Assert.NotNull(viewModel.InitImageSource);
            Assert.Null(viewModel.MaskImageSource);
            Assert.NotEqual(IntPtr.Zero, initBitmap.Handle);
            Assert.Equal(IntPtr.Zero, maskBitmap.Handle);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task EditOnCanvasCommand_SavesPropertiesAndNavigatesBackWithCanvasImage()
    {
        // Arrange
        IDictionary<string, object>? navigatedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => navigatedParams = parameters)
            .Returns(Task.CompletedTask);

        var viewModel = CreateViewModel(navigationService: navigationService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", DenoisingStrength = 0.5 } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Strength = 0.35;

        // Act
        await viewModel.EditOnCanvasCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(navigatedParams);
        Assert.Equal("init-data", navigatedParams[NavigationParams.CanvasImageString]);
        var saved = Assert.IsType<PromptSettings>(navigatedParams[NavigationParams.PromptSettings]);
        Assert.Equal(0.35, saved.DenoisingStrength);
    }

    [Fact]
    public async Task ToggleAdvancedAndResetValues_UpdatesSummaryAndResetsState()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync("Confirm Reset", It.IsAny<string>(), "RESET", "Cancel"))
            .ReturnsAsync(true);

        var viewModel = CreateViewModel(popupService: popupService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "init-data", DenoisingStrength = 0.85, MaskBlur = 15, FitClientSide = false } }
        });
        await viewModel.OnNavigatedToAsync();
        Assert.False(viewModel.IsAdvancedExpanded);
        Assert.Equal("Auto-resize before upload: Off", viewModel.AdvancedSummaryText);

        // Act
        viewModel.ToggleAdvancedCommand.Execute(null);
        await viewModel.ResetValuesCommand.ExecuteAsync(null);

        // Assert
        Assert.True(viewModel.IsAdvancedExpanded);
        Assert.Equal(0.5, viewModel.Strength);
        Assert.Equal("0.50", viewModel.StrengthText);
        Assert.Equal("5", viewModel.MaskBlur);
        Assert.True(viewModel.FitImageClientSide);
        Assert.Equal("Auto-resize before upload: On", viewModel.AdvancedSummaryText);
        Assert.False(viewModel.HasInitImage);
        Assert.False(viewModel.HasMaskImage);
        Assert.False(viewModel.IsMaskSectionVisible);
    }

    [Fact]
    public async Task OnBackButtonPressed_CancelsWithoutReturningModifiedSettings()
    {
        // Arrange
        var navigationService = new Mock<INavigationService>();
        var viewModel = CreateViewModel(navigationService: navigationService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { DenoisingStrength = 0.5 } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Strength = 0.85;

        // Act
        var handled = viewModel.OnBackButtonPressed();

        // Assert
        Assert.True(handled);
        navigationService.Verify(service => service.GoBackAsync(), Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
    }

    [Fact]
    public async Task ShowMediaPickerCommand_WhenImageDecodeReturnsNull_PreservesExistingInitImageAndThumbnail()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.PickSinglePhotoAsync())
            .ReturnsAsync(new FileResult("corrupt.png"));

        var fileService = new Mock<IFileService>();
        fileService
            .Setup(service => service.OpenNormalizedPhotoStreamAsync(It.IsAny<FileResult>()))
            .ReturnsAsync((new MemoryStream([1, 2, 3]), "image/png"));

        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetSkBitmapFromStream(It.IsAny<Stream>()))
            .Returns((SKBitmap?)null);

        IDictionary<string, object>? confirmedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(p => confirmedParams = p)
            .Returns(Task.CompletedTask);

        var viewModel = CreateViewModel(
            fileService: fileService.Object,
            imageService: imageService.Object,
            popupService: popupService.Object,
            navigationService: navigationService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "original-init", InitImageThumbnail = "original-thumb" } }
        });

        // Act
        await viewModel.ShowMediaPickerCommand.ExecuteAsync(true);
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(service => service.DisplayAlertAsync("Error", "Could not decode the selected image.", "OK"), Times.Once);
        Assert.NotNull(confirmedParams);
        var saved = Assert.IsType<PromptSettings>(confirmedParams![NavigationParams.PromptSettings]);
        Assert.Equal("original-init", saved.InitImage);
        Assert.Equal("original-thumb", saved.InitImageThumbnail);
    }

    private static Mock<IImageService> CreateImageServiceWithBitmaps(SKBitmap initBitmap, SKBitmap maskBitmap)
    {
        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("init-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = initBitmap });
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("thumb-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = initBitmap });
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("mask-data", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = maskBitmap });
        return imageService;
    }

    private static ImageToImageSettingsPageViewModel CreateViewModel(
        IImageService? imageService = null,
        IPopupService? popupService = null,
        INavigationService? navigationService = null,
        IFileService? fileService = null)
    {
        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                return Task.CompletedTask;
            });

        return new ImageToImageSettingsPageViewModel(
            fileService ?? new Mock<IFileService>().Object,
            imageService ?? new Mock<IImageService>().Object,
            popupService ?? new Mock<IPopupService>().Object,
            mainThreadService.Object,
            navigationService ?? new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object);
    }
}

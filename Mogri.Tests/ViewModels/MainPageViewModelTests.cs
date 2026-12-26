using Microsoft.Maui.Devices;
using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class MainPageViewModelTests
{
    [Fact]
    public async Task CreateCommand_WhenComfyCloudConfiguredWithoutServerUrl_StartsGeneration()
    {
        // Arrange
        var (viewModel, _, _, generationTaskCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyCloud,
            hasConfiguredConnection: true);
        GenerationTaskRequest? capturedRequest = null;
        generationTaskCoordinator
            .Setup(c => c.StartAsync(It.IsAny<GenerationTaskRequest>()))
            .Callback<GenerationTaskRequest>(r => capturedRequest = r)
            .Returns(Task.CompletedTask);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(capturedRequest);
        generationTaskCoordinator.Verify(c => c.StartAsync(It.IsAny<GenerationTaskRequest>()), Times.Once);
    }

    [Fact]
    public async Task CreateCommand_WithInitImageAndFitClientSide_ForwardsFilterImageTrue()
    {
        // Arrange
        var (viewModel, _, _, generationTaskCoordinator, imageService) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true);

        imageService
            .Setup(s => s.GetStreamFromContentTypeStringAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3]));
        imageService
            .Setup(s => s.GetResizedImageStreamBytes(It.IsAny<Stream>(), It.IsAny<int>(), It.IsAny<int>(), false, true, false))
            .Returns((new byte[] { 4, 5, 6 }, 512, 512));

        var settings = new PromptSettings
        {
            InitImage = "data:image/png;base64,AQID",
            FitClientSide = true,
            Width = 512,
            Height = 512
        };

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, settings }
        });

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        imageService.Verify(
            s => s.GetResizedImageStreamBytes(It.IsAny<Stream>(), 512, 512, false, true, false),
            Times.Once);
        generationTaskCoordinator.Verify(c => c.StartAsync(It.IsAny<GenerationTaskRequest>()), Times.Once);
    }

    [Fact]
    public async Task CreateCommand_WithInvalidFilenameCharsInPrompt_PassesSanitizedPromptToCoordinator()
    {
        // Arrange
        var (viewModel, _, _, generationTaskCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true);
        GenerationTaskRequest? capturedRequest = null;
        generationTaskCoordinator
            .Setup(c => c.StartAsync(It.IsAny<GenerationTaskRequest>()))
            .Callback<GenerationTaskRequest>(r => capturedRequest = r)
            .Returns(Task.CompletedTask);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Prompt = "50/50 split\nday:night?\\*" } }
        });

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(capturedRequest);
        Assert.Equal("5050_split_daynight", capturedRequest!.SanitizedPrompt);
    }

    [Fact]
    public async Task ApplyQueryAttributes_WhenNavigationThrows_DoesNotCrashAndDisplaysErrorAlert()
    {
        // Arrange
        var alertShown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(n => n.PopToRootAndGoToAsync("///CanvasPageTab", It.IsAny<IDictionary<string, object>>()))
            .ThrowsAsync(new InvalidOperationException("Navigation failed"));

        var (viewModel, popupService, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            navigationServiceOverride: navigationService.Object);

        popupService
            .Setup(p => p.DisplayAlertAsync(
                "Error",
                "Unable to open the requested item. Please try again.",
                "Details",
                "OK"))
            .ReturnsAsync(() =>
            {
                alertShown.TrySetResult(true);
                return false;
            });

        var query = new Dictionary<string, object>
        {
            { NavigationParams.CanvasImageString, "data:image/png;base64,AQID" }
        };

        // Act
        viewModel.ApplyQueryAttributes(query);
        await alertShown.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        popupService.Verify(
            p => p.DisplayAlertAsync(
                "Error",
                "Unable to open the requested item. Please try again.",
                "Details",
                "OK"),
            Times.Once);
        Assert.Empty(query);
    }

    [Fact]
    public async Task StatusChips_WhenSettingsAppliedAndCleared_UpdateCorrectly()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.Full);
        await viewModel.OnNavigatedToAsync();

        var model = new Mock<IModelViewModel>();
        model.SetupGet(m => m.DisplayName).Returns("models/juggernautXL.safetensors");
        model.SetupGet(m => m.Key).Returns("models/juggernautXL.safetensors");

        var settings = new PromptSettings
        {
            Model = model.Object,
            Width = 832,
            Height = 1216,
            InitImage = "data:image/png;base64,AQID",
            Mask = "data:image/png;base64,BAUG",
            Seed = 42,
            EnableUpscaling = true,
            UpscaleLevel = 2,
            PromptStyles = [new PromptStyleViewModel { Name = "Film" }],
            Loras = [new LoraViewModel { Name = "Detail" }, new LoraViewModel { Name = "Light" }]
        };

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, settings }
        });

        // Assert
        Assert.Equal(Constants.BackendNames.SdForgeNeo, viewModel.ActiveBackendName);
        Assert.True(viewModel.HasModelChip);
        Assert.Equal("juggernautXL", viewModel.ModelChipText);
        Assert.True(viewModel.HasSizeChip);
        Assert.Equal("832×1216", viewModel.SizeChipText);
        Assert.True(viewModel.HasSourceChip);
        Assert.Equal("Source + Mask", viewModel.SourceChipText);
        Assert.True(viewModel.HasStylesChip);
        Assert.Equal("1 Style", viewModel.StylesChipText);
        Assert.True(viewModel.HasLorasChip);
        Assert.Equal("2 LoRAs", viewModel.LorasChipText);
        Assert.True(viewModel.HasSeedChip);
        Assert.Equal("Seed: 42", viewModel.SeedChipText);
        Assert.True(viewModel.HasUpscaleChip);
        Assert.Equal("Upscale 2×", viewModel.UpscaleChipText);

        // Act
        viewModel.ClearSourceImageCommand.Execute(null);
        viewModel.ClearSeedCommand.Execute(null);

        // Assert
        Assert.False(viewModel.HasInitImage);
        Assert.False(viewModel.HasSourceChip);
        Assert.Equal(string.Empty, viewModel.SourceChipText);
        Assert.False(viewModel.HasSeedChip);
        Assert.Equal(string.Empty, viewModel.SeedChipText);
    }

    [Fact]
    public async Task ApplyQueryAttributes_WithDifferentImageResolution_AutoMatchesAndShowsUndoAction()
    {
        // Arrange
        var toastService = new Mock<IToastService>();
        Func<Task>? undoCallback = null;
        var snackbarShown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        toastService
            .Setup(t => t.ShowActionAsync(It.IsAny<string>(), "Undo", It.IsAny<Func<Task>>(), null))
            .Returns<string, string, Func<Task>, TimeSpan?>((_, _, callback, _) =>
            {
                undoCallback = callback;
                snackbarShown.TrySetResult(true);
                return Task.CompletedTask;
            });

        var (viewModel, popupService, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            toastServiceOverride: toastService.Object);

        var initialSettings = new PromptSettings { Width = 512, Height = 512 };
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, initialSettings }
        });

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.ImageWidth, 832d },
            { NavigationParams.ImageHeight, 1216d }
        });
        await snackbarShown.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.Equal("832×1216", viewModel.SizeChipText);
        popupService.Verify(
            p => p.DisplayAlertAsync("Confirm Resolution Change", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
        Assert.NotNull(undoCallback);

        // Act
        await undoCallback!();

        // Assert
        Assert.Equal("512×512", viewModel.SizeChipText);
    }

    [Fact]
    public async Task ApplyQueryAttributes_CanvasImageFromSnip_ForwardsIsBoundingBoxSnipFlag()
    {
        // Arrange
        var navigationService = new Mock<INavigationService>();
        IDictionary<string, object>? forwardedParams = null;
        var navigated = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        navigationService
            .Setup(n => n.PopToRootAndGoToAsync("///CanvasPageTab", It.IsAny<IDictionary<string, object>>()))
            .Returns<string, IDictionary<string, object>>((_, parameters) =>
            {
                forwardedParams = parameters;
                navigated.TrySetResult(true);
                return Task.CompletedTask;
            });

        var (viewModel, _, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            navigationServiceOverride: navigationService.Object);

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.CanvasImageString, "data:image/png;base64,AQID" },
            { NavigationParams.IsBoundingBoxSnip, true }
        });
        await navigated.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        Assert.NotNull(forwardedParams);
        Assert.True(Assert.IsType<bool>(forwardedParams![NavigationParams.IsBoundingBoxSnip]));
    }

    [Fact]
    public async Task ApplyQueryAttributes_WithBoundingBoxSnipChangingResolution_ShowsCombinedUndoSnackbarOnly()
    {
        // Arrange
        var toastService = new Mock<IToastService>();
        var snackbarShown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        toastService
            .Setup(t => t.ShowActionAsync("Section cropped • Resolution set to 512×512", "Undo", It.IsAny<Func<Task>>(), null))
            .Returns(() =>
            {
                snackbarShown.TrySetResult(true);
                return Task.CompletedTask;
            });

        var (viewModel, _, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            toastServiceOverride: toastService.Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Width = 1024, Height = 1024 } }
        });

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.InitImgString, "data:image/png;base64,AQID" },
            { NavigationParams.IsBoundingBoxSnip, true },
            { NavigationParams.ImageWidth, 512d },
            { NavigationParams.ImageHeight, 512d }
        });
        await snackbarShown.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        toastService.Verify(t => t.ShowActionAsync("Section cropped • Resolution set to 512×512", "Undo", It.IsAny<Func<Task>>(), null), Times.Once);
        toastService.Verify(t => t.ShowAsync(It.IsAny<string>()), Times.Never);
    }

    [Fact]
    public async Task ApplyQueryAttributes_WithBoundingBoxSnipMatchingResolution_ShowsCroppedToastOnly()
    {
        // Arrange
        var toastService = new Mock<IToastService>();
        var toastShown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);

        toastService
            .Setup(t => t.ShowAsync("Section cropped and set as source image."))
            .Returns(() =>
            {
                toastShown.TrySetResult(true);
                return Task.CompletedTask;
            });

        var (viewModel, _, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            toastServiceOverride: toastService.Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Width = 512, Height = 512 } }
        });

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.InitImgString, "data:image/png;base64,AQID" },
            { NavigationParams.IsBoundingBoxSnip, true },
            { NavigationParams.ImageWidth, 512d },
            { NavigationParams.ImageHeight, 512d }
        });
        await toastShown.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // Assert
        toastService.Verify(t => t.ShowAsync("Section cropped and set as source image."), Times.Once);
        toastService.Verify(t => t.ShowActionAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<Func<Task>>(), It.IsAny<TimeSpan?>()), Times.Never);
    }

    [Fact]
    public async Task ApplyQueryAttributes_StaleUndoAfterSettingsChanged_DoesNotOverwriteNewResolution()
    {
        // Arrange
        Func<Task>? undoCallback = null;
        var toastService = new Mock<IToastService>();
        var toastShown = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        toastService
            .Setup(t => t.ShowActionAsync(It.IsAny<string>(), "Undo", It.IsAny<Func<Task>>(), null))
            .Callback<string, string, Func<Task>, TimeSpan?>((_, _, callback, _) =>
            {
                undoCallback = callback;
                toastShown.TrySetResult(true);
            })
            .Returns(Task.CompletedTask);

        var (viewModel, _, _, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            toastServiceOverride: toastService.Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Width = 1024, Height = 1024 } }
        });

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.InitImgString, "data:image/png;base64,AQID" },
            { NavigationParams.ImageWidth, 512d },
            { NavigationParams.ImageHeight, 768d }
        });
        await toastShown.Task.WaitAsync(TimeSpan.FromSeconds(2));

        // User applies a different resolution before tapping Undo
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Width = 832, Height = 1216 } }
        });

        // Act
        Assert.NotNull(undoCallback);
        await undoCallback!();

        // Assert
        Assert.Equal("832×1216", viewModel.SizeChipText);
    }

    [Fact]
    public async Task Create_WhenCheckServerFails_MarksServerDisconnected()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true);
        imageGenerationCoordinator.Setup(c => c.CheckServerAsync(It.IsAny<CancellationToken>())).ReturnsAsync(false);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        Assert.False(viewModel.ServerConnected);
        Assert.True(viewModel.ShowDisconnectedBanner);
    }

    private static (
        MainPageViewModel ViewModel,
        Mock<IPopupService> PopupService,
        Mock<IImageGenerationCoordinator> ImageGenerationCoordinator,
        Mock<IGenerationTaskCoordinator> GenerationTaskCoordinator,
        Mock<IImageService> ImageService)
        CreateMainPageViewModel(
            string selectedBackend,
            bool hasConfiguredConnection,
            INavigationService? navigationServiceOverride = null,
            IToastService? toastServiceOverride = null)
    {
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(s => s.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.Setup(c => c.CheckServerAsync(It.IsAny<CancellationToken>())).ReturnsAsync(true);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.None);

        var generationTaskCoordinator = new Mock<IGenerationTaskCoordinator>();
        generationTaskCoordinator.SetupGet(c => c.IsRunning).Returns(false);
        generationTaskCoordinator
            .Setup(c => c.StartAsync(It.IsAny<GenerationTaskRequest>()))
            .Returns(Task.CompletedTask);

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(sp => sp.GetService(typeof(IResultItemViewModel)))
            .Returns(() => new Mock<IResultItemViewModel>().Object);

        var imageService = new Mock<IImageService>();

        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(selectedBackend);
        connectionSettingsService
            .Setup(s => s.HasConfiguredConnectionAsync(selectedBackend, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasConfiguredConnection);

        var deviceDisplay = new Mock<IDeviceDisplay>();
        deviceDisplay.SetupProperty(d => d.KeepScreenOn);

        var viewModel = new MainPageViewModel(
            new Mock<IFileService>().Object,
            imageGenerationCoordinator.Object,
            generationTaskCoordinator.Object,
            serviceProvider.Object,
            imageService.Object,
            popupService.Object,
            new Mock<ICheckpointSettingsService>().Object,
            new Mock<IAnimationService>().Object,
            toastServiceOverride ?? new Mock<IToastService>().Object,
            new Mock<IHapticsService>().Object,
            navigationServiceOverride ?? new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            connectionSettingsService.Object,
            deviceDisplay.Object);

        return (viewModel, popupService, imageGenerationCoordinator, generationTaskCoordinator, imageService);
    }
}

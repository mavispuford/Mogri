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

    private static (
        MainPageViewModel ViewModel,
        Mock<IPopupService> PopupService,
        Mock<IImageGenerationCoordinator> ImageGenerationCoordinator,
        Mock<IGenerationTaskCoordinator> GenerationTaskCoordinator,
        Mock<IImageService> ImageService)
        CreateMainPageViewModel(
            string selectedBackend,
            bool hasConfiguredConnection,
            INavigationService? navigationServiceOverride = null)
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
            new Mock<IToastService>().Object,
            new Mock<IHapticsService>().Object,
            navigationServiceOverride ?? new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            connectionSettingsService.Object,
            deviceDisplay.Object);

        return (viewModel, popupService, imageGenerationCoordinator, generationTaskCoordinator, imageService);
    }
}

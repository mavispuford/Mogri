using Microsoft.Maui.Devices;
using Moq;
using Mogri.Coordinators;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Tests.TestSupport;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class MainPageViewModelConnectionTests
{
    [Fact]
    public async Task CreateCommand_WhenComfyCloudApiKeyMissing_ShowsNoApiKeyAlertAndNavigatesWhenAccepted()
    {
        // Arrange
        var (viewModel, popupService, imageGenerationCoordinator, navigationService) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyCloud,
            hasConfiguredConnection: false);
        popupService
            .Setup(service => service.DisplayAlertAsync("No API key", It.IsAny<string>(), "App Settings", "Cancel"))
            .ReturnsAsync(true);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("No API key", It.IsAny<string>(), "App Settings", "Cancel"),
            Times.Once);
        navigationService.Verify(service => service.GoToAsync("AppSettingsPage"), Times.Once);
        imageGenerationCoordinator.Verify(service => service.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(viewModel.ShowDisconnectedBanner);
        Assert.Equal("No Comfy Cloud API key configured.", viewModel.DisconnectedBannerMessage);
    }

    [Fact]
    public async Task CreateCommand_WhenSelfHostedServerUrlMissing_ShowsNoServerUrlAlertAndStaysWhenCancelled()
    {
        // Arrange
        var (viewModel, popupService, imageGenerationCoordinator, navigationService) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: false);
        popupService
            .Setup(service => service.DisplayAlertAsync("No server URL", It.IsAny<string>(), "App Settings", "Cancel"))
            .ReturnsAsync(false);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("No server URL", It.IsAny<string>(), "App Settings", "Cancel"),
            Times.Once);
        navigationService.Verify(service => service.GoToAsync("AppSettingsPage"), Times.Never);
        imageGenerationCoordinator.Verify(service => service.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Never);
        Assert.True(viewModel.ShowDisconnectedBanner);
        Assert.Equal($"No server URL configured for {Constants.BackendNames.SdForgeNeo}.", viewModel.DisconnectedBannerMessage);
    }

    [Fact]
    public async Task ShowConnectivityStatusCommand_WhenConnected_ShowsConnectedAlert()
    {
        // Arrange
        var (viewModel, popupService, _, _) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyUi,
            hasConfiguredConnection: true,
            initialized: true);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ShowConnectivityStatusCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("Connection Status", $"Connected to {Constants.BackendNames.ComfyUi}.", "OK"),
            Times.Once);
        Assert.False(viewModel.ShowDisconnectedBanner);
    }

    [Theory]
    [InlineData("Retry", 1, 0)]
    [InlineData("App Settings", 0, 1)]
    [InlineData("Cancel", 0, 0)]
    public async Task ShowConnectivityStatusCommand_WhenDisconnected_HandlesActionSheetChoice(
        string selectedAction,
        int expectedRetryCount,
        int expectedSettingsNavCount)
    {
        // Arrange
        var (viewModel, popupService, imageGenerationCoordinator, navigationService) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            initialized: false);
        popupService
            .Setup(service => service.DisplayActionSheetAsync(
                $"Not connected to {Constants.BackendNames.SdForgeNeo}",
                "Cancel",
                null,
                "Retry",
                "App Settings"))
            .ReturnsAsync(selectedAction);

        // Act
        await viewModel.ShowConnectivityStatusCommand.ExecuteAsync(null);

        // Assert
        imageGenerationCoordinator.Verify(
            service => service.InitializeAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(expectedRetryCount));
        navigationService.Verify(
            service => service.GoToAsync("AppSettingsPage"),
            Times.Exactly(expectedSettingsNavCount));
    }

    [Fact]
    public async Task CreateCommand_AfterFreshInitialize_SkipsCheckServerAsync()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyUi,
            hasConfiguredConnection: true,
            initialized: false);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Callback(() => imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true))
            .Returns(Task.CompletedTask);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        imageGenerationCoordinator.Verify(c => c.InitializeAsync(It.IsAny<CancellationToken>()), Times.Once);
        imageGenerationCoordinator.Verify(c => c.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateCommand_WhenAlreadyInitialized_CallsCheckServerAsync()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyUi,
            hasConfiguredConnection: true,
            initialized: true);
        imageGenerationCoordinator
            .Setup(c => c.CheckServerAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        imageGenerationCoordinator.Verify(c => c.InitializeAsync(It.IsAny<CancellationToken>()), Times.Never);
        imageGenerationCoordinator.Verify(c => c.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task RetryConnectionCommand_ForcesReinitializeAndUpdatesBanner()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: true,
            initialized: false);
        await viewModel.OnNavigatedToAsync();
        Assert.True(viewModel.ShowDisconnectedBanner);
        Assert.Equal($"Not connected to {Constants.BackendNames.SdForgeNeo}.", viewModel.DisconnectedBannerMessage);

        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);

        // Act
        await viewModel.RetryConnectionCommand.ExecuteAsync(null);

        // Assert
        Assert.True(viewModel.ServerConnected);
        Assert.False(viewModel.ShowDisconnectedBanner);
        imageGenerationCoordinator.Verify(
            service => service.InitializeAsync(It.IsAny<CancellationToken>()),
            Times.Exactly(2));
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenSwitchedToUnconfiguredBackend_ResetsActiveBackendAndStaysDisconnected()
    {
        // Arrange
        var activeBackend = Constants.BackendNames.SdForgeNeo;
        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(() => activeBackend);
        connectionSettingsService
            .Setup(s => s.HasConfiguredConnectionAsync(Constants.BackendNames.SdForgeNeo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(true);
        connectionSettingsService
            .Setup(s => s.HasConfiguredConnectionAsync(Constants.BackendNames.ComfyCloud, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false);

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(Mogri.Models.BackendCapabilities.Full);

        var generationTaskCoordinator = new Mock<IGenerationTaskCoordinator>();
        generationTaskCoordinator.SetupGet(c => c.IsRunning).Returns(false);

        var imageService = new Mock<IImageService>();
        var popupService = new Mock<IPopupService>();
        var toastService = new Mock<IToastService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var deviceDisplay = new Mock<IDeviceDisplay>();
        deviceDisplay.SetupProperty(d => d.KeepScreenOn);
        var workflowCoordinator = new GenerationWorkflowCoordinator(
            imageGenerationCoordinator.Object,
            connectionSettingsService.Object,
            new Mock<ICheckpointSettingsService>().Object,
            imageService.Object,
            loadingCoordinator.Object,
            new Mock<IPermissionsService>().Object,
            new InMemoryPreferences(),
            toastService.Object,
            popupService.Object);

        var viewModel = new MainPageViewModel(
            new Mock<IFileService>().Object,
            workflowCoordinator,
            generationTaskCoordinator.Object,
            new Mock<IServiceProvider>().Object,
            imageService.Object,
            popupService.Object,
            new Mock<IAnimationService>().Object,
            toastService.Object,
            new Mock<IHapticsService>().Object,
            new Mock<INavigationService>().Object,
            loadingCoordinator.Object,
            deviceDisplay.Object);

        await viewModel.OnNavigatedToAsync();
        Assert.True(viewModel.ServerConnected);

        // Act
        activeBackend = Constants.BackendNames.ComfyCloud;
        viewModel.ApplyQueryAttributes(new Dictionary<string, object> { { NavigationParams.ForceReinitialize, true } });
        await viewModel.OnNavigatedToAsync();
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.False(viewModel.ServerConnected);
        Assert.True(viewModel.ShowDisconnectedBanner);
        Assert.Equal("No Comfy Cloud API key configured.", viewModel.DisconnectedBannerMessage);
        imageGenerationCoordinator.Verify(c => c.ResetActiveBackend(), Times.AtLeastOnce);
    }

    [Fact]
    public async Task InitializeAfterUnconfigured_WhenInitializeThrows_ShowsNotConnectedBannerInsteadOfNoUrl()
    {
        // Arrange
        var (viewModel, _, imageGenerationCoordinator, _) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: false,
            initialized: false);
        var connectionSettings = new Mock<IBackendConnectionSettingsService>();
        connectionSettings
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(Constants.BackendNames.SdForgeNeo);
        connectionSettings
            .SetupSequence(s => s.HasConfiguredConnectionAsync(Constants.BackendNames.SdForgeNeo, It.IsAny<CancellationToken>()))
            .ReturnsAsync(false)
            .ReturnsAsync(true);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new HttpRequestException("Connection refused"));

        var popupService = new Mock<IPopupService>();
        var imageService = new Mock<IImageService>();
        var toastService = new Mock<IToastService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var deviceDisplay = new Mock<IDeviceDisplay>();
        deviceDisplay.SetupProperty(d => d.KeepScreenOn);
        var workflowCoordinator = new GenerationWorkflowCoordinator(
            imageGenerationCoordinator.Object,
            connectionSettings.Object,
            new Mock<ICheckpointSettingsService>().Object,
            imageService.Object,
            loadingCoordinator.Object,
            new Mock<IPermissionsService>().Object,
            new InMemoryPreferences(),
            toastService.Object,
            popupService.Object);
        var sut = new MainPageViewModel(
            new Mock<IFileService>().Object,
            workflowCoordinator,
            new Mock<IGenerationTaskCoordinator>().Object,
            new Mock<IServiceProvider>().Object,
            imageService.Object,
            popupService.Object,
            new Mock<IAnimationService>().Object,
            toastService.Object,
            new Mock<IHapticsService>().Object,
            new Mock<INavigationService>().Object,
            loadingCoordinator.Object,
            deviceDisplay.Object);

        await sut.OnNavigatedToAsync();
        Assert.Equal($"No server URL configured for {Constants.BackendNames.SdForgeNeo}.", sut.DisconnectedBannerMessage);

        // Act: user configures URL and retries, server is unreachable
        await sut.RetryConnectionCommand.ExecuteAsync(null);

        // Assert: banner reflects failed connection, not missing configuration
        Assert.True(sut.ShowDisconnectedBanner);
        Assert.Equal($"Not connected to {Constants.BackendNames.SdForgeNeo}.", sut.DisconnectedBannerMessage);
    }

    [Fact]
    public async Task ApplyQueryAttributes_ForceReinitializeAfterBackendSwitch_ClearsStaleModelWhenUnconfigured()
    {
        // Arrange
        var selectedBackend = Constants.BackendNames.SdForgeNeo;
        var hasConfig = true;
        var popupService = new Mock<IPopupService>();
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(Mogri.Models.BackendCapabilities.Full);
        var oldModel = new Mock<Mogri.Interfaces.ViewModels.IModelViewModel>();
        oldModel.SetupGet(m => m.Key).Returns("forge_model.safetensors");
        oldModel.SetupGet(m => m.DisplayName).Returns("Forge Model");

        var connectionSettings = new Mock<IBackendConnectionSettingsService>();
        connectionSettings
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(() => selectedBackend);
        connectionSettings
            .Setup(s => s.HasConfiguredConnectionAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => hasConfig);

        var imageService = new Mock<IImageService>();
        var toastService = new Mock<IToastService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var deviceDisplay = new Mock<IDeviceDisplay>();
        deviceDisplay.SetupProperty(d => d.KeepScreenOn);
        var workflowCoordinator = new GenerationWorkflowCoordinator(
            imageGenerationCoordinator.Object,
            connectionSettings.Object,
            new Mock<ICheckpointSettingsService>().Object,
            imageService.Object,
            loadingCoordinator.Object,
            new Mock<IPermissionsService>().Object,
            new InMemoryPreferences(),
            toastService.Object,
            popupService.Object);
        var sut = new MainPageViewModel(
            new Mock<IFileService>().Object,
            workflowCoordinator,
            new Mock<IGenerationTaskCoordinator>().Object,
            new Mock<IServiceProvider>().Object,
            imageService.Object,
            popupService.Object,
            new Mock<IAnimationService>().Object,
            toastService.Object,
            new Mock<IHapticsService>().Object,
            new Mock<INavigationService>().Object,
            loadingCoordinator.Object,
            deviceDisplay.Object);

        sut.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new Mogri.Models.PromptSettings { Model = oldModel.Object } }
        });
        Assert.True(sut.HasModelChip);

        // Act: switch to unconfigured Comfy Cloud backend
        selectedBackend = Constants.BackendNames.ComfyCloud;
        hasConfig = false;
        sut.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.ForceReinitialize, true }
        });
        await sut.OnNavigatedToAsync();

        // Assert: stale Forge model chip is cleared
        Assert.False(sut.HasModelChip);
        Assert.Equal(string.Empty, sut.ModelChipText);
        Assert.Equal(Constants.BackendNames.ComfyCloud, sut.ActiveBackendName);
    }

    private static (
        MainPageViewModel ViewModel,
        Mock<IPopupService> PopupService,
        Mock<IImageGenerationCoordinator> ImageGenerationCoordinator,
        Mock<INavigationService> NavigationService)
        CreateMainPageViewModel(
            string selectedBackend,
            bool hasConfiguredConnection,
            bool initialized = false)
    {
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(s => s.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(initialized);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(Mogri.Models.BackendCapabilities.None);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);

        var generationTaskCoordinator = new Mock<IGenerationTaskCoordinator>();
        generationTaskCoordinator.SetupGet(c => c.IsRunning).Returns(false);

        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(selectedBackend);
        connectionSettingsService
            .Setup(s => s.HasConfiguredConnectionAsync(selectedBackend, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasConfiguredConnection);

        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(n => n.GoToAsync(It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var imageService = new Mock<IImageService>();
        var toastService = new Mock<IToastService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var deviceDisplay = new Mock<IDeviceDisplay>();
        deviceDisplay.SetupProperty(d => d.KeepScreenOn);
        var workflowCoordinator = new GenerationWorkflowCoordinator(
            imageGenerationCoordinator.Object,
            connectionSettingsService.Object,
            new Mock<ICheckpointSettingsService>().Object,
            imageService.Object,
            loadingCoordinator.Object,
            new Mock<IPermissionsService>().Object,
            new InMemoryPreferences(),
            toastService.Object,
            popupService.Object);

        var viewModel = new MainPageViewModel(
            new Mock<IFileService>().Object,
            workflowCoordinator,
            generationTaskCoordinator.Object,
            new Mock<IServiceProvider>().Object,
            imageService.Object,
            popupService.Object,
            new Mock<IAnimationService>().Object,
            toastService.Object,
            new Mock<IHapticsService>().Object,
            navigationService.Object,
            loadingCoordinator.Object,
            deviceDisplay.Object);

        return (viewModel, popupService, imageGenerationCoordinator, navigationService);
    }
}

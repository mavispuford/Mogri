using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class MainPageViewModelConnectionTests
{
    [Fact]
    public async Task CreateCommand_WhenComfyCloudApiKeyMissing_ShowsNoApiKeyAlert()
    {
        // Arrange
        var (viewModel, popupService, imageGenerationCoordinator) = CreateMainPageViewModel(
            Constants.BackendNames.ComfyCloud,
            hasConfiguredConnection: false);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("No API key", It.IsAny<string>(), "OK"),
            Times.Once);
        imageGenerationCoordinator.Verify(service => service.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task CreateCommand_WhenSelfHostedServerUrlMissing_ShowsNoServerUrlAlert()
    {
        // Arrange
        var (viewModel, popupService, imageGenerationCoordinator) = CreateMainPageViewModel(
            Constants.BackendNames.SdForgeNeo,
            hasConfiguredConnection: false);

        // Act
        await viewModel.CreateCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("No server URL", It.IsAny<string>(), "OK"),
            Times.Once);
        imageGenerationCoordinator.Verify(service => service.CheckServerAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    private static (
        MainPageViewModel ViewModel,
        Mock<IPopupService> PopupService,
        Mock<IImageGenerationCoordinator> ImageGenerationCoordinator)
        CreateMainPageViewModel(string selectedBackend, bool hasConfiguredConnection)
    {
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(s => s.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()))
            .Returns(Task.CompletedTask);

        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        var generationTaskCoordinator = new Mock<IGenerationTaskCoordinator>();
        generationTaskCoordinator.SetupGet(c => c.IsRunning).Returns(false);

        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(selectedBackend);
        connectionSettingsService
            .Setup(s => s.HasConfiguredConnectionAsync(selectedBackend, It.IsAny<CancellationToken>()))
            .ReturnsAsync(hasConfiguredConnection);

        var viewModel = new MainPageViewModel(
            new Mock<IFileService>().Object,
            imageGenerationCoordinator.Object,
            generationTaskCoordinator.Object,
            new Mock<IServiceProvider>().Object,
            new Mock<IImageService>().Object,
            popupService.Object,
            new Mock<ICheckpointSettingsService>().Object,
            new Mock<IAnimationService>().Object,
            new Mock<IToastService>().Object,
            new Mock<IHapticsService>().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            connectionSettingsService.Object);

        return (viewModel, popupService, imageGenerationCoordinator);
    }
}

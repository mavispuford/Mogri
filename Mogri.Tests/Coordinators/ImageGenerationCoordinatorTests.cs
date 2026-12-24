using Moq;
using Mogri.Coordinators;
using Mogri.Interfaces.Services;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class ImageGenerationCoordinatorTests
{
    [Fact]
    public async Task InitializeAsync_SelectedBackendConfigured_InitializesSelectedBackend()
    {
        // Arrange
        var comfyCloudBackend = new Mock<IImageGenerationBackend>();
        comfyCloudBackend.SetupGet(b => b.Name).Returns(Constants.BackendNames.ComfyCloud);
        comfyCloudBackend.Setup(b => b.InitializeAsync(It.IsAny<CancellationToken>())).Returns(Task.CompletedTask);

        var forgeBackend = new Mock<IImageGenerationBackend>();
        forgeBackend.SetupGet(b => b.Name).Returns(Constants.BackendNames.SdForgeNeo);

        var registry = new Mock<IBackendRegistry>();
        registry.Setup(r => r.GetBackend(Constants.BackendNames.ComfyCloud)).Returns(comfyCloudBackend.Object);
        registry.Setup(r => r.GetBackend(Constants.BackendNames.SdForgeNeo)).Returns(forgeBackend.Object);

        var connectionSettingsService = new Mock<IBackendConnectionSettingsService>();
        connectionSettingsService
            .Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo))
            .Returns(Constants.BackendNames.ComfyCloud);

        var coordinator = new ImageGenerationCoordinator(registry.Object, connectionSettingsService.Object);

        // Act
        await coordinator.InitializeAsync();

        // Assert
        comfyCloudBackend.Verify(b => b.InitializeAsync(It.IsAny<CancellationToken>()), Times.Once);
        forgeBackend.Verify(b => b.InitializeAsync(It.IsAny<CancellationToken>()), Times.Never);
    }
}

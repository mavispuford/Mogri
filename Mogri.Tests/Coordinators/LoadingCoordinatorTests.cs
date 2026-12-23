using Moq;
using Mogri.Coordinators;
using Mogri.Interfaces.Services;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class LoadingCoordinatorTests
{
    [Fact]
    public async Task ShowAsync_WhenLoadingPopupNotActive_ShowsLoadingPopupWithMessage()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService.Setup(service => service.TryUpdateLoadingMessage("Loading...")).Returns(false);
        IDictionary<string, object>? capturedParameters = null;
        popupService
            .Setup(service => service.ShowPopupAsync("LoadingPopup", It.IsAny<IDictionary<string, object>?>()))
            .Callback<string, IDictionary<string, object>?>((_, parameters) => capturedParameters = parameters)
            .Returns(Task.CompletedTask);
        var coordinator = new LoadingCoordinator(popupService.Object);

        // Act
        await coordinator.ShowAsync("Loading...");

        // Assert
        popupService.Verify(service => service.TryUpdateLoadingMessage("Loading..."), Times.Once);
        popupService.Verify(service => service.ShowPopupAsync("LoadingPopup", It.IsAny<IDictionary<string, object>?>()), Times.Once);
        Assert.NotNull(capturedParameters);
        Assert.Equal("Loading...", capturedParameters![NavigationParams.LoadingMessage]);
    }

    [Fact]
    public async Task ShowAsync_WhenLoadingPopupAlreadyActive_UpdatesMessageWithoutShowingPopup()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService.Setup(service => service.TryUpdateLoadingMessage("Saving...")).Returns(true);
        var coordinator = new LoadingCoordinator(popupService.Object);

        // Act
        await coordinator.ShowAsync("Saving...");

        // Assert
        popupService.Verify(service => service.TryUpdateLoadingMessage("Saving..."), Times.Once);
        popupService.Verify(service => service.ShowPopupAsync(It.IsAny<string>(), It.IsAny<IDictionary<string, object>?>()), Times.Never);
    }

    [Fact]
    public async Task ShowAsync_WithNullMessage_PassesEmptyString()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService.Setup(service => service.TryUpdateLoadingMessage(string.Empty)).Returns(false);
        IDictionary<string, object>? capturedParameters = null;
        popupService
            .Setup(service => service.ShowPopupAsync("LoadingPopup", It.IsAny<IDictionary<string, object>?>()))
            .Callback<string, IDictionary<string, object>?>((_, parameters) => capturedParameters = parameters)
            .Returns(Task.CompletedTask);
        var coordinator = new LoadingCoordinator(popupService.Object);

        // Act
        await coordinator.ShowAsync(null);

        // Assert
        popupService.Verify(service => service.TryUpdateLoadingMessage(string.Empty), Times.Once);
        popupService.Verify(service => service.ShowPopupAsync("LoadingPopup", It.IsAny<IDictionary<string, object>?>()), Times.Once);
        Assert.NotNull(capturedParameters);
        Assert.Equal(string.Empty, capturedParameters![NavigationParams.LoadingMessage]);
    }

    [Fact]
    public async Task HideAsync_ClosesLoadingPopupByName()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService.Setup(service => service.ClosePopupAsync("LoadingPopup", null)).Returns(Task.CompletedTask);
        var coordinator = new LoadingCoordinator(popupService.Object);

        // Act
        await coordinator.HideAsync();

        // Assert
        popupService.Verify(service => service.ClosePopupAsync("LoadingPopup", null), Times.Once);
    }
}

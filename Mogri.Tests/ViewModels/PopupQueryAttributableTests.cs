using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class PopupQueryAttributableTests
{
    [Theory]
    [InlineData(typeof(PopupBaseViewModel))]
    [InlineData(typeof(HistoryItemPopupViewModel))]
    [InlineData(typeof(ResultItemPopupViewModel))]
    [InlineData(typeof(CanvasSendModePopupViewModel))]
    [InlineData(typeof(SearchableOptionPopupViewModel))]
    [InlineData(typeof(CanvasHistoryPopupViewModel))]
    [InlineData(typeof(PromptStyleEditPopupViewModel))]
    [InlineData(typeof(ResolutionSelectPopupViewModel))]
    public void PopupViewModel_ImplementsPopupQueryAttributableAndNotShellQueryAttributable(Type viewModelType)
    {
        // Arrange / Act
        var implementsPopupQueryAttributable = typeof(IPopupQueryAttributable).IsAssignableFrom(viewModelType);
        var implementsShellQueryAttributable = typeof(IQueryAttributable).IsAssignableFrom(viewModelType);

        // Assert
        Assert.True(implementsPopupQueryAttributable);
        Assert.False(implementsShellQueryAttributable);
    }

    [Fact]
    public void HistoryItemPopupViewModel_ApplyQueryAttributes_WithValidItem_SetsItemAndDoesNotClose()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = new HistoryItemPopupViewModel(
            popupService.Object,
            new Mock<IFileService>().Object,
            new Mock<IHistoryService>().Object,
            new Mock<IImageService>().Object,
            new Mock<IImageGenerationCoordinator>().Object,
            new Mock<IToastService>().Object,
            new Mock<IMainThreadService>().Object,
            new Mock<IClipboardService>().Object);
        var historyItem = new Mock<IHistoryItemViewModel>().Object;
        var query = new Dictionary<string, object>
        {
            { NavigationParams.HistoryItem, historyItem }
        };

        // Act
        viewModel.ApplyQueryAttributes(query);

        // Assert
        Assert.Same(historyItem, viewModel.HistoryItem);
        Assert.Empty(query);
        popupService.Verify(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()), Times.Never);
    }

    [Fact]
    public void ResultItemPopupViewModel_ApplyQueryAttributes_WithValidItem_SetsItemAndDoesNotClose()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = new ResultItemPopupViewModel(
            popupService.Object,
            new Mock<IFileService>().Object,
            new Mock<IToastService>().Object);
        var resultItem = new Mock<IResultItemViewModel>().Object;
        var query = new Dictionary<string, object>
        {
            { NavigationParams.ImageResultItem, resultItem }
        };

        // Act
        viewModel.ApplyQueryAttributes(query);

        // Assert
        Assert.Same(resultItem, viewModel.ResultItem);
        Assert.Empty(query);
        popupService.Verify(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()), Times.Never);
    }

    [Fact]
    public async Task HistoryItemPopupViewModel_ApplyQueryAttributes_WithMissingItem_ClosesPopup()
    {
        // Arrange
        var closeCalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()))
            .Callback(() => closeCalled.TrySetResult(true))
            .Returns(Task.CompletedTask);

        var viewModel = new HistoryItemPopupViewModel(
            popupService.Object,
            new Mock<IFileService>().Object,
            new Mock<IHistoryService>().Object,
            new Mock<IImageService>().Object,
            new Mock<IImageGenerationCoordinator>().Object,
            new Mock<IToastService>().Object,
            new Mock<IMainThreadService>().Object,
            new Mock<IClipboardService>().Object);
        var query = new Dictionary<string, object>();

        // Act
        viewModel.ApplyQueryAttributes(query);
        var completed = await Task.WhenAny(closeCalled.Task, Task.Delay(2000));

        // Assert
        Assert.Same(closeCalled.Task, completed);
        popupService.Verify(service => service.ClosePopupAsync(viewModel, null), Times.Once);
    }

    [Fact]
    public async Task ResultItemPopupViewModel_ApplyQueryAttributes_WithMissingItem_ClosesPopup()
    {
        // Arrange
        var closeCalled = new TaskCompletionSource<bool>(TaskCreationOptions.RunContinuationsAsynchronously);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), It.IsAny<object?>()))
            .Callback(() => closeCalled.TrySetResult(true))
            .Returns(Task.CompletedTask);

        var viewModel = new ResultItemPopupViewModel(
            popupService.Object,
            new Mock<IFileService>().Object,
            new Mock<IToastService>().Object);
        var query = new Dictionary<string, object>();

        // Act
        viewModel.ApplyQueryAttributes(query);
        var completed = await Task.WhenAny(closeCalled.Task, Task.Delay(2000));

        // Assert
        Assert.Same(closeCalled.Task, completed);
        popupService.Verify(service => service.ClosePopupAsync(viewModel, null), Times.Once);
    }
}

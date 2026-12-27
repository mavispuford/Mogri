using LiteDB;
using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class PromptStyleSelectionPageViewModelTests
{
    [Fact]
    public async Task CreatePromptStyleCommand_WhenCancelled_OpensUnsavedStyleWithoutSavingToDatabase()
    {
        // Arrange
        var promptStyleService = new Mock<IPromptStyleService>();
        var popupService = new Mock<IPopupService>();
        var serviceProvider = new Mock<IServiceProvider>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var navigationService = new Mock<INavigationService>();

        var unsavedStyle = new PromptStyleViewModel
        {
            EntityId = "stale-id",
            Name = "Stale",
            Prompt = "Stale prompt",
            NegativePrompt = "Stale negative"
        };
        serviceProvider
            .Setup(sp => sp.GetService(typeof(IPromptStyleViewModel)))
            .Returns(unsavedStyle);

        IDictionary<string, object>? capturedParams = null;
        popupService
            .Setup(p => p.ShowPopupForResultAsync("PromptStyleEditPopup", It.IsAny<IDictionary<string, object>>()))
            .Callback<string, IDictionary<string, object>>((_, parameters) => capturedParams = parameters)
            .ReturnsAsync(false);

        var viewModel = CreateSelectionViewModel(
            promptStyleService.Object,
            popupService.Object,
            serviceProvider.Object,
            loadingCoordinator.Object,
            navigationService.Object);

        // Act
        await viewModel.CreatePromptStyleCommand.ExecuteAsync(null);

        // Assert
        promptStyleService.Verify(s => s.SaveAsync(It.IsAny<PromptStyleEntity>()), Times.Never);
        promptStyleService.Verify(s => s.GetAllAsync(), Times.Never);
        popupService.Verify(
            p => p.DisplayPromptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<Keyboard?>(), It.IsAny<string>()),
            Times.Never);
        Assert.NotNull(capturedParams);
        var passedStyle = Assert.IsAssignableFrom<IPromptStyleViewModel>(capturedParams![NavigationParams.PromptStyle]);
        Assert.Null(passedStyle.EntityId);
        Assert.Equal(string.Empty, passedStyle.Name);
        Assert.Equal(string.Empty, passedStyle.Prompt);
        Assert.Equal(string.Empty, passedStyle.NegativePrompt);
    }

    [Fact]
    public async Task PromptStyleEditPopupViewModel_SaveCommand_PersistsNewStyleAndClosesTrue()
    {
        // Arrange
        var promptStyleService = new Mock<IPromptStyleService>();
        var popupService = new Mock<IPopupService>();
        PromptStyleEntity? savedEntity = null;
        promptStyleService
            .Setup(s => s.SaveAsync(It.IsAny<PromptStyleEntity>()))
            .Callback<PromptStyleEntity>(entity => savedEntity = entity)
            .Returns(Task.CompletedTask);

        var styleViewModel = new PromptStyleViewModel();
        var editPopupViewModel = new PromptStyleEditPopupViewModel(popupService.Object, promptStyleService.Object);
        editPopupViewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptStyle, styleViewModel }
        });
        editPopupViewModel.EditName = "  Synthwave  ";
        editPopupViewModel.EditPrompt = "neon grid, retro";
        editPopupViewModel.EditNegativePrompt = "blurry";

        // Act
        await editPopupViewModel.SaveCommand.ExecuteAsync(null);

        // Assert
        promptStyleService.Verify(s => s.SaveAsync(It.IsAny<PromptStyleEntity>()), Times.Once);
        Assert.NotNull(savedEntity);
        Assert.Equal("Synthwave", savedEntity!.Name);
        Assert.Equal("neon grid, retro", savedEntity.Prompt);
        Assert.Equal("blurry", savedEntity.NegativePrompt);
        Assert.Equal("Synthwave", styleViewModel.Name);
        popupService.Verify(p => p.ClosePopupAsync(editPopupViewModel, true), Times.Once);
    }

    [Fact]
    public void OnBackButtonPressed_CancelsAndReturnsOriginalSettings()
    {
        // Arrange
        IDictionary<string, object>? returnedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => returnedParams = parameters)
            .Returns(Task.CompletedTask);

        var originalSettings = new PromptSettings { PromptStyles = [] };
        var viewModel = CreateSelectionViewModel(
            new Mock<IPromptStyleService>().Object,
            new Mock<IPopupService>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ILoadingCoordinator>().Object,
            navigationService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, originalSettings }
        });
        viewModel.SelectedPromptStyles.Add(new PromptStyleViewModel { Name = "AddedStyle" });

        // Act
        var handled = viewModel.OnBackButtonPressed();

        // Assert
        Assert.True(handled);
        Assert.NotNull(returnedParams);
        var returnedSettings = Assert.IsType<PromptSettings>(returnedParams![NavigationParams.PromptSettings]);
        Assert.Same(originalSettings, returnedSettings);
        Assert.Empty(returnedSettings.PromptStyles);
    }

    [Fact]
    public async Task ResetAndCreateStyle_WhenSaved_DoesNotResurrectOriginalSettingsSelection()
    {
        // Arrange
        var existingEntity = new PromptStyleEntity { Id = ObjectId.NewObjectId(), Name = "Existing", Prompt = "p", NegativePrompt = string.Empty };
        var newEntity = new PromptStyleEntity { Id = ObjectId.NewObjectId(), Name = "NewStyle", Prompt = "p2", NegativePrompt = string.Empty };
        var callCount = 0;
        var promptStyleService = new Mock<IPromptStyleService>();
        promptStyleService
            .Setup(s => s.GetAllAsync())
            .ReturnsAsync(() => ++callCount == 1 ? [existingEntity] : [existingEntity, newEntity]);

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.ShowPopupForResultAsync("PromptStyleEditPopup", It.IsAny<IDictionary<string, object>>()))
            .ReturnsAsync(true);

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(sp => sp.GetService(typeof(IPromptStyleViewModel)))
            .Returns(() => new PromptStyleViewModel());

        var viewModel = CreateSelectionViewModel(
            promptStyleService.Object,
            popupService.Object,
            serviceProvider.Object,
            new Mock<ILoadingCoordinator>().Object,
            new Mock<INavigationService>().Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { PromptStyles = [new PromptStyleViewModel { Name = "Existing" }] } }
        });
        await viewModel.OnNavigatedToAsync();
        Assert.Single(viewModel.SelectedPromptStyles);

        // Act
        viewModel.ResetCommand.Execute(null);
        await viewModel.CreatePromptStyleCommand.ExecuteAsync(null);

        // Assert
        Assert.Empty(viewModel.SelectedPromptStyles);
        Assert.Equal(2, viewModel.AvailablePromptStyles.Count);
    }

    private static PromptStyleSelectionPageViewModel CreateSelectionViewModel(
        IPromptStyleService promptStyleService,
        IPopupService popupService,
        IServiceProvider serviceProvider,
        ILoadingCoordinator loadingCoordinator,
        INavigationService navigationService)
    {
        return new PromptStyleSelectionPageViewModel(
            promptStyleService,
            popupService,
            loadingCoordinator,
            serviceProvider,
            navigationService);
    }
}

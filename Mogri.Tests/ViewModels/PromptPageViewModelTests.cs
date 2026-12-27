using LiteDB;
using Moq;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class PromptPageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_WhenAllPromptStylesRemoved_ClearsSelectedPromptStyles()
    {
        // Arrange
        var styleA = CreatePromptStyle("Cinematic");
        var styleEntities = new List<PromptStyleEntity>
        {
            new() { Id = ObjectId.NewObjectId(), Name = "Cinematic", Prompt = "cinematic", NegativePrompt = string.Empty }
        };
        var (viewModel, _, _) = CreateViewModel(styleEntities, []);
        viewModel.SelectedPromptStyles.Add(styleA);
        ApplyPromptSettings(viewModel, new PromptSettings { PromptStyles = [] });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Empty(viewModel.SelectedPromptStyles);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenAllLorasRemoved_ClearsSelectedLoras()
    {
        // Arrange
        var loraA = CreateLora("DetailTweaker");
        var (viewModel, _, _) = CreateViewModel([], [loraA]);
        viewModel.SelectedLoras.Add(loraA);
        ApplyPromptSettings(viewModel, new PromptSettings { Loras = [] });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Empty(viewModel.SelectedLoras);
    }

    [Fact]
    public async Task OnNavigatedToAsync_AssignsAvailableCollectionsOnMainThread()
    {
        // Arrange
        var styleEntities = new List<PromptStyleEntity>
        {
            new() { Id = ObjectId.NewObjectId(), Name = "Anime", Prompt = "anime", NegativePrompt = string.Empty }
        };
        var loras = new List<ILoraViewModel> { CreateLora("StyleLora") };

        var onMainThread = 0;
        var mainThreadViolations = new List<string>();
        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(m => m.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                Interlocked.Increment(ref onMainThread);
                try
                {
                    action();
                }
                finally
                {
                    Interlocked.Decrement(ref onMainThread);
                }

                return Task.CompletedTask;
            });

        var (viewModel, _, _) = CreateViewModel(styleEntities, loras, mainThreadService.Object);
        viewModel.PropertyChanged += (_, args) =>
        {
            if (args.PropertyName is nameof(PromptPageViewModel.AvailablePromptStyles) or nameof(PromptPageViewModel.AvailableLoras) &&
                Volatile.Read(ref onMainThread) == 0)
            {
                lock (mainThreadViolations)
                {
                    mainThreadViolations.Add(args.PropertyName);
                }
            }
        };

        ApplyPromptSettings(viewModel, new PromptSettings());

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Empty(mainThreadViolations);
        Assert.Single(viewModel.AvailablePromptStyles);
        Assert.Single(viewModel.AvailableLoras);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenSelectedStyleIsDeletedFromStore_RemovesDeletedStyle()
    {
        // Arrange
        var deletedStyle = CreatePromptStyle("DeletedStyle");
        var keptStyle = CreatePromptStyle("KeptStyle");
        var styleEntities = new List<PromptStyleEntity>
        {
            new() { Id = ObjectId.NewObjectId(), Name = "KeptStyle", Prompt = "updated prompt", NegativePrompt = string.Empty }
        };
        var (viewModel, _, _) = CreateViewModel(styleEntities, []);
        viewModel.SelectedPromptStyles.Add(deletedStyle);
        viewModel.SelectedPromptStyles.Add(keptStyle);
        ApplyPromptSettings(viewModel, new PromptSettings { PromptStyles = [deletedStyle, keptStyle] });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Single(viewModel.SelectedPromptStyles);
        Assert.Equal("KeptStyle", viewModel.SelectedPromptStyles[0].Name);
        Assert.Equal("updated prompt", viewModel.SelectedPromptStyles[0].Prompt);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenSelectedStyleDeleted_UpdatesConfirmedSettingsPromptStyles()
    {
        // Arrange
        var deletedStyle = CreatePromptStyle("DeletedStyle");
        var keptStyle = CreatePromptStyle("KeptStyle");
        var styleEntities = new List<PromptStyleEntity>
        {
            new() { Id = ObjectId.NewObjectId(), Name = "KeptStyle", Prompt = "updated prompt", NegativePrompt = string.Empty }
        };
        IDictionary<string, object>? confirmedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(p => confirmedParams = p)
            .Returns(Task.CompletedTask);

        var (viewModel, _, _) = CreateViewModel(styleEntities, [], navigationServiceOverride: navigationService.Object);
        viewModel.SelectedPromptStyles.Add(deletedStyle);
        viewModel.SelectedPromptStyles.Add(keptStyle);
        ApplyPromptSettings(viewModel, new PromptSettings { PromptStyles = [deletedStyle, keptStyle] });

        // Act
        await viewModel.OnNavigatedToAsync();
        await viewModel.ConfirmCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(confirmedParams);
        var confirmedSettings = Assert.IsType<PromptSettings>(confirmedParams![NavigationParams.PromptSettings]);
        var remaining = Assert.Single(confirmedSettings.PromptStyles);
        Assert.Equal("KeptStyle", remaining.Name);
        Assert.Equal("updated prompt", remaining.Prompt);
    }

    [Fact]
    public async Task ResetPageCommand_ClearsSelectedCollectionsAndUnderlyingSettings()
    {
        // Arrange
        var styleA = CreatePromptStyle("Film");
        var loraA = CreateLora("Grain");
        var navigationService = new Mock<INavigationService>();
        IDictionary<string, object>? confirmedParams = null;
        navigationService
            .Setup(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(p => confirmedParams = p)
            .Returns(Task.CompletedTask);

        var (viewModel, _, _) = CreateViewModel([], [], navigationServiceOverride: navigationService.Object);
        ApplyPromptSettings(viewModel, new PromptSettings
        {
            Prompt = "hello",
            NegativePrompt = "bad",
            PromptStyles = [styleA],
            Loras = [loraA]
        });
        viewModel.SelectedPromptStyles.Add(styleA);
        viewModel.SelectedLoras.Add(loraA);

        // Act
        viewModel.ResetPageCommand.Execute(null);
        await viewModel.ConfirmCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(string.Empty, viewModel.Prompt);
        Assert.Equal(string.Empty, viewModel.NegativePrompt);
        Assert.Empty(viewModel.SelectedPromptStyles);
        Assert.Empty(viewModel.SelectedLoras);
        Assert.NotNull(confirmedParams);
        var savedSettings = Assert.IsType<PromptSettings>(confirmedParams![NavigationParams.PromptSettings]);
        Assert.Empty(savedSettings.PromptStyles);
        Assert.Empty(savedSettings.Loras);
    }

    [Fact]
    public void OnBackButtonPressed_AutoSavesPromptEditsViaConfirm()
    {
        // Arrange
        IDictionary<string, object>? savedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => savedParams = parameters)
            .Returns(Task.CompletedTask);

        var (viewModel, _, _) = CreateViewModel([], [], navigationServiceOverride: navigationService.Object);
        ApplyPromptSettings(viewModel, new PromptSettings { Prompt = "initial" });
        viewModel.Prompt = "edited prompt";
        viewModel.NegativePrompt = "blurry";

        // Act
        var handled = viewModel.OnBackButtonPressed();

        // Assert
        Assert.True(handled);
        Assert.NotNull(savedParams);
        var saved = Assert.IsType<PromptSettings>(savedParams![NavigationParams.PromptSettings]);
        Assert.Equal("edited prompt", saved.Prompt);
        Assert.Equal("blurry", saved.NegativePrompt);
    }

    [Fact]
    public void HasSelectedPromptStyles_UpdatesWhenStylesAddedRemovedOrCleared()
    {
        // Arrange
        var (viewModel, _, _) = CreateViewModel([], []);
        var style = CreatePromptStyle("Cinematic");

        // Assert initial
        Assert.False(viewModel.HasSelectedPromptStyles);

        // Act add
        viewModel.SelectedPromptStyles.Add(style);
        Assert.True(viewModel.HasSelectedPromptStyles);

        // Act remove
        viewModel.RemovePromptStyleCommand.Execute(style);
        Assert.False(viewModel.HasSelectedPromptStyles);

        // Act replace collection
        viewModel.SelectedPromptStyles = new System.Collections.ObjectModel.ObservableCollection<IPromptStyleViewModel> { style };
        Assert.True(viewModel.HasSelectedPromptStyles);

        // Act reset
        viewModel.ResetPageCommand.Execute(null);
        Assert.False(viewModel.HasSelectedPromptStyles);
    }

    [Fact]
    public async Task ShowPromptStyleExtractionPromptCommand_WhenNoStylesSelected_DoesNothing()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var (viewModel, _, _) = CreateViewModel([], [], popupServiceOverride: popupService.Object);
        ApplyPromptSettings(viewModel, new PromptSettings { Prompt = "tree" });

        // Act
        await viewModel.ShowPromptStyleExtractionPromptCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ShowPromptStyleExtractionPromptCommand_WhenAccepted_BakesStylesAndClearsPills()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync(
                "Bake Styles into Prompt?",
                It.IsAny<string>(),
                "Bake",
                "Cancel"))
            .ReturnsAsync(true);
        var style = CreatePromptStyle("Cinematic");
        style.Prompt = "dramatic lighting";
        style.NegativePrompt = "washed out";

        var (viewModel, _, _) = CreateViewModel([], [], popupServiceOverride: popupService.Object);
        ApplyPromptSettings(viewModel, new PromptSettings { Prompt = "lone tree", NegativePrompt = "blurry" });
        viewModel.SelectedPromptStyles.Add(style);

        // Act
        await viewModel.ShowPromptStyleExtractionPromptCommand.ExecuteAsync(null);

        // Assert
        Assert.Contains("lone tree", viewModel.Prompt);
        Assert.Contains("dramatic lighting", viewModel.Prompt);
        Assert.Contains("blurry", viewModel.NegativePrompt);
        Assert.Contains("washed out", viewModel.NegativePrompt);
        Assert.Empty(viewModel.SelectedPromptStyles);
        Assert.False(viewModel.HasSelectedPromptStyles);
    }

    private static (
        PromptPageViewModel ViewModel,
        Mock<IPromptStyleService> PromptStyleService,
        Mock<IImageGenerationCoordinator> ImageGenerationCoordinator)
        CreateViewModel(
            List<PromptStyleEntity> promptStyleEntities,
            List<ILoraViewModel> loras,
            IMainThreadService? mainThreadServiceOverride = null,
            INavigationService? navigationServiceOverride = null,
            IPopupService? popupServiceOverride = null)
    {
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator
            .Setup(s => s.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(loras);

        var promptStyleService = new Mock<IPromptStyleService>();
        promptStyleService
            .Setup(s => s.GetAllAsync())
            .ReturnsAsync(promptStyleEntities);

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(sp => sp.GetService(typeof(IPromptStyleViewModel)))
            .Returns(() =>
            {
                var vm = new Mock<IPromptStyleViewModel>();
                vm.SetupAllProperties();
                return vm.Object;
            });

        var mainThreadService = mainThreadServiceOverride;
        if (mainThreadService == null)
        {
            var mockMainThread = new Mock<IMainThreadService>();
            mockMainThread
                .Setup(m => m.InvokeOnMainThreadAsync(It.IsAny<Action>()))
                .Returns<Action>(action =>
                {
                    action();
                    return Task.CompletedTask;
                });
            mainThreadService = mockMainThread.Object;
        }

        var viewModel = new PromptPageViewModel(
            imageGenerationCoordinator.Object,
            new Mock<ILoadingCoordinator>().Object,
            popupServiceOverride ?? new Mock<IPopupService>().Object,
            promptStyleService.Object,
            serviceProvider.Object,
            mainThreadService,
            navigationServiceOverride ?? new Mock<INavigationService>().Object);

        return (viewModel, promptStyleService, imageGenerationCoordinator);
    }

    private static void ApplyPromptSettings(PromptPageViewModel viewModel, PromptSettings settings)
    {
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, settings }
        });
    }

    private static IPromptStyleViewModel CreatePromptStyle(string name)
    {
        var mock = new Mock<IPromptStyleViewModel>();
        mock.SetupAllProperties();
        mock.Object.Name = name;
        return mock.Object;
    }

    private static ILoraViewModel CreateLora(string name)
    {
        var mock = new Mock<ILoraViewModel>();
        mock.SetupGet(l => l.Name).Returns(name);
        return mock.Object;
    }
}

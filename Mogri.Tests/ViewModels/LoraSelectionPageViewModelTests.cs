using CommunityToolkit.Mvvm.Messaging;
using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Messages;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class LoraSelectionPageViewModelTests
{
    [Theory]
    [InlineData(ModelType.SD15, "sd15.safetensors")]
    [InlineData(ModelType.SDXL, "sdxl.safetensors")]
    [InlineData(ModelType.ZImageTurbo, "zimage.safetensors")]
    [InlineData(ModelType.Flux, "flux.safetensors")]
    [InlineData(ModelType.Krea2Turbo, "krea2.safetensors")]
    [InlineData(ModelType.Krea2Raw, "krea2.safetensors")]
    public async Task OnNavigatedToAsync_FiltersPickerByModelType(
        ModelType modelType,
        string expectedCompatibleName)
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = modelType },
            CreateFullCatalog());

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            var names = viewModel.AvailableLoras.Select(l => l.Name).ToList();
            Assert.Equal(2, names.Count);
            Assert.Contains(expectedCompatibleName, names);
            Assert.Contains("unknown.safetensors", names);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedToAsync_AlwaysIncludesUnknownBaseModelWhenFiltering()
    {
        // Arrange
        var catalog = new List<ILoraViewModel>
        {
            CreateLora("krea2.safetensors", LoraBaseModel.Krea2),
            CreateLora("mystery.safetensors", LoraBaseModel.Unknown)
        };
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SDXL },
            catalog);

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            Assert.Single(viewModel.AvailableLoras);
            Assert.Equal("mystery.safetensors", viewModel.AvailableLoras[0].Name);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedToAsync_PlacesUnknownLorasAfterCompatibleLorasPreservingOrder()
    {
        // Arrange
        var catalog = new List<ILoraViewModel>
        {
            CreateLora("unknown_first.safetensors", LoraBaseModel.Unknown),
            CreateLora("sdxl_first.safetensors", LoraBaseModel.SDXL),
            CreateLora("unknown_middle.safetensors", LoraBaseModel.Unknown),
            CreateLora("flux_excluded.safetensors", LoraBaseModel.Flux),
            CreateLora("sdxl_second.safetensors", LoraBaseModel.SDXL),
            CreateLora("unknown_last.safetensors", LoraBaseModel.Unknown)
        };
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SDXL },
            catalog);

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            var names = viewModel.AvailableLoras.Select(l => l.Name).ToList();
            Assert.Equal(
            [
                "sdxl_first.safetensors",
                "sdxl_second.safetensors",
                "unknown_first.safetensors",
                "unknown_middle.safetensors",
                "unknown_last.safetensors"
            ], names);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedToAsync_PreservesSelectedIncompatibleLorasWithStrength()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras =
            [
                new LoraViewModel
                {
                    Name = "krea2.safetensors",
                    Alias = "krea2.safetensors",
                    Strength = 0.75
                }
            ]
        };
        var viewModel = CreateViewModel(settings, catalog);

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            Assert.DoesNotContain(viewModel.AvailableLoras, l => l.Name == "krea2.safetensors");
            Assert.Single(viewModel.SelectedLoras);
            Assert.Equal("krea2.safetensors", viewModel.SelectedLoras[0].Name);
            Assert.Equal(0.75, viewModel.SelectedLoras[0].Strength);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ShowAllLoras_WhenToggledTrueAndFalse_UpdatesAvailableLorasAndResetsLoraToAdd()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.Krea2Turbo },
            catalog);

        try
        {
            await viewModel.OnNavigatedToAsync();
            viewModel.LoraToAdd = viewModel.AvailableLoras[0];

            // Act
            viewModel.ShowAllLoras = true;
            var countWhenShownAll = viewModel.AvailableLoras.Count;
            var loraToAddAfterShowAll = viewModel.LoraToAdd;

            viewModel.LoraToAdd = viewModel.AvailableLoras[0];
            viewModel.ShowAllLoras = false;
            var namesWhenFiltered = viewModel.AvailableLoras.Select(l => l.Name).ToList();
            var loraToAddAfterHide = viewModel.LoraToAdd;

            // Assert
            Assert.Equal(catalog.Count, countWhenShownAll);
            Assert.Null(loraToAddAfterShowAll);
            Assert.Equal(2, namesWhenFiltered.Count);
            Assert.Contains("krea2.safetensors", namesWhenFiltered);
            Assert.Contains("unknown.safetensors", namesWhenFiltered);
            Assert.Null(loraToAddAfterHide);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ConfirmCommand_PreservesSelectedIncompatibleLoras()
    {
        // Arrange
        IDictionary<string, object>? capturedParameters = null;
        var navigationMock = new Mock<INavigationService>();
        navigationMock
            .Setup(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => capturedParameters = parameters)
            .Returns(Task.CompletedTask);

        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras =
            [
                new LoraViewModel
                {
                    Name = "krea2.safetensors",
                    Alias = "krea2.safetensors",
                    Strength = 0.65
                }
            ]
        };
        var viewModel = CreateViewModel(settings, CreateFullCatalog(), navigationMock.Object);

        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            await viewModel.ConfirmCommand.ExecuteAsync(null);

            // Assert
            Assert.NotNull(capturedParameters);
            var returnedSettings = Assert.IsType<PromptSettings>(capturedParameters![NavigationParams.PromptSettings]);
            Assert.Single(returnedSettings.Loras);
            Assert.Equal("krea2.safetensors", returnedSettings.Loras[0].Name);
            Assert.Equal(0.65, returnedSettings.Loras[0].Strength);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public void CommitLoraCommand_DuplicateByName_DoesNotAddDuplicate()
    {
        // Arrange
        var viewModel = CreateViewModel(new PromptSettings(), CreateFullCatalog());
        var existing = CreateLora("krea2.safetensors", LoraBaseModel.Krea2, 0.8);
        var duplicateInstance = CreateLora("krea2.safetensors", LoraBaseModel.Krea2, 1.0);
        viewModel.SelectedLoras.Add(existing);
        viewModel.LoraToAdd = duplicateInstance;

        // Act
        viewModel.CommitLoraCommand.Execute(duplicateInstance);

        // Assert
        Assert.Single(viewModel.SelectedLoras);
        Assert.Same(existing, viewModel.SelectedLoras[0]);
        Assert.Equal(0.8, viewModel.SelectedLoras[0].Strength);
    }

    [Fact]
    public async Task Receive_LoraMetadataUpdatedMessage_RefreshesAvailableLorasWithoutOverwritingSelectedLoras()
    {
        // Arrange
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock
            .SetupSequence(service => service.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateLora("blake.ross_lora_1.safetensors", LoraBaseModel.Unknown),
                CreateLora("sdxl.safetensors", LoraBaseModel.SDXL)
            ])
            .ReturnsAsync(
            [
                CreateLora("blake.ross_lora_1.safetensors", LoraBaseModel.Krea2),
                CreateLora("sdxl.safetensors", LoraBaseModel.SDXL)
            ]);

        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras =
            [
                new LoraViewModel
                {
                    Name = "blake.ross_lora_1.safetensors",
                    Alias = "blake.ross_lora_1.safetensors",
                    Strength = 0.7
                }
            ]
        };

        var viewModel = CreateViewModel(settings, imageGenerationMock.Object);

        try
        {
            await viewModel.OnNavigatedToAsync();
            viewModel.LoraToAdd = viewModel.AvailableLoras.First(l => l.Name == "blake.ross_lora_1.safetensors");

            // Act
            WeakReferenceMessenger.Default.Send(new LoraMetadataUpdatedMessage("ComfyUI"));

            // Assert
            Assert.Single(viewModel.AvailableLoras);
            Assert.Equal("sdxl.safetensors", viewModel.AvailableLoras[0].Name);
            Assert.Null(viewModel.LoraToAdd);
            Assert.Single(viewModel.SelectedLoras);
            Assert.Equal("blake.ross_lora_1.safetensors", viewModel.SelectedLoras[0].Name);
            Assert.Equal(0.7, viewModel.SelectedLoras[0].Strength);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task Receive_LoraMetadataUpdatedMessage_RebindsLoraToAddToRefreshedInstanceWhenStillCompatible()
    {
        // Arrange
        var initialSdxl = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL);
        var refreshedSdxl = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL);
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock
            .SetupSequence(service => service.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([initialSdxl])
            .ReturnsAsync([refreshedSdxl]);

        var viewModel = CreateViewModel(new PromptSettings { ModelType = ModelType.SDXL }, imageGenerationMock.Object);

        try
        {
            await viewModel.OnNavigatedToAsync();
            viewModel.LoraToAdd = initialSdxl;

            // Act
            WeakReferenceMessenger.Default.Send(new LoraMetadataUpdatedMessage("ComfyUI"));

            // Assert
            Assert.Single(viewModel.AvailableLoras);
            Assert.Same(refreshedSdxl, viewModel.AvailableLoras[0]);
            Assert.Same(refreshedSdxl, viewModel.LoraToAdd);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedFromAsync_UnregistersLoraMetadataUpdatedMessage()
    {
        // Arrange
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock
            .Setup(service => service.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(
            [
                CreateLora("blake.ross_lora_1.safetensors", LoraBaseModel.Unknown)
            ]);

        var viewModel = CreateViewModel(new PromptSettings { ModelType = ModelType.SDXL }, imageGenerationMock.Object);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.OnNavigatedFromAsync();
        WeakReferenceMessenger.Default.Send(new LoraMetadataUpdatedMessage("ComfyUI"));

        // Assert
        imageGenerationMock.Verify(service => service.GetLorasAsync(It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task OnBackButtonPressed_CancelsAndReturnsOriginalSettings()
    {
        // Arrange
        IDictionary<string, object>? returnedParams = null;
        var navigationService = new Mock<INavigationService>();
        navigationService
            .Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(parameters => returnedParams = parameters)
            .Returns(Task.CompletedTask);

        var originalSettings = new PromptSettings { Loras = [] };
        var lora = CreateLora("added.safetensors", LoraBaseModel.SDXL);
        var viewModel = CreateViewModel(originalSettings, [lora], navigationService.Object);

        try
        {
            await viewModel.OnNavigatedToAsync();
            viewModel.SelectedLoras.Add(lora);

            // Act
            var handled = viewModel.OnBackButtonPressed();

            // Assert
            Assert.True(handled);
            Assert.NotNull(returnedParams);
            var returnedSettings = Assert.IsType<PromptSettings>(returnedParams![NavigationParams.PromptSettings]);
            Assert.Same(originalSettings, returnedSettings);
            Assert.Empty(returnedSettings.Loras);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    private static List<ILoraViewModel> CreateFullCatalog()
    {
        return
        [
            CreateLora("sd15.safetensors", LoraBaseModel.SD15),
            CreateLora("sdxl.safetensors", LoraBaseModel.SDXL),
            CreateLora("zimage.safetensors", LoraBaseModel.ZImage),
            CreateLora("flux.safetensors", LoraBaseModel.Flux),
            CreateLora("krea2.safetensors", LoraBaseModel.Krea2),
            CreateLora("unknown.safetensors", LoraBaseModel.Unknown)
        ];
    }

    private static LoraViewModel CreateLora(
        string name,
        LoraBaseModel baseModel,
        double strength = 1.0)
    {
        return new LoraViewModel
        {
            Name = name,
            Alias = name,
            BaseModel = baseModel,
            Strength = strength
        };
    }

    private static LoraSelectionPageViewModel CreateViewModel(
        PromptSettings settings,
        List<ILoraViewModel> loras,
        INavigationService? navigationService = null)
    {
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock
            .Setup(service => service.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(loras);

        return CreateViewModel(settings, imageGenerationMock.Object, navigationService);
    }

    private static LoraSelectionPageViewModel CreateViewModel(
        PromptSettings settings,
        IImageGenerationCoordinator imageGenerationCoordinator,
        INavigationService? navigationService = null)
    {
        var popupMock = new Mock<IPopupService>();
        var mainThreadMock = new Mock<IMainThreadService>();
        mainThreadMock
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Callback<Action>(action => action())
            .Returns(Task.CompletedTask);
        var loadingMock = new Mock<ILoadingCoordinator>();

        var viewModel = new LoraSelectionPageViewModel(
            imageGenerationCoordinator,
            popupMock.Object,
            mainThreadMock.Object,
            navigationService ?? Mock.Of<INavigationService>(),
            loadingMock.Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            [NavigationParams.PromptSettings] = settings
        });

        return viewModel;
    }
}

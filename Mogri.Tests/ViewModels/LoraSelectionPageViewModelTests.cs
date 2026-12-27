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
    [InlineData(ModelType.SD15, "sd15.safetensors", "Compatible with SD 1.5")]
    [InlineData(ModelType.SDXL, "sdxl.safetensors", "Compatible with SDXL")]
    [InlineData(ModelType.ZImageTurbo, "zimage.safetensors", "Compatible with Z-Image Turbo")]
    [InlineData(ModelType.Flux, "flux.safetensors", "Compatible with FLUX")]
    [InlineData(ModelType.Krea2Turbo, "krea2.safetensors", "Compatible with Krea 2 Turbo")]
    [InlineData(ModelType.Krea2Raw, "krea2.safetensors", "Compatible with Krea 2 Raw")]
    public async Task OnNavigatedToAsync_FiltersBrowseListByModelTypeAndSetsFilterSubtitle(
        ModelType modelType,
        string expectedCompatibleName,
        string expectedSubtitle)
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
            Assert.Equal(expectedSubtitle, viewModel.FilterSubtitle);
            Assert.True(viewModel.IsShowAllLorasVisible);
            Assert.True(viewModel.IsBrowseTabSelected);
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
            Assert.Equal("Unknown", viewModel.AvailableLoras[0].MetadataBadgeText);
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
    public async Task OnNavigatedToAsync_PreservesSelectedIncompatibleLorasWithStrengthAndOpensSelectedTab()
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
            Assert.False(viewModel.IsBrowseTabSelected);
            Assert.True(viewModel.IsSelectedTabSelected);
            Assert.Equal("Selected (1)", viewModel.SelectedTabLabel);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithoutLoraMetadataSupport_HidesToggleShowsAllAndSuppressesUnknownBadges()
    {
        // Arrange
        var capabilities = new BackendCapabilities
        {
            SupportsLoras = true,
            SupportsLoraMetadata = false
        };
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SDXL },
            CreateFullCatalog(),
            capabilities: capabilities);

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            Assert.False(viewModel.IsShowAllLorasVisible);
            Assert.Equal("All LoRAs", viewModel.FilterSubtitle);
            Assert.Equal(6, viewModel.AvailableLoras.Count);
            Assert.All(viewModel.AvailableLoras, item =>
            {
                Assert.Null(item.MetadataBadgeText);
                Assert.False(item.HasMetadataBadge);
            });
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ShowAllLoras_WhenToggledTrueAndFalse_UpdatesAvailableLorasSubtitleAndBadges()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.Krea2Turbo },
            catalog);

        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            viewModel.ShowAllLoras = true;
            var countWhenShownAll = viewModel.AvailableLoras.Count;
            var subtitleWhenShownAll = viewModel.FilterSubtitle;
            var sdxlBadge = viewModel.AvailableLoras.First(l => l.Name == "sdxl.safetensors").MetadataBadgeText;

            viewModel.ShowAllLoras = false;
            var namesWhenFiltered = viewModel.AvailableLoras.Select(l => l.Name).ToList();
            var subtitleWhenFiltered = viewModel.FilterSubtitle;

            // Assert
            Assert.Equal(catalog.Count, countWhenShownAll);
            Assert.Equal("All LoRAs", subtitleWhenShownAll);
            Assert.Equal("SDXL", sdxlBadge);
            Assert.Equal(2, namesWhenFiltered.Count);
            Assert.Contains("krea2.safetensors", namesWhenFiltered);
            Assert.Contains("unknown.safetensors", namesWhenFiltered);
            Assert.Equal("Compatible with Krea 2 Turbo", subtitleWhenFiltered);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task SearchText_FiltersAcrossFolderAndFilenameAndClearSearchRestores()
    {
        // Arrange
        var catalog = new List<ILoraViewModel>
        {
            CreateLora("styles/watercolor_v2.safetensors", LoraBaseModel.SDXL),
            CreateLora("characters/hero_lora.safetensors", LoraBaseModel.SDXL),
            CreateLora("styles/ink_sketch.safetensors", LoraBaseModel.SDXL)
        };
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SDXL },
            catalog);

        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            viewModel.SearchText = "styles water";

            // Assert filtered
            Assert.True(viewModel.HasSearchText);
            Assert.Single(viewModel.AvailableLoras);
            Assert.Equal("styles/watercolor_v2.safetensors", viewModel.AvailableLoras[0].Name);
            Assert.Equal("1 of 3", viewModel.BrowseCountSummary);

            // Act clear
            viewModel.ClearSearchCommand.Execute(null);

            // Assert restored
            Assert.False(viewModel.HasSearchText);
            Assert.Equal(3, viewModel.AvailableLoras.Count);
            Assert.Equal("3 LoRAs", viewModel.BrowseCountSummary);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ToggleLoraCommand_AddsAndRemovesSelectionWithoutDuplicatesAndSyncsCatalogItem()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SDXL },
            [CreateLora("sdxl.safetensors", LoraBaseModel.SDXL)]);

        try
        {
            await viewModel.OnNavigatedToAsync();
            var catalogItem = viewModel.AvailableLoras[0];

            // Act: add
            viewModel.ToggleLoraCommand.Execute(catalogItem);

            // Assert: added
            Assert.True(catalogItem.IsSelected);
            Assert.Single(viewModel.SelectedLoras);
            Assert.Equal("Selected (1)", viewModel.SelectedTabLabel);
            Assert.True(viewModel.HasSelectedLoras);

            // Act: toggle again removes
            viewModel.ToggleLoraCommand.Execute(catalogItem);

            // Assert: removed
            Assert.False(catalogItem.IsSelected);
            Assert.Empty(viewModel.SelectedLoras);
            Assert.Equal("Selected (0)", viewModel.SelectedTabLabel);
            Assert.False(viewModel.HasSelectedLoras);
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
    public async Task Receive_LoraMetadataUpdatedMessage_RefreshesAvailableLorasWithoutOverwritingSelectedLoras()
    {
        // Arrange
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock.SetupGet(service => service.Capabilities).Returns(BackendCapabilities.Full);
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

            // Act
            WeakReferenceMessenger.Default.Send(new LoraMetadataUpdatedMessage("ComfyUI"));

            // Assert
            Assert.Single(viewModel.AvailableLoras);
            Assert.Equal("sdxl.safetensors", viewModel.AvailableLoras[0].Name);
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
    public async Task OnNavigatedFromAsync_UnregistersLoraMetadataUpdatedMessage()
    {
        // Arrange
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock.SetupGet(service => service.Capabilities).Returns(BackendCapabilities.Full);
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
            var addedItem = new SelectedLoraItemViewModel();
            addedItem.InitWith(lora);
            viewModel.SelectedLoras.Add(addedItem);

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

    [Fact]
    public void SelectedLoraItemViewModel_SliderStrength_SnapsToPointZeroFive()
    {
        // Arrange
        var lora = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 1.0);
        var item = new SelectedLoraItemViewModel();
        item.InitWith(lora);

        // Act
        item.SliderStrength = 1.23;

        // Assert
        Assert.Equal(1.25, item.SliderStrength, precision: 6);
        Assert.Equal(1.25, item.Strength, precision: 6);
        Assert.Equal(1.25, lora.Strength, precision: 6);
        Assert.Equal("1.25", item.StrengthText);
        Assert.False(item.IsOutOfSliderRange);
    }

    [Theory]
    [InlineData("-0.5", -0.5, 0.0)]
    [InlineData("3.5", 3.5, 2.0)]
    public void SelectedLoraItemViewModel_StrengthTextOutsideSliderRange_PreservesUnboundedValue(
        string text,
        double expectedStrength,
        double expectedClampedSlider)
    {
        // Arrange
        var lora = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 1.0);
        var item = new SelectedLoraItemViewModel();
        item.InitWith(lora);

        // Act
        item.StrengthText = text;
        item.CommitStrengthTextCommand.Execute(null);

        // Assert
        Assert.Equal(expectedStrength, item.Strength, precision: 6);
        Assert.Equal(expectedStrength, lora.Strength, precision: 6);
        Assert.Equal(expectedClampedSlider, item.SliderStrength, precision: 6);
        Assert.Equal(text, item.StrengthText);
        Assert.True(item.IsOutOfSliderRange);
    }

    [Fact]
    public void SelectedLoraItemViewModel_SmallSliderFloatEcho_DoesNotOverwriteLoadedOffGridStrength()
    {
        // Arrange
        var lora = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.73);
        var item = new SelectedLoraItemViewModel();
        item.InitWith(lora);

        // Act (simulates iOS UISlider echoing back a 32-bit float representation)
        item.SliderStrength = 0.730000019;

        // Assert
        Assert.Equal(0.73, item.Strength, precision: 6);
        Assert.Equal(0.73, lora.Strength, precision: 6);
        Assert.Equal("0.73", item.StrengthText);
    }

    [Fact]
    public void SelectedLoraItemViewModel_CommitInvalidStrengthText_RevertsToCurrentStrength()
    {
        // Arrange
        var lora = CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.85);
        var item = new SelectedLoraItemViewModel();
        item.InitWith(lora);

        // Act
        item.StrengthText = "not-a-number";
        item.CommitStrengthTextCommand.Execute(null);

        // Assert
        Assert.Equal(0.85, item.Strength, precision: 6);
        Assert.Equal("0.85", item.StrengthText);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithConfiguredLoras_PreservesSavedOrder()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras =
            [
                CreateLora("flux.safetensors", LoraBaseModel.Flux, 0.7),
                CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 1.2)
            ]
        };
        var viewModel = CreateViewModel(settings, catalog);

        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            Assert.Equal(["flux.safetensors", "sdxl.safetensors"], viewModel.SelectedLoras.Select(l => l.Name).ToArray());
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ConfirmCommand_WhenGetLorasFailed_CancelsWithoutWipingSavedLoras()
    {
        // Arrange
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras = [CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.9)]
        };
        var navigationService = new Mock<INavigationService>();
        IDictionary<string, object>? returnedParams = null;
        navigationService
            .Setup(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(p => returnedParams = p)
            .Returns(Task.CompletedTask);
        var coordinator = new Mock<IImageGenerationCoordinator>();
        coordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.Full);
        coordinator.Setup(c => c.GetLorasAsync(It.IsAny<CancellationToken>())).ThrowsAsync(new IOException("offline"));

        var viewModel = CreateViewModel(settings, coordinator.Object, navigationService.Object);
        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            await viewModel.ConfirmCommand.ExecuteAsync(null);

            // Assert
            Assert.NotNull(returnedParams);
            var returnedSettings = Assert.IsType<PromptSettings>(returnedParams![NavigationParams.PromptSettings]);
            Assert.Single(returnedSettings.Loras);
            Assert.Equal("sdxl.safetensors", returnedSettings.Loras[0].Name);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ConfirmCommand_WhenGetLorasReturnsNull_CancelsWithoutWipingSavedLoras()
    {
        // Arrange
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras = [CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.9)]
        };
        var navigationService = new Mock<INavigationService>();
        IDictionary<string, object>? returnedParams = null;
        navigationService
            .Setup(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback<IDictionary<string, object>>(p => returnedParams = p)
            .Returns(Task.CompletedTask);
        var coordinator = new Mock<IImageGenerationCoordinator>();
        coordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.Full);
        coordinator.Setup(c => c.GetLorasAsync(It.IsAny<CancellationToken>())).ReturnsAsync((List<ILoraViewModel>)null!);

        var viewModel = CreateViewModel(settings, coordinator.Object, navigationService.Object);
        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            await viewModel.ConfirmCommand.ExecuteAsync(null);

            // Assert
            Assert.NotNull(returnedParams);
            var returnedSettings = Assert.IsType<PromptSettings>(returnedParams![NavigationParams.PromptSettings]);
            Assert.Single(returnedSettings.Loras);
            Assert.Equal("sdxl.safetensors", returnedSettings.Loras[0].Name);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task OnNavigatedToAsync_WithDuplicateConfiguredLoras_DeduplicatesSelectedLoras()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras =
            [
                CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.7),
                CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 1.3)
            ]
        };
        var viewModel = CreateViewModel(settings, catalog);
        try
        {
            // Act
            await viewModel.OnNavigatedToAsync();

            // Assert
            var selected = Assert.Single(viewModel.SelectedLoras);
            Assert.Equal("sdxl.safetensors", selected.Name);
            Assert.Equal(0.7, selected.Strength, precision: 6);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task ToggleLoraCommand_WhenRemovedAndReAdded_ResetsStrengthToDefault()
    {
        // Arrange
        var catalog = CreateFullCatalog();
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Loras = [CreateLora("sdxl.safetensors", LoraBaseModel.SDXL, 0.4)]
        };
        var viewModel = CreateViewModel(settings, catalog);
        try
        {
            await viewModel.OnNavigatedToAsync();
            var catalogItem = viewModel.AvailableLoras.First(l => l.Name == "sdxl.safetensors");

            // Act
            viewModel.ToggleLoraCommand.Execute(catalogItem);
            viewModel.ToggleLoraCommand.Execute(catalogItem);

            // Assert
            var reAdded = Assert.Single(viewModel.SelectedLoras);
            Assert.Equal(1.0, reAdded.Strength, precision: 6);
        }
        finally
        {
            await viewModel.OnNavigatedFromAsync();
        }
    }

    [Fact]
    public async Task SearchText_WithFormattedFolderSubtitle_MatchesBackslashPath()
    {
        // Arrange
        var lora = CreateLora(@"SDXL\styles\neon.safetensors", LoraBaseModel.SDXL);
        var settings = new PromptSettings { ModelType = ModelType.SDXL };
        var viewModel = CreateViewModel(settings, [lora]);
        try
        {
            await viewModel.OnNavigatedToAsync();

            // Act
            viewModel.SearchText = "SDXL / styles";

            // Assert
            var match = Assert.Single(viewModel.AvailableLoras);
            Assert.Equal(@"SDXL\styles\neon.safetensors", match.Name);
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
        INavigationService? navigationService = null,
        BackendCapabilities? capabilities = null)
    {
        var imageGenerationMock = new Mock<IImageGenerationCoordinator>();
        imageGenerationMock.SetupGet(service => service.Capabilities).Returns(capabilities ?? BackendCapabilities.Full);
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

        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(sp => sp.GetService(typeof(ILoraViewModel)))
            .Returns(() => new LoraViewModel());
        serviceProvider
            .Setup(sp => sp.GetService(typeof(ISelectedLoraItemViewModel)))
            .Returns(() => new SelectedLoraItemViewModel());
        serviceProvider
            .Setup(sp => sp.GetService(typeof(ILoraCatalogItemViewModel)))
            .Returns(() => new LoraCatalogItemViewModel());

        var viewModel = new LoraSelectionPageViewModel(
            imageGenerationCoordinator,
            popupMock.Object,
            mainThreadMock.Object,
            navigationService ?? Mock.Of<INavigationService>(),
            loadingMock.Object,
            serviceProvider.Object);

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            [NavigationParams.PromptSettings] = settings
        });

        return viewModel;
    }
}

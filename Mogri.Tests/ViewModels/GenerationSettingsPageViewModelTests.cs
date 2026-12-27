using CommunityToolkit.Mvvm.Messaging;
using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Messages;
using Mogri.Models;
using Mogri.Tests.TestSupport;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class GenerationSettingsPageViewModelTests
{
    [Fact]
    public async Task OnNavigatedToAsync_ForgeWithoutSourceImageAndUpscalingEnabled_ShowsHiresFixSteps()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { EnableUpscaling = true },
            new BackendCapabilities
            {
                SupportsUpscaling = true,
                SupportsConfigurableUpscaleScale = true,
                SupportsHiresFix = true
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.True(viewModel.IsUpscalerVisible);
        Assert.True(viewModel.IsUpscaleLevelVisible);
        Assert.True(viewModel.IsHiresFixStepsVisible);
        Assert.Equal("Hires Fix pass", viewModel.UpscalingSubtitle);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ForgeWithoutSourceImageAndUpscalingDisabled_HidesUpscaleDetails()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { EnableUpscaling = false },
            new BackendCapabilities
            {
                SupportsUpscaling = true,
                SupportsConfigurableUpscaleScale = true,
                SupportsHiresFix = true
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.False(viewModel.IsUpscalerVisible);
        Assert.False(viewModel.IsUpscaleLevelVisible);
        Assert.False(viewModel.IsHiresFixStepsVisible);
    }

    [Fact]
    public async Task EnableUpscaling_ToggledOn_SelectsDefaultUpscalerAndShowsControls()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { EnableUpscaling = false },
            new BackendCapabilities
            {
                SupportsUpscaling = true,
                SupportsConfigurableUpscaleScale = false,
                SupportsHiresFix = false
            },
            upscalers: ["4x-UltraSharp.pth"]);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.EnableUpscaling = true;

        // Assert
        Assert.Equal("4x-UltraSharp.pth", viewModel.Upscaler);
        Assert.True(viewModel.IsUpscalerVisible);
        Assert.False(viewModel.IsUpscaleLevelVisible);
        Assert.False(viewModel.IsHiresFixStepsVisible);
        Assert.Equal("Pixel upscale model", viewModel.UpscalingSubtitle);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ForgeWithSourceImage_HidesHiresFixSteps()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { InitImage = "source-image", EnableUpscaling = true },
            new BackendCapabilities
            {
                SupportsUpscaling = true,
                SupportsHiresFix = true
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.False(viewModel.IsHiresFixStepsVisible);
        Assert.Equal("Pixel upscale model", viewModel.UpscalingSubtitle);
    }

    [Fact]
    public async Task OnNavigatedToAsync_BackendWithoutUpscaling_HidesHiresFixSteps()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { EnableUpscaling = true },
            new BackendCapabilities { SupportsUpscaling = false });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.False(viewModel.IsUpscalerVisible);
        Assert.False(viewModel.IsUpscaleLevelVisible);
        Assert.False(viewModel.IsHiresFixStepsVisible);
    }

    [Fact]
    public void ToggleAdvancedCommand_DefaultsCollapsedAndTogglesExpandedState()
    {
        // Arrange
        var viewModel = CreateViewModel(new PromptSettings(), BackendCapabilities.Full);

        // Assert default
        Assert.False(viewModel.IsAdvancedExpanded);

        // Act & Assert toggle on
        viewModel.ToggleAdvancedCommand.Execute(null);
        Assert.True(viewModel.IsAdvancedExpanded);

        // Act & Assert toggle off
        viewModel.ToggleAdvancedCommand.Execute(null);
        Assert.False(viewModel.IsAdvancedExpanded);
    }

    [Theory]
    [InlineData(ModelType.SD15)]
    [InlineData(ModelType.SDXL)]
    public async Task OnNavigatedToAsync_IntegratedCheckpointModel_HidesResourceSelectors(ModelType modelType)
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = modelType },
            new BackendCapabilities
            {
                SupportsVaes = true,
                SupportsTextEncoders = true
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.False(viewModel.IsVaeVisible);
        Assert.False(viewModel.IsTextEncoderVisible);
    }

    [Fact]
    public async Task OnNavigatedToAsync_ZImageTurbo_ShowsResourceSelectors()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.ZImageTurbo },
            new BackendCapabilities
            {
                SupportsVaes = true,
                SupportsTextEncoders = true
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.True(viewModel.IsVaeVisible);
        Assert.True(viewModel.IsTextEncoderVisible);
    }

    [Theory]
    [InlineData("krea2_raw_bf16.safetensors", ModelType.Krea2Raw, "52")]
    [InlineData("juggernautXL_ragnarok.safetensors", ModelType.SDXL, "30")]
    [InlineData("flux1-dev.safetensors", ModelType.Flux, "20")]
    [InlineData("z_image_turbo_bf16.safetensors", ModelType.ZImageTurbo, "8")]
    public async Task ModelChanged_WithoutSavedCheckpoint_InfersTypeAndAppliesProfileDefaultsWithoutAlert(
        string newModelKey,
        ModelType expectedType,
        string expectedSteps)
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var initialModel = CreateModel("v1-5-pruned-emaonly.safetensors");
        var newModel = CreateModel(newModelKey);
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.SD15,
                Model = initialModel,
                Width = 512,
                Height = 512
            },
            new BackendCapabilities { UsesModelSamplingShift = true },
            [initialModel, newModel],
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Model = newModel;

        // Assert
        Assert.Equal(expectedType, viewModel.SelectedModelType);
        Assert.Equal(expectedType, viewModel.SelectedModelTypeOption?.Value);
        Assert.Equal(expectedSteps, viewModel.Steps);
        popupService.Verify(
            service => service.DisplayAlertAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
    }

    [Fact]
    public async Task ModelChanged_WithSavedCheckpoint_AppliesSavedModelTypeAndSettings()
    {
        // Arrange
        var initialModel = CreateModel("v1-5-pruned-emaonly.safetensors");
        var customModel = CreateModel("dreamshaper_8.safetensors");
        var checkpointService = new Mock<ICheckpointSettingsService>();
        checkpointService
            .Setup(service => service.Load("dreamshaper_8.safetensors"))
            .Returns(new CheckpointSettings
            {
                ModelType = ModelType.Flux,
                Steps = 18,
                GuidanceScale = 1.5,
                DistilledCfgScale = 4.2,
                Sampler = "Euler",
                Scheduler = "beta",
                Width = 832,
                Height = 1216,
                BatchCount = 2,
                BatchSize = 3,
                EnableTiling = false
            });
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.SD15,
                Model = initialModel
            },
            new BackendCapabilities
            {
                UsesModelSamplingShift = true,
                SupportsDistilledCfgScale = true,
                SupportsSamplerList = true,
                SupportsSchedulers = true,
                SupportsBatchCount = true,
                SupportsImg2ImgBatchSize = true
            },
            [initialModel, customModel],
            checkpointSettingsService: checkpointService);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Model = customModel;

        // Assert
        Assert.Equal(ModelType.Flux, viewModel.SelectedModelType);
        Assert.Equal("18", viewModel.Steps);
        Assert.Equal("1.5", viewModel.CfgScale);
        Assert.Equal("4.2", viewModel.DistilledCfgScale);
        Assert.Equal("832", viewModel.Width);
        Assert.Equal("1216", viewModel.Height);
        Assert.Equal("Flux Guidance:", viewModel.DistilledCfgScaleLabel);
        Assert.Equal("6 (2×3)", viewModel.ImagesSummaryText);
    }

    [Fact]
    public async Task ModelChanged_AmbiguousNameWithoutSavedCheckpoint_PreservesCurrentModelType()
    {
        // Arrange
        var initialModel = CreateModel("v1-5-pruned-emaonly.safetensors");
        var ambiguousModel = CreateModel("dreamshaper_8.safetensors");
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.SD15,
                Model = initialModel
            },
            BackendCapabilities.Full,
            [initialModel, ambiguousModel]);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Model = ambiguousModel;

        // Assert
        Assert.Equal(ModelType.SD15, viewModel.SelectedModelType);
    }

    [Fact]
    public async Task SelectedModelTypeChanged_WithAmbiguousModel_KeepsSelectedModel()
    {
        // Arrange
        var ambiguousModel = CreateModel("dreamshaper_8.safetensors");
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.SD15,
                Model = ambiguousModel
            },
            BackendCapabilities.Full,
            [ambiguousModel]);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.SelectedModelType = ModelType.SDXL;

        // Assert
        Assert.Equal("dreamshaper_8.safetensors", viewModel.Model?.Key);
        Assert.Equal("1024", viewModel.Width);
        Assert.Equal("1024", viewModel.Height);
    }

    [Fact]
    public async Task SelectedModelTypeChanged_ToZImageTurbo_SelectsZImageModel()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                Model = CreateModel("v1-5-pruned-emaonly.safetensors")
            },
            BackendCapabilities.None,
            [
                CreateModel("v1-5-pruned-emaonly.safetensors"),
                CreateModel("z_image_turbo_bf16.safetensors")
            ]);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.SelectedModelType = ModelType.ZImageTurbo;

        // Assert
        Assert.Equal("z_image_turbo_bf16.safetensors", viewModel.Model?.Key);
    }

    [Fact]
    public async Task SelectedModelTypeChanged_ToZImageTurboWithoutMatchingModel_ClearsStaleModel()
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                Model = CreateModel("v1-5-pruned-emaonly.safetensors")
            },
            BackendCapabilities.None,
            [CreateModel("v1-5-pruned-emaonly.safetensors")]);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.SelectedModelType = ModelType.ZImageTurbo;

        // Assert
        Assert.Null(viewModel.Model);
    }

    [Fact]
    public async Task ImagesCountAndBatchControls_SyncCleanlyWithoutClobberingBatchSize()
    {
        // Arrange
        var viewModel = CreateViewModel(new PromptSettings { BatchCount = 1, BatchSize = 1 }, BackendCapabilities.Full);
        await viewModel.OnNavigatedToAsync();

        // Act 1: Essentials Images slider maps to BatchCount, keeps BatchSize = 1
        viewModel.ImagesCount = 4;

        // Assert 1
        Assert.Equal("4", viewModel.BatchCount);
        Assert.Equal("1", viewModel.BatchSize);
        Assert.Equal("4", viewModel.ImagesSummaryText);

        // Act 2: Advanced BatchCount × BatchSize updates breakdown summary without losing BatchSize
        viewModel.BatchCount = "2";
        viewModel.BatchSize = "3";

        // Assert 2
        Assert.Equal("2", viewModel.BatchCount);
        Assert.Equal("3", viewModel.BatchSize);
        Assert.Equal("6 (2×3)", viewModel.ImagesSummaryText);
        Assert.Equal(6, viewModel.ImagesCount);
        Assert.Equal("Total: 6 images (2 × 3)", viewModel.AdvancedBatchSummary);
    }

    [Fact]
    public async Task SeedStateAndRandomizeCommand_ReflectLockedSeedAndResetToRandom()
    {
        // Arrange
        var viewModel = CreateViewModel(new PromptSettings { Seed = 12345 }, BackendCapabilities.Full);
        await viewModel.OnNavigatedToAsync();

        // Assert locked
        Assert.True(viewModel.IsSeedLocked);
        Assert.Equal("Seed: 12345", viewModel.LockedSeedDisplayText);

        // Act
        viewModel.RandomizeSeedCommand.Execute(null);

        // Assert unlocked
        Assert.Equal(string.Empty, viewModel.Seed);
        Assert.False(viewModel.IsSeedLocked);
        Assert.Equal(string.Empty, viewModel.LockedSeedDisplayText);
    }

    [Fact]
    public async Task OnNavigatedToAsync_RandomSeed_LeavesSeedEmptyAndSavesMinusOne()
    {
        // Arrange
        var model = CreateModel("sd_xl_base_1.0.safetensors");
        var backend = CreateBackendMock(BackendCapabilities.Full, [model], model);
        var popupService = new Mock<IPopupService>();
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = model, Seed = -1 } }
        });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert display state
        Assert.Equal(string.Empty, viewModel.Seed);
        Assert.False(viewModel.IsSeedLocked);

        // Act save
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert saved value
        backend.Verify(
            service => service.SaveSettingsAsync(
                It.Is<PromptSettings>(saved => saved.Seed == -1),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Theory]
    [InlineData(ModelType.Flux, false, "Distilled CFG:")]
    [InlineData(ModelType.Flux, true, "Flux Guidance:")]
    [InlineData(ModelType.ZImageTurbo, true, "Shift:")]
    [InlineData(ModelType.Krea2Turbo, true, "Shift:")]
    public async Task OnNavigatedToAsync_DistilledCfgScaleLabel_MatchesBackendAndModelType(
        ModelType modelType,
        bool usesModelSamplingShift,
        string expectedLabel)
    {
        // Arrange
        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = modelType },
            new BackendCapabilities
            {
                SupportsDistilledCfgScale = true,
                UsesModelSamplingShift = usesModelSamplingShift
            });

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Equal(expectedLabel, viewModel.DistilledCfgScaleLabel);
    }

    [Fact]
    public async Task ConfirmSettings_ComfyBackend_DoesNotPromptConfirmModelChange()
    {
        // Arrange
        var currentModel = CreateModel("model-a.safetensors");
        var nextModel = CreateModel("model-b.safetensors");
        var popupService = new Mock<IPopupService>();
        var backend = CreateBackendMock(
            new BackendCapabilities
            {
                ReloadsGlobalCheckpointOnModelChange = false
            },
            [currentModel, nextModel],
            currentModel);
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = currentModel } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Model = nextModel;

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("Confirm Model Change", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>()),
            Times.Never);
        backend.Verify(
            service => service.SaveSettingsAsync(
                It.Is<PromptSettings>(saved => saved.Model != null && saved.Model.Key == "model-b.safetensors"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task ConfirmSettings_ForgeBackendWithDifferentModel_PromptsConfirmModelChange()
    {
        // Arrange
        var currentModel = CreateModel("model-a.safetensors");
        var nextModel = CreateModel("model-b.safetensors");
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync("Confirm Model Change", It.IsAny<string>(), "CHANGE", "Keep"))
            .ReturnsAsync(false);
        var backend = CreateBackendMock(
            BackendCapabilities.Full,
            [currentModel, nextModel],
            currentModel);
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = currentModel } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Model = nextModel;

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            service => service.DisplayAlertAsync("Confirm Model Change", It.IsAny<string>(), "CHANGE", "Keep"),
            Times.Once);
        backend.Verify(
            service => service.SaveSettingsAsync(
                It.Is<PromptSettings>(saved => saved.Model != null && saved.Model.Key == "model-a.safetensors"),
                It.IsAny<CancellationToken>()),
            Times.Once);
    }

    [Fact]
    public async Task DeletePresetCommand_WhenConfirmed_DeletesPresetAndRefreshesList()
    {
        // Arrange
        var presets = new List<string> { "Draft", "Final" };
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayActionSheetAsync("Delete Preset", "Cancel", null, It.IsAny<string[]>()))
            .ReturnsAsync("Draft");
        popupService
            .Setup(service => service.DisplayAlertAsync("Delete Preset", "Are you sure you want to delete \"Draft\"?", "Delete", "Cancel"))
            .ReturnsAsync(true);
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync(() => new List<string>(presets));
        presetService
            .Setup(service => service.DeletePresetAsync("Draft"))
            .Callback(() => presets.Remove("Draft"))
            .Returns(Task.CompletedTask);

        var viewModel = CreateViewModel(
            new PromptSettings(),
            BackendCapabilities.Full,
            popupService: popupService,
            presetService: presetService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.DeletePresetCommand.ExecuteAsync(null);

        // Assert
        presetService.Verify(service => service.DeletePresetAsync("Draft"), Times.Once);
        Assert.Equal(["Final"], viewModel.AvailablePresets);
        Assert.True(viewModel.HasPresets);
    }

    [Fact]
    public async Task DeletePresetCommand_WhenCancelled_DoesNotDeletePreset()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayActionSheetAsync("Delete Preset", "Cancel", null, It.IsAny<string[]>()))
            .ReturnsAsync("Draft");
        popupService
            .Setup(service => service.DisplayAlertAsync("Delete Preset", "Are you sure you want to delete \"Draft\"?", "Delete", "Cancel"))
            .ReturnsAsync(false);
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync(["Draft"]);

        var viewModel = CreateViewModel(
            new PromptSettings(),
            BackendCapabilities.Full,
            popupService: popupService,
            presetService: presetService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.DeletePresetCommand.ExecuteAsync(null);

        // Assert
        presetService.Verify(service => service.DeletePresetAsync(It.IsAny<string>()), Times.Never);
        Assert.Equal(["Draft"], viewModel.AvailablePresets);
    }

    [Fact]
    public async Task ConfirmSettings_IntegratedModel_DoesNotSaveAuxiliaryResources()
    {
        // Arrange
        var model = CreateModel("sd_xl_base_1.0.safetensors");
        var settings = new PromptSettings
        {
            ModelType = ModelType.SDXL,
            Model = model,
            Vae = "Qwen2D_VAE.safetensors",
            TextEncoder = "qwen_3_4b.safetensors"
        };
        var backend = CreateBackendMock(BackendCapabilities.Full, [model], model);
        backend.Setup(service => service.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["Qwen2D_VAE.safetensors"]);
        backend.Setup(service => service.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["qwen_3_4b.safetensors"]);

        var popupService = new Mock<IPopupService>();
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, settings }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        backend.Verify(service => service.SaveSettingsAsync(
            It.Is<PromptSettings>(saved =>
                saved.Vae == null &&
                saved.TextEncoder == null &&
                saved.TextEncoderSecondary == null),
            It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ConfirmSettings_HidesLoadingBeforeNavigatingBack()
    {
        // Arrange
        var callOrder = new List<string>();
        var model = CreateModel("sd_xl_base_1.0.safetensors");
        var backend = CreateBackendMock(BackendCapabilities.Full, [model], model);
        var popupService = new Mock<IPopupService>();
        var navigationService = new Mock<INavigationService>();
        navigationService.Setup(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()))
            .Callback(() => callOrder.Add("GoBack"))
            .Returns(Task.CompletedTask);

        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        loadingCoordinator.Setup(service => service.ShowAsync(It.IsAny<string?>()))
            .Callback(() => callOrder.Add("Show"))
            .Returns(Task.CompletedTask);
        loadingCoordinator.Setup(service => service.HideAsync())
            .Callback(() => callOrder.Add("Hide"))
            .Returns(Task.CompletedTask);

        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { ModelType = ModelType.SDXL, Model = model } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(["Show", "Hide", "GoBack"], callOrder);
    }

    [Fact]
    public async Task ConfirmSettings_WhenSaveThrows_HidesLoadingShowsAlertAndDoesNotNavigateBack()
    {
        // Arrange
        var callOrder = new List<string>();
        var model = CreateModel("sd_xl_base_1.0.safetensors");
        var backend = CreateBackendMock(BackendCapabilities.Full, [model], model);
        backend.Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("Save failed"));

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.DisplayAlertAsync(
                "Error",
                "Failed to save settings. Please try again.",
                "Details",
                "OK"))
            .Callback(() => callOrder.Add("Alert"))
            .ReturnsAsync(false);
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        loadingCoordinator.Setup(service => service.ShowAsync(It.IsAny<string?>()))
            .Callback(() => callOrder.Add("Show"))
            .Returns(Task.CompletedTask);
        loadingCoordinator.Setup(service => service.HideAsync())
            .Callback(() => callOrder.Add("Hide"))
            .Returns(Task.CompletedTask);

        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        var checkpointService = new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            presetService.Object,
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { ModelType = ModelType.SDXL, Model = model } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(["Show", "Hide", "Alert"], callOrder);
        loadingCoordinator.Verify(service => service.HideAsync(), Times.Once);
        popupService.Verify(
            service => service.DisplayAlertAsync(
                "Error",
                "Failed to save settings. Please try again.",
                "Details",
                "OK"),
            Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
    }

    [Fact]
    public async Task ShowResolutionSelectCommand_PassesSelectedModelTypeToPopup()
    {
        // Arrange
        IDictionary<string, object>? capturedParameters = null;
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ShowPopupForResultAsync("ResolutionSelectPopup", It.IsAny<IDictionary<string, object>>()))
            .Callback<string, IDictionary<string, object>>((_, parameters) => capturedParameters = parameters)
            .ReturnsAsync((object?)null);

        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.SD15, Width = 512, Height = 512 },
            BackendCapabilities.None,
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ShowResolutionSelectCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(capturedParameters);
        Assert.Equal(ModelType.SD15, capturedParameters[NavigationParams.ModelType]);
        Assert.Equal("512", capturedParameters[NavigationParams.Width]);
        Assert.Equal("512", capturedParameters[NavigationParams.Height]);
    }

    [Fact]
    public async Task SelectModelCommand_WhenOptionSelected_UpdatesModelAndInfersType()
    {
        // Arrange
        IDictionary<string, object>? capturedParameters = null;
        var initialModel = CreateModel("v1-5-pruned.safetensors");
        var fluxModel = CreateModel("flux\\flux1-dev.safetensors");
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ShowPopupForResultAsync("SearchableOptionPopup", It.IsAny<IDictionary<string, object>>()))
            .Callback<string, IDictionary<string, object>>((_, parameters) => capturedParameters = parameters)
            .ReturnsAsync(fluxModel.Key);

        var viewModel = CreateViewModel(
            new PromptSettings { Model = initialModel, ModelType = ModelType.SD15 },
            new BackendCapabilities { UsesModelSamplingShift = true },
            [initialModel, fluxModel],
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.SelectModelCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(capturedParameters);
        Assert.Equal("Select Model", capturedParameters[NavigationParams.OptionTitle]);
        Assert.Equal(initialModel.Key, capturedParameters[NavigationParams.SelectedOptionKey]);
        var options = Assert.IsType<List<SearchableOptionItem>>(capturedParameters[NavigationParams.OptionItems]);
        Assert.Equal(2, options.Count);
        Assert.True(options[0].IsSelected);
        Assert.Equal("flux1-dev.safetensors", options[1].Title);
        Assert.Equal("flux", options[1].Subtitle);

        Assert.Equal(fluxModel.Key, viewModel.Model?.Key);
        Assert.Equal(ModelType.Flux, viewModel.SelectedModelType);
        Assert.Equal("flux1-dev.safetensors", viewModel.SelectedModelDisplayText);
        Assert.Equal("flux", viewModel.SelectedModelFolderText);
        Assert.True(viewModel.HasSelectedModelFolder);
        Assert.True(viewModel.HasSelectedModel);
    }

    [Fact]
    public async Task SelectModelCommand_WhenCancelled_LeavesModelUnchanged()
    {
        // Arrange
        var initialModel = CreateModel("v1-5-pruned.safetensors");
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(service => service.ShowPopupForResultAsync("SearchableOptionPopup", It.IsAny<IDictionary<string, object>>()))
            .ReturnsAsync((object?)null);

        var viewModel = CreateViewModel(
            new PromptSettings { Model = initialModel, ModelType = ModelType.SD15 },
            BackendCapabilities.Full,
            [initialModel],
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.SelectModelCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(initialModel.Key, viewModel.Model?.Key);
        Assert.Equal(ModelType.SD15, viewModel.SelectedModelType);
    }

    [Fact]
    public async Task SelectVaeAndTextEncoderCommands_UpdateSelectionsWhenPopupReturnsKeys()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        popupService
            .SetupSequence(service => service.ShowPopupForResultAsync("SearchableOptionPopup", It.IsAny<IDictionary<string, object>>()))
            .ReturnsAsync("ae.safetensors")
            .ReturnsAsync("qwen_3_4b.safetensors");

        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.ZImageTurbo },
            new BackendCapabilities { SupportsVaes = true, SupportsTextEncoders = true },
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.SelectVaeCommand.ExecuteAsync(null);
        await viewModel.SelectTextEncoderCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal("ae.safetensors", viewModel.Vae);
        Assert.Equal("ae.safetensors", viewModel.SelectedVaeDisplayText);
        Assert.Equal("qwen_3_4b.safetensors", viewModel.TextEncoder);
        Assert.Equal("qwen_3_4b.safetensors", viewModel.SelectedTextEncoderDisplayText);
    }

    [Fact]
    public void SelectedModelDisplayText_WhenModelIsNull_ReturnsPlaceholderWithoutFolder()
    {
        // Arrange
        var viewModel = CreateViewModel(new PromptSettings { Model = null }, BackendCapabilities.Full);

        // Act & Assert
        Assert.False(viewModel.HasSelectedModel);
        Assert.Equal("Select a model", viewModel.SelectedModelDisplayText);
        Assert.Null(viewModel.SelectedModelFolderText);
        Assert.False(viewModel.HasSelectedModelFolder);
    }

    [Fact]
    public async Task OnBackButtonPressed_CancelsWithoutSavingSettings()
    {
        // Arrange
        var backend = CreateBackendMock(BackendCapabilities.Full, [], null);
        var navigationService = new Mock<INavigationService>();
        var presetService = new Mock<IPresetService>();
        presetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            new Mock<IPopupService>().Object,
            navigationService.Object,
            new Mock<ILoadingCoordinator>().Object,
            presetService.Object,
            new Mock<ICheckpointSettingsService>().Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Steps = 20 } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Steps = "50";

        // Act
        var handled = viewModel.OnBackButtonPressed();

        // Assert
        Assert.True(handled);
        backend.Verify(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()), Times.Never);
        navigationService.Verify(service => service.GoBackAsync(), Times.Once);
        navigationService.Verify(service => service.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Never);
    }

    [Fact]
    public async Task ResetValuesCommand_WithFluxModelType_UsesProfileDefaultsAndKeepsModel()
    {
        // Arrange
        var fluxModel = CreateModel("flux-dev.safetensors");
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Confirm Reset", It.IsAny<string>(), "RESET", "Cancel"))
            .ReturnsAsync(true);
        var viewModel = CreateViewModel(
            new PromptSettings { Model = fluxModel, ModelType = ModelType.Flux, Steps = 50, GuidanceScale = 7.5 },
            BackendCapabilities.Full,
            models: [fluxModel],
            popupService: popupService);
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ResetValuesCommand.ExecuteAsync(null);

        // Assert
        var profile = GenerationProfile.GetDefault(ModelType.Flux);
        Assert.Same(fluxModel, viewModel.Model);
        Assert.Equal(profile.DefaultSteps.ToString(), viewModel.Steps);
        Assert.Equal(profile.DefaultCfg.ToString(System.Globalization.CultureInfo.InvariantCulture), viewModel.CfgScale);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WithNegativeSeedOtherThanMinusOne_NormalizesToMinusOne()
    {
        // Arrange
        PromptSettings? savedSettings = null;
        var backend = CreateBackendMock(BackendCapabilities.Full, [], null);
        backend
            .Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Callback<PromptSettings, CancellationToken>((settings, _) => savedSettings = settings)
            .Returns(Task.CompletedTask);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            new Mock<IPopupService>().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Seed = -1 } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Seed = "-5";

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(savedSettings);
        Assert.Equal(-1, savedSettings!.Seed);
    }

    [Fact]
    public async Task LoadPresetCommand_WhenPresetLoaded_PreservesInitImageThumbnail()
    {
        // Arrange
        PromptSettings? savedSettings = null;
        var backend = CreateBackendMock(BackendCapabilities.Full, [], null);
        backend
            .Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Callback<PromptSettings, CancellationToken>((settings, _) => savedSettings = settings)
            .Returns(Task.CompletedTask);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayActionSheetAsync("Load Preset", "Cancel", null, It.IsAny<string[]>()))
            .ReturnsAsync("MyPreset");
        var presetService = new Mock<IPresetService>();
        presetService.Setup(p => p.GetPresetsAsync()).ReturnsAsync(["MyPreset"]);
        presetService.Setup(p => p.LoadPresetAsync("MyPreset")).ReturnsAsync(new PromptSettings { Steps = 12, InitImageThumbnail = string.Empty });
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            presetService.Object,
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { InitImage = "img-data", InitImageThumbnail = "thumb-data", Mask = "mask-data" } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.LoadPresetCommand.ExecuteAsync(null);
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal("12", viewModel.Steps);
        Assert.NotNull(savedSettings);
        Assert.Equal("thumb-data", savedSettings!.InitImageThumbnail);
        Assert.Equal("img-data", savedSettings.InitImage);
        Assert.Equal("mask-data", savedSettings.Mask);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WhenForgeUserKeepsCurrentModel_PreservesInitialModelType()
    {
        // Arrange
        var currentModel = CreateModel("sdxl-base.safetensors");
        var fluxModel = CreateModel("flux-dev.safetensors");
        PromptSettings? savedSettings = null;
        var backend = CreateBackendMock(BackendCapabilities.Full, [currentModel, fluxModel], currentModel);
        backend
            .Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Callback<PromptSettings, CancellationToken>((settings, _) => savedSettings = settings)
            .Returns(Task.CompletedTask);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Confirm Model Change", It.IsAny<string>(), "CHANGE", "Keep"))
            .ReturnsAsync(false);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = currentModel, ModelType = ModelType.SDXL } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Model = fluxModel;

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(savedSettings);
        Assert.Same(currentModel, savedSettings!.Model);
        Assert.Equal(ModelType.SDXL, savedSettings.ModelType);
    }

    [Fact]
    public async Task OnSelectedModelTypeChanged_WithComfyUiSnakeCaseLists_ResolvesSamplerAndScheduler()
    {
        // Arrange
        var backend = CreateBackendMock(BackendCapabilities.Full, [CreateModel("sdxl.safetensors")], null);
        backend
            .Setup(s => s.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string>
            {
                ["euler"] = "euler",
                ["dpmpp_2m"] = "dpmpp_2m"
            });
        backend
            .Setup(s => s.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["simple", "karras", "beta"]);

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            new Mock<IPopupService>().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { ModelType = ModelType.Flux, Sampler = "euler", Scheduler = "beta" } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.SelectedModelType = ModelType.SDXL;

        // Assert
        Assert.Equal("dpmpp_2m", viewModel.Sampler);
        Assert.Equal("karras", viewModel.Scheduler);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WhenForgeUserKeepsCurrentModelAfterModelSwitch_RestoresKeptCheckpointSettings()
    {
        // Arrange
        var currentModel = CreateModel("sdxl-base.safetensors");
        var fluxModel = CreateModel("flux-dev.safetensors");
        PromptSettings? savedSettings = null;
        var backend = CreateBackendMock(BackendCapabilities.Full, [currentModel, fluxModel], currentModel);
        backend
            .Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Callback<PromptSettings, CancellationToken>((settings, _) => savedSettings = settings)
            .Returns(Task.CompletedTask);
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayAlertAsync("Confirm Model Change", It.IsAny<string>(), "CHANGE", "Keep"))
            .ReturnsAsync(false);
        var checkpointService = new Mock<ICheckpointSettingsService>();
        checkpointService
            .Setup(s => s.Load(currentModel.Key))
            .Returns(new CheckpointSettings { ModelType = ModelType.SDXL, Steps = 32, GuidanceScale = 6.5, Width = 896, Height = 1152, Sampler = "DPM++ 2M", Scheduler = "Karras", BatchCount = 1, BatchSize = 1 });
        checkpointService
            .Setup(s => s.Load(fluxModel.Key))
            .Returns(new CheckpointSettings { ModelType = ModelType.Flux, Steps = 20, GuidanceScale = 1.0, DistilledCfgScale = 3.5, Width = 1024, Height = 1024, Sampler = "Euler", Scheduler = "Beta", BatchCount = 2, BatchSize = 1 });

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            checkpointService.Object,
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = currentModel, ModelType = ModelType.SDXL, Steps = 32, GuidanceScale = 6.5 } }
        });
        await viewModel.OnNavigatedToAsync();
        viewModel.Model = fluxModel;

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(savedSettings);
        Assert.Same(currentModel, savedSettings!.Model);
        Assert.Equal(ModelType.SDXL, savedSettings.ModelType);
        Assert.Equal(32, savedSettings.Steps);
        Assert.Equal(6.5, savedSettings.GuidanceScale);
        Assert.Equal(896, savedSettings.Width);
        Assert.Equal(1152, savedSettings.Height);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WhenModelIsNullAndModelsExist_BlocksSaveAndPromptsUser()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var backend = CreateBackendMock(BackendCapabilities.Full, [CreateModel("sdxl.safetensors")], null);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = null, ModelType = ModelType.SDXL } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(p => p.DisplayAlertAsync("Model Required", It.IsAny<string>(), "OK"), Times.Once);
        backend.Verify(b => b.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task ConfirmSettingsCommand_WithFluxAuxiliaryResourcesInPortableHost_SucceedsWithoutPreferencesException()
    {
        // Arrange
        var fluxModel = CreateModel("flux-dev.safetensors");
        var backend = CreateBackendMock(BackendCapabilities.Full with { ReloadsGlobalCheckpointOnModelChange = false }, [fluxModel], fluxModel);
        var popupService = new Mock<IPopupService>();
        var navigationService = new Mock<INavigationService>();
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            navigationService.Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = fluxModel, ModelType = ModelType.Flux, Vae = "ae.safetensors", TextEncoder = "qwen_3_4b.safetensors" } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert
        backend.Verify(b => b.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()), Times.Once);
        navigationService.Verify(n => n.GoBackAsync(It.IsAny<IDictionary<string, object>>()), Times.Once);
    }

    [Fact]
    public async Task SavePresetCommand_WhenSwitchingFromFluxToSdxl_ClearsStaleDistilledCfgScale()
    {
        // Arrange
        PromptSettings? savedPreset = null;
        var presetService = new Mock<IPresetService>();
        presetService.Setup(p => p.GetPresetsAsync()).ReturnsAsync([]);
        presetService
            .Setup(p => p.SavePresetAsync("MyPreset", It.IsAny<PromptSettings>()))
            .Callback<string, PromptSettings>((_, s) => savedPreset = s)
            .Returns(Task.CompletedTask);

        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(p => p.DisplayPromptAsync("Save Preset", It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string>(), It.IsAny<string?>(), It.IsAny<int>(), It.IsAny<Keyboard?>(), It.IsAny<string>()))
            .ReturnsAsync("MyPreset");

        var viewModel = CreateViewModel(
            new PromptSettings { ModelType = ModelType.Flux, DistilledCfgScale = 3.5 },
            BackendCapabilities.Full,
            models: [CreateModel("sdxl.safetensors")],
            popupService: popupService,
            presetService: presetService);
        await viewModel.OnNavigatedToAsync();
        viewModel.SelectedModelType = ModelType.SDXL;

        // Act
        await viewModel.SavePresetCommand.ExecuteAsync(null);

        // Assert
        Assert.NotNull(savedPreset);
        Assert.Null(savedPreset!.DistilledCfgScale);
    }

    [Fact]
    public async Task ConfirmSettings_AuxiliaryModel_SavesAndClearsVaeAndTextEncoderViaInjectedPreferences()
    {
        // Arrange
        var model = CreateModel("custom_model.safetensors");
        var preferences = new InMemoryPreferences();
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.Flux,
                Model = model,
                Vae = "ae.safetensors",
                TextEncoder = "qwen_3_4b.safetensors"
            },
            new BackendCapabilities
            {
                SupportsVaes = true,
                SupportsTextEncoders = true
            },
            models: [model],
            preferences: preferences);
        await viewModel.OnNavigatedToAsync();

        // Act: Save with explicit VAE & text encoder
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert saved
        Assert.Equal("ae.safetensors", preferences.Get($"Vae_{model.Key}", string.Empty));
        Assert.Equal("qwen_3_4b.safetensors", preferences.Get($"TextEncoder_{model.Key}", string.Empty));

        // Act: Switch to an integrated model type (which does not use auxiliary resources) and save again
        viewModel.SelectedModelType = ModelType.SDXL;
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert removed
        Assert.False(preferences.ContainsKey($"Vae_{model.Key}"));
        Assert.False(preferences.ContainsKey($"TextEncoder_{model.Key}"));
    }

    [Fact]
    public async Task OnNavigatedToAsync_AuxiliaryModel_RestoresVaeAndTextEncoderFromInjectedPreferences()
    {
        // Arrange
        var model = CreateModel("flux1-dev.safetensors");
        var preferences = new InMemoryPreferences();
        preferences.Set($"Vae_{model.Key}", "ae.safetensors");
        preferences.Set($"TextEncoder_{model.Key}", "qwen_3_4b.safetensors");
        var viewModel = CreateViewModel(
            new PromptSettings
            {
                ModelType = ModelType.Flux,
                Model = model
            },
            new BackendCapabilities
            {
                SupportsVaes = true,
                SupportsTextEncoders = true
            },
            models: [model],
            preferences: preferences);

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.Equal("ae.safetensors", viewModel.Vae);
        Assert.Equal("qwen_3_4b.safetensors", viewModel.TextEncoder);
    }

    [Fact]
    public async Task ModelChanged_WithDetectedTypeAndStaleNonOverrideCheckpoint_HealsToDetectedTypeAndDefaults()
    {
        // Arrange
        var initialModel = CreateModel("sd_xl_base_1.0.safetensors");
        var kreaModel = CreateModel("opaqueV6Turbo_v10.safetensors", ModelType.Krea2Turbo);
        var checkpointService = new Mock<ICheckpointSettingsService>();
        checkpointService
            .Setup(s => s.Load(kreaModel.Key))
            .Returns(new CheckpointSettings
            {
                ModelType = ModelType.SDXL,
                IsModelTypeUserOverride = false,
                Steps = 30,
                GuidanceScale = 7.0,
                Width = 1024,
                Height = 1024
            });
        var viewModel = CreateViewModel(
            new PromptSettings { Model = initialModel, ModelType = ModelType.SDXL },
            BackendCapabilities.Full,
            [initialModel, kreaModel],
            checkpointSettingsService: checkpointService);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Model = kreaModel;

        // Assert
        var kreaProfile = GenerationProfile.GetDefault(ModelType.Krea2Turbo);
        Assert.Equal(ModelType.Krea2Turbo, viewModel.SelectedModelType);
        Assert.Equal("Krea 2 Turbo", viewModel.SelectedModelTypeDisplayText);
        Assert.False(viewModel.IsModelTypeUnverified);
        Assert.Equal(kreaProfile.DefaultSteps.ToString(), viewModel.Steps);
    }

    [Fact]
    public async Task ModelChanged_WithUserOverrideCheckpoint_PreservesOverriddenTypeOverDetectedType()
    {
        // Arrange
        var initialModel = CreateModel("sd_xl_base_1.0.safetensors");
        var kreaModel = CreateModel("opaqueV6Turbo_v10.safetensors", ModelType.Krea2Turbo);
        var checkpointService = new Mock<ICheckpointSettingsService>();
        checkpointService
            .Setup(s => s.Load(kreaModel.Key))
            .Returns(new CheckpointSettings
            {
                ModelType = ModelType.Krea2Raw,
                IsModelTypeUserOverride = true,
                Steps = 44,
                GuidanceScale = 4.0,
                Width = 1024,
                Height = 1024,
                BatchCount = 1,
                BatchSize = 1
            });
        var viewModel = CreateViewModel(
            new PromptSettings { Model = initialModel, ModelType = ModelType.SDXL },
            BackendCapabilities.Full,
            [initialModel, kreaModel],
            checkpointSettingsService: checkpointService);
        await viewModel.OnNavigatedToAsync();

        // Act
        viewModel.Model = kreaModel;

        // Assert
        Assert.Equal(ModelType.Krea2Raw, viewModel.SelectedModelType);
        Assert.Equal("44", viewModel.Steps);
        Assert.False(viewModel.IsModelTypeUnverified);
    }

    [Fact]
    public async Task ModelChanged_UnknownModelWithoutOverride_MarksUnverifiedAndManualChangeSetsOverride()
    {
        // Arrange
        PromptSettings? savedSettings = null;
        var initialModel = CreateModel("sd_xl_base_1.0.safetensors");
        var unknownModel = CreateModel("mystery_merge_v1.safetensors");
        var backend = CreateBackendMock(
            BackendCapabilities.Full with { ReloadsGlobalCheckpointOnModelChange = false },
            [initialModel, unknownModel],
            initialModel);
        backend
            .Setup(s => s.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Callback<PromptSettings, CancellationToken>((settings, _) => savedSettings = settings)
            .Returns(Task.CompletedTask);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            new Mock<IPopupService>().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = initialModel, ModelType = ModelType.SDXL } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act: switch to unrecognized model
        viewModel.Model = unknownModel;

        // Assert: flagged unverified, ExpandAdvanced opens section
        Assert.True(viewModel.IsModelTypeUnverified);
        viewModel.ExpandAdvancedCommand.Execute(null);
        Assert.True(viewModel.IsAdvancedExpanded);

        // Act: manually override model type and save
        viewModel.SelectedModelType = ModelType.Krea2Turbo;
        await viewModel.ConfirmSettingsCommand.ExecuteAsync(null);

        // Assert: user override persisted and unverified banner cleared
        Assert.False(viewModel.IsModelTypeUnverified);
        Assert.NotNull(savedSettings);
        Assert.Equal(ModelType.Krea2Turbo, savedSettings!.ModelType);
        Assert.True(savedSettings.IsModelTypeUserOverride);
    }

    [Fact]
    public async Task SelectModelCommand_WhenModelHasNoDetectedType_RunsOnDemandDetection()
    {
        // Arrange
        var initialModel = CreateModel("sd_xl_base_1.0.safetensors");
        var opaqueKreaModel = CreateModel("opaqueV6Turbo_v10.safetensors");
        var popupService = new Mock<IPopupService>();
        popupService
            .Setup(s => s.ShowPopupForResultAsync("SearchableOptionPopup", It.IsAny<IDictionary<string, object>>()))
            .ReturnsAsync(opaqueKreaModel.Key);
        var backend = CreateBackendMock(BackendCapabilities.Full, [initialModel, opaqueKreaModel], initialModel);
        backend
            .Setup(s => s.DetectModelTypeAsync(opaqueKreaModel, It.IsAny<CancellationToken>()))
            .ReturnsAsync(ModelType.Krea2Turbo);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            popupService.Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = initialModel, ModelType = ModelType.SDXL } }
        });
        await viewModel.OnNavigatedToAsync();

        // Act
        await viewModel.SelectModelCommand.ExecuteAsync(null);

        // Assert
        Assert.Equal(ModelType.Krea2Turbo, viewModel.SelectedModelType);
        Assert.False(viewModel.IsModelTypeUnverified);
        backend.Verify(s => s.DetectModelTypeAsync(opaqueKreaModel, It.IsAny<CancellationToken>()), Times.Once);
    }

    [Fact]
    public async Task ModelMetadataUpdatedMessage_RefreshesActiveModelAndUnregistersOnNavigateFrom()
    {
        // Arrange
        var model = CreateModel("opaque_merge_v1.safetensors", detectedModelType: null);
        var updatedModel = CreateModel("opaque_merge_v1.safetensors", detectedModelType: ModelType.SDXL);
        var backend = CreateBackendMock(BackendCapabilities.Full, [model], model);
        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            new Mock<IPopupService>().Object,
            new Mock<INavigationService>().Object,
            new Mock<ILoadingCoordinator>().Object,
            Mock.Of<IPresetService>(),
            Mock.Of<ICheckpointSettingsService>(),
            new InMemoryPreferences(),
            CreateMainThreadService());
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, new PromptSettings { Model = model, ModelType = ModelType.SDXL } }
        });
        await viewModel.OnNavigatedToAsync();
        Assert.True(viewModel.IsModelTypeUnverified);

        backend.Setup(s => s.GetModelsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([updatedModel]);

        // Act: broadcast while active
        WeakReferenceMessenger.Default.Send(new ModelMetadataUpdatedMessage("ComfyUI"));
        await Task.Delay(50);

        // Assert: active page refreshed and cleared unverified hint
        Assert.False(viewModel.IsModelTypeUnverified);
        Assert.Equal(ModelType.SDXL, viewModel.AvailableModelValues[0].DetectedModelType);

        // Act: navigate away and broadcast again with a conflicting detected type
        await viewModel.OnNavigatedFromAsync();
        var afterLeaveModel = CreateModel("opaque_merge_v1.safetensors", detectedModelType: ModelType.Flux);
        backend.Setup(s => s.GetModelsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([afterLeaveModel]);
        WeakReferenceMessenger.Default.Send(new ModelMetadataUpdatedMessage("ComfyUI"));
        await Task.Delay(50);

        // Assert: unsubscribed, so stale state is untouched
        Assert.False(viewModel.IsModelTypeUnverified);
        Assert.Equal(ModelType.SDXL, viewModel.Model?.DetectedModelType);
    }

    [Fact]
    public async Task OnNavigatedToAsync_WhenDetectedTypeMismatchesSelectedTypeWithoutOverride_KeepsUnverifiedTrue()
    {
        // Arrange
        var model = CreateModel("flux_checkpoint.safetensors", detectedModelType: ModelType.Flux);
        var viewModel = CreateViewModel(
            new PromptSettings { Model = model, ModelType = ModelType.SDXL, IsModelTypeUserOverride = false },
            BackendCapabilities.Full,
            models: [model]);

        // Act
        await viewModel.OnNavigatedToAsync();

        // Assert
        Assert.True(viewModel.IsModelTypeUnverified);
    }

    private static GenerationSettingsPageViewModel CreateViewModel(
        PromptSettings settings,
        BackendCapabilities capabilities,
        List<IModelViewModel>? models = null,
        List<string>? upscalers = null,
        Mock<IPopupService>? popupService = null,
        Mock<IPresetService>? presetService = null,
        Mock<ICheckpointSettingsService>? checkpointSettingsService = null,
        Microsoft.Maui.Storage.IPreferences? preferences = null)
    {
        var backend = CreateBackendMock(capabilities, models ?? [], null, upscalers);
        var resolvedPopupService = popupService ?? new Mock<IPopupService>();
        var navigationService = new Mock<INavigationService>();
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var resolvedPresetService = presetService ?? new Mock<IPresetService>();
        if (presetService == null)
        {
            resolvedPresetService.Setup(service => service.GetPresetsAsync()).ReturnsAsync([]);
        }

        var resolvedCheckpointService = checkpointSettingsService ?? new Mock<ICheckpointSettingsService>();

        var viewModel = new GenerationSettingsPageViewModel(
            backend.Object,
            resolvedPopupService.Object,
            navigationService.Object,
            loadingCoordinator.Object,
            resolvedPresetService.Object,
            resolvedCheckpointService.Object,
            preferences ?? new InMemoryPreferences(),
            CreateMainThreadService());

        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, settings }
        });

        return viewModel;
    }

    private static Mock<IImageGenerationCoordinator> CreateBackendMock(
        BackendCapabilities capabilities,
        List<IModelViewModel> models,
        IModelViewModel? selectedModel,
        List<string>? upscalers = null)
    {
        var backend = new Mock<IImageGenerationCoordinator>();
        backend.SetupGet(service => service.Capabilities).Returns(capabilities);
        backend.Setup(service => service.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string>());
        backend.Setup(service => service.GetUpscalersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync((upscalers ?? []).Select(CreateUpscaler).ToList());
        backend.Setup(service => service.GetModelsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(models);
        backend.Setup(service => service.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        backend.Setup(service => service.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["ae.safetensors"]);
        backend.Setup(service => service.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["qwen_3_4b.safetensors"]);
        backend.Setup(service => service.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedModel);
        backend.Setup(service => service.SaveSettingsAsync(It.IsAny<PromptSettings>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        return backend;
    }

    private static IModelViewModel CreateModel(string key, ModelType? detectedModelType = null)
    {
        var model = new Mock<IModelViewModel>();
        model.SetupProperty(value => value.Key, key);
        model.SetupProperty(value => value.DisplayName, key);
        model.SetupProperty(value => value.DetectedModelType, detectedModelType);
        return model.Object;
    }

    private static IMainThreadService CreateMainThreadService()
    {
        var mainThreadService = new Mock<IMainThreadService>();
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Callback<Action>(action => action())
            .Returns(Task.CompletedTask);
        mainThreadService
            .Setup(service => service.InvokeOnMainThreadAsync(It.IsAny<Func<Task>>()))
            .Returns<Func<Task>>(action => action());
        return mainThreadService.Object;
    }

    private static IUpscalerViewModel CreateUpscaler(string name)
    {
        var upscaler = new Mock<IUpscalerViewModel>();
        upscaler.SetupGet(value => value.Name).Returns(name);
        return upscaler.Object;
    }
}

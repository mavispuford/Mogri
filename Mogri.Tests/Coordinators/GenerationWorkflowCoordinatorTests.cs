using Microsoft.Maui.ApplicationModel;
using Moq;
using Mogri.Coordinators;
using Mogri.Enums;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.Tests.TestSupport;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class GenerationWorkflowCoordinatorTests
{
    [Fact]
    public async Task InitializeBackendAsync_WhenUnconfiguredAndBackendChanged_ResetsBackendAndClearsModel()
    {
        // Arrange
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        var connectionSettings = CreateConnectionSettings(Constants.BackendNames.ComfyCloud, isConfigured: false);
        var coordinator = CreateCoordinator(
            imageGenerationCoordinator: imageGenerationCoordinator,
            connectionSettingsService: connectionSettings);
        var settings = new PromptSettings
        {
            Model = CreateModel("old-model.safetensors", "Old Model")
        };

        // Act
        var result = await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.SdForgeNeo
        });

        // Assert
        Assert.Equal(BackendInitializationStatus.Unconfigured, result.Status);
        Assert.Equal(Constants.BackendNames.ComfyCloud, result.ActiveBackendName);
        Assert.False(result.IsConnectionConfigured);
        Assert.True(result.BackendChanged);
        Assert.Equal(BackendCapabilities.None, result.Capabilities);
        Assert.Null(settings.Model);
        imageGenerationCoordinator.Verify(c => c.ResetActiveBackend(), Times.Once);
        imageGenerationCoordinator.Verify(c => c.InitializeAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InitializeBackendAsync_WhenAlreadyInitializedAndUnchanged_ReturnsWithoutReinitializing()
    {
        // Arrange
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.Full);
        var coordinator = CreateCoordinator(imageGenerationCoordinator: imageGenerationCoordinator);
        var settings = new PromptSettings
        {
            Model = CreateModel("kept.safetensors", "Kept")
        };

        // Act
        var result = await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.SdForgeNeo,
            ForceReinitialize = false
        });

        // Assert
        Assert.Equal(BackendInitializationStatus.AlreadyInitialized, result.Status);
        Assert.True(result.IsConnectionConfigured);
        Assert.False(result.BackendChanged);
        Assert.Equal(BackendCapabilities.Full, result.Capabilities);
        Assert.Equal("kept.safetensors", settings.Model?.Key);
        imageGenerationCoordinator.Verify(c => c.InitializeAsync(It.IsAny<CancellationToken>()), Times.Never);
    }

    [Fact]
    public async Task InitializeBackendAsync_FreshInitWithSavedCheckpoint_AppliesCheckpointSettingsAndResolvesResources()
    {
        // Arrange
        var selectedModel = CreateModel("krea2_turbo.safetensors", "Krea2 Turbo");
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(false);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Callback(() => imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true))
            .Returns(Task.CompletedTask);
        imageGenerationCoordinator.SetupGet(c => c.Capabilities).Returns(BackendCapabilities.Full);
        imageGenerationCoordinator.Setup(c => c.GetCurrentModelTypeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ModelType.Krea2Turbo);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedModel);
        imageGenerationCoordinator.Setup(c => c.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { { "euler", "Euler" }, { "dpmpp_2m", "DPM++ 2M" } });
        imageGenerationCoordinator.Setup(c => c.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["simple", "beta"]);
        imageGenerationCoordinator.Setup(c => c.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["ae.safetensors", "Qwen2D_VAE.safetensors"]);
        imageGenerationCoordinator.Setup(c => c.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["clip_l.safetensors", "Qwen3-VL-4B.safetensors"]);

        var checkpointSettingsService = new Mock<ICheckpointSettingsService>();
        checkpointSettingsService
            .Setup(s => s.Load("krea2_turbo.safetensors"))
            .Returns(new CheckpointSettings
            {
                Steps = 12,
                GuidanceScale = 2.0,
                Width = 1024,
                Height = 768,
                Sampler = "dpmpp_2m",
                Scheduler = "beta",
                Vae = "Qwen2D_VAE.safetensors",
                TextEncoder = "clip_l.safetensors"
            });

        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var coordinator = CreateCoordinator(
            imageGenerationCoordinator: imageGenerationCoordinator,
            checkpointSettingsService: checkpointSettingsService,
            loadingCoordinator: loadingCoordinator);
        var settings = new PromptSettings();

        // Act
        var result = await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.SdForgeNeo
        });

        // Assert
        Assert.Equal(BackendInitializationStatus.FreshlyInitialized, result.Status);
        Assert.Equal(12, settings.Steps);
        Assert.Equal(2.0, settings.GuidanceScale);
        Assert.Equal(1024, settings.Width);
        Assert.Equal(768, settings.Height);
        Assert.Equal("dpmpp_2m", settings.Sampler);
        Assert.Equal("beta", settings.Scheduler);
        Assert.Equal("Qwen2D_VAE.safetensors", settings.Vae);
        // Non-Krea encoder should fall back to profile's Krea text encoder
        Assert.Equal("Qwen3-VL-4B.safetensors", settings.TextEncoder);
        loadingCoordinator.Verify(c => c.ShowAsync("Connecting..."), Times.Once);
        loadingCoordinator.Verify(c => c.HideAsync(), Times.Once);
    }

    [Fact]
    public async Task InitializeBackendAsync_FreshInitWithoutSavedCheckpoint_AppliesProfileDefaults()
    {
        // Arrange
        var expectedProfile = GenerationProfile.GetDefault(ModelType.SD15);
        var selectedModel = CreateModel("v1-5.safetensors", "SD 1.5");
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(false);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Callback(() => imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true))
            .Returns(Task.CompletedTask);
        imageGenerationCoordinator.Setup(c => c.GetCurrentModelTypeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ModelType.SD15);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedModel);
        imageGenerationCoordinator.Setup(c => c.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { { "custom_sampler", "Custom" } });
        imageGenerationCoordinator.Setup(c => c.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["karras"]);
        imageGenerationCoordinator.Setup(c => c.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);
        imageGenerationCoordinator.Setup(c => c.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([]);

        var coordinator = CreateCoordinator(imageGenerationCoordinator: imageGenerationCoordinator);
        var settings = new PromptSettings();

        // Act
        var result = await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.SdForgeNeo
        });

        // Assert
        Assert.Equal(BackendInitializationStatus.FreshlyInitialized, result.Status);
        Assert.Equal(expectedProfile.DefaultSteps, settings.Steps);
        Assert.Equal(expectedProfile.DefaultCfg, settings.GuidanceScale);
        Assert.Equal(expectedProfile.DefaultWidth, settings.Width);
        Assert.Equal(expectedProfile.DefaultHeight, settings.Height);
        Assert.Equal("custom_sampler", settings.Sampler);
        Assert.Equal("karras", settings.Scheduler);
    }

    [Fact]
    public async Task InitializeBackendAsync_WhenInitializeThrows_HidesLoadingAndRethrows()
    {
        // Arrange
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .ThrowsAsync(new InvalidOperationException("connection failed"));
        var loadingCoordinator = new Mock<ILoadingCoordinator>();
        var coordinator = CreateCoordinator(
            imageGenerationCoordinator: imageGenerationCoordinator,
            loadingCoordinator: loadingCoordinator);

        // Act & Assert
        await Assert.ThrowsAsync<InvalidOperationException>(() => coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = new PromptSettings(),
            PreviousBackendName = Constants.BackendNames.SdForgeNeo
        }));
        loadingCoordinator.Verify(c => c.ShowAsync("Connecting..."), Times.Once);
        loadingCoordinator.Verify(c => c.HideAsync(), Times.Once);
    }

    [Fact]
    public async Task EnsureNotificationPermissionAsync_WhenNotRequired_DoesNotCheckOrRequest()
    {
        // Arrange
        var permissions = new Mock<IPermissionsService>();
        permissions.SetupGet(p => p.RequiresNotificationPermission).Returns(false);
        var coordinator = CreateCoordinator(permissionsService: permissions);

        // Act
        await coordinator.EnsureNotificationPermissionAsync();

        // Assert
        permissions.Verify(p => p.CheckPostNotificationsStatusAsync(), Times.Never);
        permissions.Verify(p => p.RequestPostNotificationsAsync(), Times.Never);
    }

    [Fact]
    public async Task EnsureNotificationPermissionAsync_WhenGranted_RemovesDeniedPreferenceAndRunsOnce()
    {
        // Arrange
        var permissions = new Mock<IPermissionsService>();
        permissions.SetupGet(p => p.RequiresNotificationPermission).Returns(true);
        permissions.Setup(p => p.CheckPostNotificationsStatusAsync()).ReturnsAsync(PermissionStatus.Granted);
        var preferences = new InMemoryPreferences();
        preferences.Set(Constants.PreferenceKeys.NotificationPermissionDenied, true);
        var coordinator = CreateCoordinator(permissionsService: permissions, preferences: preferences);

        // Act
        await coordinator.EnsureNotificationPermissionAsync();
        await coordinator.EnsureNotificationPermissionAsync();

        // Assert
        Assert.False(preferences.ContainsKey(Constants.PreferenceKeys.NotificationPermissionDenied));
        permissions.Verify(p => p.CheckPostNotificationsStatusAsync(), Times.Once);
        permissions.Verify(p => p.RequestPostNotificationsAsync(), Times.Never);
    }

    [Fact]
    public async Task EnsureNotificationPermissionAsync_WhenPreviouslyDenied_ShowsToastWithoutReprompting()
    {
        // Arrange
        var permissions = new Mock<IPermissionsService>();
        permissions.SetupGet(p => p.RequiresNotificationPermission).Returns(true);
        permissions.Setup(p => p.CheckPostNotificationsStatusAsync()).ReturnsAsync(PermissionStatus.Denied);
        var preferences = new InMemoryPreferences();
        preferences.Set(Constants.PreferenceKeys.NotificationPermissionDenied, true);
        var toastService = new Mock<IToastService>();
        var coordinator = CreateCoordinator(
            permissionsService: permissions,
            preferences: preferences,
            toastService: toastService);

        // Act
        await coordinator.EnsureNotificationPermissionAsync();

        // Assert
        toastService.Verify(t => t.ShowAsync("Enable notifications for background progress updates"), Times.Once);
        permissions.Verify(p => p.RequestPostNotificationsAsync(), Times.Never);
    }

    [Fact]
    public async Task EnsureNotificationPermissionAsync_WhenRequestDenied_SetsPreferenceAndDisplaysAlert()
    {
        // Arrange
        var permissions = new Mock<IPermissionsService>();
        permissions.SetupGet(p => p.RequiresNotificationPermission).Returns(true);
        permissions.Setup(p => p.CheckPostNotificationsStatusAsync()).ReturnsAsync(PermissionStatus.Unknown);
        permissions.Setup(p => p.RequestPostNotificationsAsync()).ReturnsAsync(PermissionStatus.Denied);
        var preferences = new InMemoryPreferences();
        var popupService = new Mock<IPopupService>();
        var coordinator = CreateCoordinator(
            permissionsService: permissions,
            preferences: preferences,
            popupService: popupService);

        // Act
        await coordinator.EnsureNotificationPermissionAsync();

        // Assert
        Assert.True(preferences.Get(Constants.PreferenceKeys.NotificationPermissionDenied, false));
        popupService.Verify(p => p.DisplayAlertAsync(
            "Notification Permission Denied",
            "Background generation notifications will not appear.",
            "OK"), Times.Once);
    }

    [Fact]
    public async Task PrepareGenerationRequestAsync_ClonesSettingsAppliesDefaultPromptSavesCheckpointAndResizesImages()
    {
        // Arrange
        var imageService = new Mock<IImageService>();
        imageService
            .Setup(s => s.GetStreamFromContentTypeStringAsync(It.IsAny<string>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3]));
        imageService
            .Setup(s => s.GetResizedImageStreamBytes(It.IsAny<Stream>(), 512, 512, false, true, false))
            .Returns((new byte[] { 10, 20 }, 512, 512));
        imageService
            .Setup(s => s.GetResizedImageStreamBytes(It.IsAny<Stream>(), 512, 512, true, true, false))
            .Returns((new byte[] { 30, 40 }, 512, 512));

        var checkpointSettingsService = new Mock<ICheckpointSettingsService>();
        var coordinator = CreateCoordinator(
            imageService: imageService,
            checkpointSettingsService: checkpointSettingsService);

        var settings = new PromptSettings
        {
            Model = CreateModel("sdxl.safetensors", "SDXL"),
            Prompt = string.Empty,
            InitImage = "data:image/png;base64,AQID",
            Mask = "data:image/png;base64,BAUG",
            FitClientSide = true,
            Width = 512,
            Height = 512
        };

        // Act
        var prepared = await coordinator.PrepareGenerationRequestAsync(new GenerationPreparationRequest
        {
            Settings = settings,
            DefaultPrompt = "Default: tree/hill?",
            HasInitImage = true,
            InitImageNeedsResize = true
        });

        // Assert
        Assert.NotSame(settings, prepared.TaskRequest.Settings);
        Assert.Equal("Default: tree/hill?", prepared.TaskRequest.Settings.Prompt);
        Assert.Equal("default_treehill", prepared.TaskRequest.SanitizedPrompt);
        Assert.False(prepared.InitImageNeedsResize);
        Assert.Equal("data:image/png;base64,ChQ=", prepared.ResizedInitImage);
        Assert.Equal("data:image/png;base64,Hig=", prepared.ResizedMaskImage);
        Assert.Equal(prepared.ResizedInitImage, prepared.TaskRequest.Settings.InitImage);
        Assert.Equal(prepared.ResizedMaskImage, prepared.TaskRequest.Settings.Mask);
        checkpointSettingsService.Verify(s => s.Save("sdxl.safetensors", It.IsAny<CheckpointSettings>()), Times.Once);
    }

    [Fact]
    public async Task PrepareGenerationRequestAsync_WhenResizeCached_ReusesCachedStringsWithoutResizing()
    {
        // Arrange
        var imageService = new Mock<IImageService>();
        var coordinator = CreateCoordinator(imageService: imageService);
        var settings = new PromptSettings
        {
            Prompt = "test",
            InitImage = "original-init",
            Mask = "original-mask",
            FitClientSide = true
        };

        // Act
        var prepared = await coordinator.PrepareGenerationRequestAsync(new GenerationPreparationRequest
        {
            Settings = settings,
            DefaultPrompt = "fallback",
            HasInitImage = true,
            InitImageNeedsResize = false,
            CachedResizedInitImage = "cached-init",
            CachedResizedMaskImage = "cached-mask"
        });

        // Assert
        Assert.Equal("cached-init", prepared.TaskRequest.Settings.InitImage);
        Assert.Equal("cached-mask", prepared.TaskRequest.Settings.Mask);
        Assert.False(prepared.InitImageNeedsResize);
        imageService.Verify(s => s.GetResizedImageStreamBytes(It.IsAny<Stream>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<bool>()), Times.Never);
    }

    [Fact]
    public async Task ValidateSettingsResourcesAsync_ReportsMissingModelAndLoras()
    {
        // Arrange
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.Setup(c => c.GetModelsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([CreateModel("available.safetensors", "Available")]);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(CreateModel("available.safetensors", "Available"));
        imageGenerationCoordinator.Setup(c => c.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new LoraViewModel { Name = "existing-lora" }]);

        var coordinator = CreateCoordinator(imageGenerationCoordinator: imageGenerationCoordinator);
        var settings = new PromptSettings
        {
            Model = CreateModel("missing.safetensors", "Missing Model"),
            Loras = [new LoraViewModel { Name = "existing-lora" }, new LoraViewModel { Name = "missing-lora" }]
        };

        // Act
        var missing = await coordinator.ValidateSettingsResourcesAsync(settings);

        // Assert
        Assert.Equal(["Model: Missing Model", "LoRA: missing-lora"], missing);
    }

    [Fact]
    public async Task ValidateSettingsResourcesAsync_WhenAllResourcesExist_ReturnsEmpty()
    {
        // Arrange
        var model = CreateModel("available.safetensors", "Available");
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true);
        imageGenerationCoordinator.Setup(c => c.GetModelsAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([model]);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(model);
        imageGenerationCoordinator.Setup(c => c.GetLorasAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync([new LoraViewModel { Name = "existing-lora" }]);

        var coordinator = CreateCoordinator(imageGenerationCoordinator: imageGenerationCoordinator);
        var settings = new PromptSettings
        {
            Model = model,
            Loras = [new LoraViewModel { Name = "existing-lora" }]
        };

        // Act
        var missing = await coordinator.ValidateSettingsResourcesAsync(settings);

        // Assert
        Assert.Empty(missing);
    }

    [Fact]
    public async Task InitializeBackendAsync_WithDetectedKrea2AndStaleNonOverrideCheckpoint_HealsToKrea2Defaults()
    {
        // Arrange
        var selectedModel = CreateModel("finepornV6TurboNSFW_v10.safetensors", "finepornV6TurboNSFW_v10.safetensors");
        selectedModel.DetectedModelType = ModelType.Krea2Turbo;
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(false);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Callback(() => imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true))
            .Returns(Task.CompletedTask);
        imageGenerationCoordinator.Setup(c => c.GetCurrentModelTypeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ModelType.SDXL);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedModel);
        imageGenerationCoordinator.Setup(c => c.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { { "euler", "Euler" } });
        imageGenerationCoordinator.Setup(c => c.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["simple"]);
        imageGenerationCoordinator.Setup(c => c.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["qwen_image_vae.safetensors"]);
        imageGenerationCoordinator.Setup(c => c.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["Qwen3-VL-4B.safetensors"]);

        var checkpointSettingsService = new Mock<ICheckpointSettingsService>();
        checkpointSettingsService
            .Setup(s => s.Load(selectedModel.Key))
            .Returns(new CheckpointSettings
            {
                ModelType = ModelType.SDXL,
                IsModelTypeUserOverride = false,
                Steps = 30,
                GuidanceScale = 7.0
            });

        var coordinator = CreateCoordinator(
            imageGenerationCoordinator: imageGenerationCoordinator,
            checkpointSettingsService: checkpointSettingsService);
        var settings = new PromptSettings();

        // Act
        await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.ComfyUi
        });

        // Assert
        var kreaProfile = GenerationProfile.GetDefault(ModelType.Krea2Turbo);
        Assert.Equal(ModelType.Krea2Turbo, settings.ModelType);
        Assert.False(settings.IsModelTypeUserOverride);
        Assert.Equal(kreaProfile.DefaultSteps, settings.Steps);
        Assert.Equal("qwen_image_vae.safetensors", settings.Vae);
        Assert.Equal("Qwen3-VL-4B.safetensors", settings.TextEncoder);
    }

    [Fact]
    public async Task InitializeBackendAsync_WithUserOverrideCheckpoint_PreservesUserOverride()
    {
        // Arrange
        var selectedModel = CreateModel("finepornV6TurboNSFW_v10.safetensors", "finepornV6TurboNSFW_v10.safetensors");
        selectedModel.DetectedModelType = ModelType.Krea2Turbo;
        var imageGenerationCoordinator = new Mock<IImageGenerationCoordinator>();
        imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(false);
        imageGenerationCoordinator
            .Setup(c => c.InitializeAsync(It.IsAny<CancellationToken>()))
            .Callback(() => imageGenerationCoordinator.SetupGet(c => c.Initialized).Returns(true))
            .Returns(Task.CompletedTask);
        imageGenerationCoordinator.Setup(c => c.GetCurrentModelTypeAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(ModelType.Krea2Turbo);
        imageGenerationCoordinator.Setup(c => c.GetSelectedModelAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(selectedModel);
        imageGenerationCoordinator.Setup(c => c.GetSamplersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(new Dictionary<string, string> { { "euler", "Euler" } });
        imageGenerationCoordinator.Setup(c => c.GetSchedulersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["simple"]);
        imageGenerationCoordinator.Setup(c => c.GetVaesAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["qwen_image_vae.safetensors"]);
        imageGenerationCoordinator.Setup(c => c.GetTextEncodersAsync(It.IsAny<CancellationToken>()))
            .ReturnsAsync(["Qwen3-VL-4B.safetensors"]);

        var checkpointSettingsService = new Mock<ICheckpointSettingsService>();
        checkpointSettingsService
            .Setup(s => s.Load(selectedModel.Key))
            .Returns(new CheckpointSettings
            {
                ModelType = ModelType.Krea2Raw,
                IsModelTypeUserOverride = true,
                Steps = 48,
                GuidanceScale = 4.0
            });

        var coordinator = CreateCoordinator(
            imageGenerationCoordinator: imageGenerationCoordinator,
            checkpointSettingsService: checkpointSettingsService);
        var settings = new PromptSettings();

        // Act
        await coordinator.InitializeBackendAsync(new BackendInitializationRequest
        {
            Settings = settings,
            PreviousBackendName = Constants.BackendNames.ComfyUi
        });

        // Assert
        Assert.Equal(ModelType.Krea2Raw, settings.ModelType);
        Assert.True(settings.IsModelTypeUserOverride);
        Assert.Equal(48, settings.Steps);
    }

    private static GenerationWorkflowCoordinator CreateCoordinator(
        Mock<IImageGenerationCoordinator>? imageGenerationCoordinator = null,
        Mock<IBackendConnectionSettingsService>? connectionSettingsService = null,
        Mock<ICheckpointSettingsService>? checkpointSettingsService = null,
        Mock<IImageService>? imageService = null,
        Mock<ILoadingCoordinator>? loadingCoordinator = null,
        Mock<IPermissionsService>? permissionsService = null,
        InMemoryPreferences? preferences = null,
        Mock<IToastService>? toastService = null,
        Mock<IPopupService>? popupService = null)
    {
        return new GenerationWorkflowCoordinator(
            (imageGenerationCoordinator ?? new Mock<IImageGenerationCoordinator>()).Object,
            (connectionSettingsService ?? CreateConnectionSettings(Constants.BackendNames.SdForgeNeo, isConfigured: true)).Object,
            (checkpointSettingsService ?? new Mock<ICheckpointSettingsService>()).Object,
            (imageService ?? new Mock<IImageService>()).Object,
            (loadingCoordinator ?? new Mock<ILoadingCoordinator>()).Object,
            (permissionsService ?? new Mock<IPermissionsService>()).Object,
            preferences ?? new InMemoryPreferences(),
            (toastService ?? new Mock<IToastService>()).Object,
            (popupService ?? new Mock<IPopupService>()).Object);
    }

    private static Mock<IBackendConnectionSettingsService> CreateConnectionSettings(string backendName, bool isConfigured)
    {
        var mock = new Mock<IBackendConnectionSettingsService>();
        mock.Setup(s => s.GetSelectedBackend(Constants.BackendNames.SdForgeNeo)).Returns(backendName);
        mock.Setup(s => s.HasConfiguredConnectionAsync(backendName, It.IsAny<CancellationToken>())).ReturnsAsync(isConfigured);
        return mock;
    }

    private static IModelViewModel CreateModel(string key, string displayName)
    {
        var model = new Mock<IModelViewModel>();
        model.SetupProperty(m => m.Key, key);
        model.SetupProperty(m => m.DisplayName, displayName);
        model.SetupProperty(m => m.DetectedModelType, null);
        return model.Object;
    }
}

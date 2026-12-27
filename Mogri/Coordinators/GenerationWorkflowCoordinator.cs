using System.Diagnostics;
using Microsoft.Maui.ApplicationModel;
using Microsoft.Maui.Storage;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Coordinators;

/// <summary>
/// Coordinates backend initialization, resource resolution, notification permission checks,
/// resource validation, and generation request preparation.
/// </summary>
public class GenerationWorkflowCoordinator : IGenerationWorkflowCoordinator
{
    private readonly IImageGenerationCoordinator _imageGenerationCoordinator;
    private readonly IBackendConnectionSettingsService _connectionSettingsService;
    private readonly ICheckpointSettingsService _checkpointSettingsService;
    private readonly IImageService _imageService;
    private readonly ILoadingCoordinator _loadingCoordinator;
    private readonly IPermissionsService _permissionsService;
    private readonly IPreferences _preferences;
    private readonly IToastService _toastService;
    private readonly IPopupService _popupService;

    private int _notificationPermissionRequested;

    public bool IsBackendInitialized => _imageGenerationCoordinator.Initialized;

    public BackendCapabilities Capabilities => _imageGenerationCoordinator.Capabilities;

    public GenerationWorkflowCoordinator(
        IImageGenerationCoordinator imageGenerationCoordinator,
        IBackendConnectionSettingsService connectionSettingsService,
        ICheckpointSettingsService checkpointSettingsService,
        IImageService imageService,
        ILoadingCoordinator loadingCoordinator,
        IPermissionsService permissionsService,
        IPreferences preferences,
        IToastService toastService,
        IPopupService popupService)
    {
        _imageGenerationCoordinator = imageGenerationCoordinator ?? throw new ArgumentNullException(nameof(imageGenerationCoordinator));
        _connectionSettingsService = connectionSettingsService ?? throw new ArgumentNullException(nameof(connectionSettingsService));
        _checkpointSettingsService = checkpointSettingsService ?? throw new ArgumentNullException(nameof(checkpointSettingsService));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _loadingCoordinator = loadingCoordinator ?? throw new ArgumentNullException(nameof(loadingCoordinator));
        _permissionsService = permissionsService ?? throw new ArgumentNullException(nameof(permissionsService));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
    }

    public string GetSelectedBackendName()
    {
        var selectedBackend = _connectionSettingsService.GetSelectedBackend(Constants.BackendNames.SdForgeNeo);
        return string.IsNullOrWhiteSpace(selectedBackend)
            ? Constants.BackendNames.SdForgeNeo
            : selectedBackend;
    }

    public Task<bool> CheckServerAsync(CancellationToken cancellationToken = default)
    {
        return _imageGenerationCoordinator.CheckServerAsync(cancellationToken);
    }

    public async Task<BackendInitializationResult> InitializeBackendAsync(
        BackendInitializationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Settings);

        var selectedBackend = GetSelectedBackendName();
        var backendChanged = !string.Equals(request.PreviousBackendName, selectedBackend, StringComparison.Ordinal);

        var isConfigured = await _connectionSettingsService.HasConfiguredConnectionAsync(selectedBackend, cancellationToken);
        if (!isConfigured)
        {
            _imageGenerationCoordinator.ResetActiveBackend();
            if (backendChanged)
            {
                request.Settings.Model = null;
            }

            return new BackendInitializationResult
            {
                Status = BackendInitializationStatus.Unconfigured,
                ActiveBackendName = selectedBackend,
                IsConnectionConfigured = false,
                BackendChanged = backendChanged,
                Capabilities = BackendCapabilities.None
            };
        }

        if (_imageGenerationCoordinator.Initialized && !request.ForceReinitialize && !backendChanged)
        {
            return new BackendInitializationResult
            {
                Status = BackendInitializationStatus.AlreadyInitialized,
                ActiveBackendName = selectedBackend,
                IsConnectionConfigured = true,
                BackendChanged = false,
                Capabilities = _imageGenerationCoordinator.Capabilities
            };
        }

        if (backendChanged)
        {
            request.Settings.Model = null;
        }

        await _loadingCoordinator.ShowAsync("Connecting...");
        try
        {
            await _imageGenerationCoordinator.InitializeAsync(cancellationToken);

            if (!_imageGenerationCoordinator.Initialized)
            {
                return new BackendInitializationResult
                {
                    Status = BackendInitializationStatus.Failed,
                    ActiveBackendName = selectedBackend,
                    IsConnectionConfigured = true,
                    BackendChanged = backendChanged,
                    Capabilities = BackendCapabilities.None
                };
            }

            await applyBackendDefaultsAndResourcesAsync(request.Settings, cancellationToken);

            return new BackendInitializationResult
            {
                Status = BackendInitializationStatus.FreshlyInitialized,
                ActiveBackendName = selectedBackend,
                IsConnectionConfigured = true,
                BackendChanged = backendChanged,
                Capabilities = _imageGenerationCoordinator.Capabilities
            };
        }
        finally
        {
            await _loadingCoordinator.HideAsync();
        }
    }

    public async Task EnsureNotificationPermissionAsync()
    {
        if (!_permissionsService.RequiresNotificationPermission)
        {
            return;
        }

        if (Interlocked.Exchange(ref _notificationPermissionRequested, 1) != 0)
        {
            return;
        }

        try
        {
            var status = await _permissionsService.CheckPostNotificationsStatusAsync();
            if (status == PermissionStatus.Granted)
            {
                _preferences.Remove(Constants.PreferenceKeys.NotificationPermissionDenied);
                return;
            }

            var hasPreviouslyDenied = _preferences.Get(Constants.PreferenceKeys.NotificationPermissionDenied, false);
            if (hasPreviouslyDenied)
            {
                await _toastService.ShowAsync("Enable notifications for background progress updates");
                return;
            }

            status = await _permissionsService.RequestPostNotificationsAsync();
            if (status != PermissionStatus.Granted)
            {
                _preferences.Set(Constants.PreferenceKeys.NotificationPermissionDenied, true);
                await _popupService.DisplayAlertAsync(
                    "Notification Permission Denied",
                    "Background generation notifications will not appear.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error requesting notification permission: {ex}");
        }
    }

    public async Task<GenerationPreparationResult> PrepareGenerationRequestAsync(
        GenerationPreparationRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(request.Settings);

        var settings = request.Settings.Clone()
            ?? throw new InvalidOperationException("Unable to clone prompt settings for generation.");

        var expectedImageCount = settings.GetExpectedImageCount(_imageGenerationCoordinator.Capabilities);
        var resizedInitImage = request.CachedResizedInitImage;
        var resizedMaskImage = request.CachedResizedMaskImage;
        var initImageNeedsResize = request.InitImageNeedsResize;

        if (request.HasInitImage && settings.FitClientSide)
        {
            if (initImageNeedsResize)
            {
                var initImageResult = await getResizedImageStringFromSettingsAsync(
                    settings,
                    settings.InitImage ?? string.Empty,
                    forceExactSize: false,
                    filterImage: true,
                    cancellationToken);

                if (!string.IsNullOrEmpty(initImageResult.ImageString))
                {
                    settings.InitImage = initImageResult.ImageString;
                    resizedInitImage = initImageResult.ImageString;
                    initImageNeedsResize = false;
                }

                if (!string.IsNullOrEmpty(settings.Mask))
                {
                    var maskImageResult = await getResizedImageStringFromWidthAndHeightAsync(
                        initImageResult.ActualWidth,
                        initImageResult.ActualHeight,
                        settings.Mask,
                        forceExactSize: true,
                        filterImage: true,
                        cancellationToken);

                    if (!string.IsNullOrEmpty(maskImageResult.ImageString))
                    {
                        settings.Mask = maskImageResult.ImageString;
                        resizedMaskImage = maskImageResult.ImageString;
                    }
                }
            }
            else
            {
                settings.InitImage = resizedInitImage;
                settings.Mask = resizedMaskImage;
            }
        }

        settings.Prompt = string.IsNullOrEmpty(settings.Prompt) ? request.DefaultPrompt : settings.Prompt;

        var taskRequest = new GenerationTaskRequest
        {
            Settings = settings,
            TotalExpectedImages = expectedImageCount,
            SanitizedPrompt = FileNameHelper.SanitizePrompt(settings.Prompt)
        };

        SaveCheckpointSettings(request.Settings);

        return new GenerationPreparationResult
        {
            TaskRequest = taskRequest,
            ResizedInitImage = resizedInitImage,
            ResizedMaskImage = resizedMaskImage,
            InitImageNeedsResize = initImageNeedsResize
        };
    }

    public async Task<IReadOnlyList<string>> ValidateSettingsResourcesAsync(
        PromptSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        try
        {
            // Only validate if we are connected, otherwise getting models/loras might fail or try to init unnecessarily
            if (!_imageGenerationCoordinator.Initialized && !await _imageGenerationCoordinator.CheckServerAsync(cancellationToken))
            {
                return [];
            }

            var missingResources = new List<string>();

            if (settings.Model != null)
            {
                var models = await _imageGenerationCoordinator.GetModelsAsync(cancellationToken);
                var currentModel = await _imageGenerationCoordinator.GetSelectedModelAsync(cancellationToken);
                var modelIsAvailable = models?.Any(model => ModelIdentityHelper.AreEquivalent(
                    model.DisplayName,
                    model.Key,
                    settings.Model.DisplayName,
                    settings.Model.Key)) == true;
                var modelIsActive = currentModel != null && ModelIdentityHelper.AreEquivalent(
                    currentModel.DisplayName,
                    currentModel.Key,
                    settings.Model.DisplayName,
                    settings.Model.Key);

                if (models != null && !modelIsAvailable && !modelIsActive)
                {
                    missingResources.Add($"Model: {settings.Model.DisplayName}");
                }
            }

            if (settings.Loras != null && settings.Loras.Any())
            {
                var loras = await _imageGenerationCoordinator.GetLorasAsync(cancellationToken);
                if (loras != null)
                {
                    foreach (var lora in settings.Loras)
                    {
                        if (!loras.Any(l => l.Name == lora.Name))
                        {
                            missingResources.Add($"LoRA: {lora.Name}");
                        }
                    }
                }
            }

            return missingResources;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error validating resources: {ex}");
            return [];
        }
    }

    public void SaveCheckpointSettings(PromptSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (settings.Model != null && !string.IsNullOrEmpty(settings.Model.Key))
        {
            var checkpointSettings = CheckpointSettings.FromPromptSettings(settings);
            _checkpointSettingsService.Save(settings.Model.Key, checkpointSettings);
        }
    }

    private async Task applyBackendDefaultsAndResourcesAsync(PromptSettings settings, CancellationToken cancellationToken)
    {
        var currentModelType = await _imageGenerationCoordinator.GetCurrentModelTypeAsync(cancellationToken);
        var selectedModel = await _imageGenerationCoordinator.GetSelectedModelAsync(cancellationToken);
        settings.Model = selectedModel;

        if (selectedModel != null && selectedModel.DetectedModelType == null)
        {
            var detected = await _imageGenerationCoordinator.DetectModelTypeAsync(selectedModel, cancellationToken);
            if (detected.HasValue)
            {
                selectedModel.DetectedModelType = detected.Value;
            }
        }

        ModelType? detectedModelType = selectedModel?.DetectedModelType
            ?? (selectedModel != null && ModelTypeHelper.TryInferFromModelIdentity(selectedModel.Key, selectedModel.DisplayName, out var inferred)
                ? inferred
                : null);

        CheckpointSettings? persistedSettings = null;
        if (selectedModel != null && !string.IsNullOrEmpty(selectedModel.Key))
        {
            persistedSettings = _checkpointSettingsService.Load(selectedModel.Key);
        }

        if (persistedSettings?.IsModelTypeUserOverride == true && persistedSettings.ModelType.HasValue)
        {
            persistedSettings.ApplyTo(settings);
            settings.ModelType = persistedSettings.ModelType.Value;
            settings.IsModelTypeUserOverride = true;
        }
        else if (detectedModelType.HasValue)
        {
            var detectedType = detectedModelType.Value;
            if (persistedSettings != null &&
                (!persistedSettings.ModelType.HasValue || persistedSettings.ModelType.Value == detectedType))
            {
                persistedSettings.ApplyTo(settings);
            }
            else
            {
                applyProfileDefaults(settings, GenerationProfile.GetDefault(detectedType));
            }

            settings.ModelType = detectedType;
            settings.IsModelTypeUserOverride = false;
        }
        else
        {
            settings.ModelType = currentModelType;
            settings.IsModelTypeUserOverride = false;

            if (persistedSettings != null)
            {
                persistedSettings.ApplyTo(settings);
            }
            else
            {
                applyProfileDefaults(settings, GenerationProfile.GetDefault(currentModelType));
            }
        }

        var profile = GenerationProfile.GetDefault(settings.ModelType);

        var samplers = await _imageGenerationCoordinator.GetSamplersAsync(cancellationToken);
        var currentSampler = settings.Sampler;

        if (samplers != null && samplers.Any())
        {
            if (!string.IsNullOrEmpty(currentSampler) && samplers.ContainsKey(currentSampler))
            {
                settings.Sampler = currentSampler;
            }
            else if (samplers.ContainsKey(profile.DefaultSampler))
            {
                settings.Sampler = profile.DefaultSampler;
            }
            else
            {
                settings.Sampler = samplers.FirstOrDefault().Key ?? "Euler";
            }
        }
        else
        {
            settings.Sampler = profile.DefaultSampler;
        }

        var schedulers = await _imageGenerationCoordinator.GetSchedulersAsync(cancellationToken);
        var currentScheduler = settings.Scheduler;

        if (schedulers != null && schedulers.Any())
        {
            if (!string.IsNullOrEmpty(currentScheduler) && schedulers.Contains(currentScheduler))
            {
                settings.Scheduler = currentScheduler;
            }
            else if (!string.IsNullOrEmpty(profile.DefaultScheduler) && schedulers.Contains(profile.DefaultScheduler))
            {
                settings.Scheduler = profile.DefaultScheduler;
            }
            else
            {
                settings.Scheduler = schedulers.FirstOrDefault();
            }
        }
        else
        {
            settings.Scheduler = profile.DefaultScheduler;
        }

        var vaes = await _imageGenerationCoordinator.GetVaesAsync(cancellationToken);
        var currentVae = settings.Vae;

        if (vaes != null && vaes.Any())
        {
            var currentVaeMatch = ModelResourceHelper.FindMatch(vaes, currentVae);
            if (currentVaeMatch != null)
            {
                settings.Vae = currentVaeMatch;
            }
            else if (!string.IsNullOrEmpty(profile.DefaultVae))
            {
                settings.Vae = ModelResourceHelper.FindMatch(vaes, profile.DefaultVae)
                    ?? vaes.FirstOrDefault();
            }
            else
            {
                settings.Vae = vaes.FirstOrDefault();
            }
        }

        var textEncoders = await _imageGenerationCoordinator.GetTextEncodersAsync(cancellationToken);
        var currentTextEncoder = settings.TextEncoder;

        if (textEncoders != null && textEncoders.Any())
        {
            var currentTextEncoderMatch = ModelResourceHelper.FindMatch(textEncoders, currentTextEncoder);
            var isKreaModel = settings.ModelType is ModelType.Krea2Turbo or ModelType.Krea2Raw;
            if (currentTextEncoderMatch != null &&
                (!isKreaModel || ModelResourceHelper.IsKreaTextEncoder(currentTextEncoderMatch)))
            {
                settings.TextEncoder = currentTextEncoderMatch;
            }
            else if (!string.IsNullOrEmpty(profile.DefaultTextEncoder))
            {
                settings.TextEncoder = ModelResourceHelper.FindMatch(textEncoders, profile.DefaultTextEncoder)
                    ?? textEncoders.FirstOrDefault();
            }
            else
            {
                settings.TextEncoder = textEncoders.FirstOrDefault();
            }
        }
    }

    private static void applyProfileDefaults(PromptSettings settings, GenerationProfile profile)
    {
        settings.Steps = profile.DefaultSteps;
        settings.GuidanceScale = profile.DefaultCfg;
        settings.DistilledCfgScale = profile.DefaultDistilledCfg;
        settings.Width = profile.DefaultWidth;
        settings.Height = profile.DefaultHeight;
        settings.Sampler = profile.DefaultSampler;
        settings.Scheduler = profile.DefaultScheduler;
        settings.Vae = profile.DefaultVae;
        settings.TextEncoder = profile.DefaultTextEncoder;
        settings.TextEncoderSecondary = profile.DefaultTextEncoderSecondary;
    }

    private Task<(string ImageString, int ActualWidth, int ActualHeight)> getResizedImageStringFromSettingsAsync(
        PromptSettings settings,
        string sourceImageString,
        bool forceExactSize,
        bool filterImage,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(sourceImageString) || !settings.FitClientSide)
        {
            return Task.FromResult((string.Empty, 0, 0));
        }

        return getResizedImageStringFromWidthAndHeightAsync(
            (int)settings.Width,
            (int)settings.Height,
            sourceImageString,
            forceExactSize,
            filterImage,
            cancellationToken);
    }

    private Task<(string ImageString, int ActualWidth, int ActualHeight)> getResizedImageStringFromWidthAndHeightAsync(
        int width,
        int height,
        string sourceImageString,
        bool forceExactSize,
        bool filterImage,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrEmpty(sourceImageString))
        {
            return Task.FromResult((string.Empty, 0, 0));
        }

        return Task.Run(async () =>
        {
            using var stream = await _imageService.GetStreamFromContentTypeStringAsync(sourceImageString, cancellationToken);
            var result = _imageService.GetResizedImageStreamBytes(stream, width, height, forceExactSize, filterImage);
            if (result.Bytes == null || result.Bytes.Length == 0)
            {
                return (string.Empty, 0, 0);
            }

            var imageString = Convert.ToBase64String(result.Bytes);
            return (string.Format(Constants.ImageDataFormat, "image/png", imageString), result.ActualWidth, result.ActualHeight);
        }, cancellationToken);
    }
}

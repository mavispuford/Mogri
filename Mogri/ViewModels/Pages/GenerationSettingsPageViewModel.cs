using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Maui.Storage;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.Messages;
using Mogri.Models;

namespace Mogri.ViewModels;

/// <summary>
/// Coordinates Essentials and collapsible Advanced generation settings, presets, and model-first defaults.
/// </summary>
public partial class GenerationSettingsPageViewModel : PageViewModel, IGenerationSettingsPageViewModel, IRecipient<ModelMetadataUpdatedMessage>
{
    private readonly IImageGenerationCoordinator _stableDiffusionService;
    private readonly IPopupService _popupService;
    private readonly IPresetService _presetService;
    private readonly ICheckpointSettingsService _checkpointSettingsService;
    private readonly IPreferences _preferences;
    private readonly IMainThreadService _mainThreadService;
    private CancellationTokenSource? _metadataRefreshCts;

    private PromptSettings _settings = new();
    private PromptSettings? _initialSettings;
    private ModelType _initialModelType;
    private bool _isModelTypeUserOverride;
    private bool _initialIsModelTypeUserOverride;
    private string? _initialVae;
    private string? _initialTextEncoder;
    private bool _isInitializing;
    private bool _isSyncingModelType;
    private bool _isSyncingBatch;
    private bool _isSaving;

    [ObservableProperty]
    public partial List<IModelViewModel> AvailableModelValues { get; set; } = new();

    [ObservableProperty]
    public partial List<string> AvailableSamplerValues { get; set; } = new();

    [ObservableProperty]
    public partial List<string> AvailableUpscaleLevelValues { get; set; } = new();

    [ObservableProperty]
    public partial List<string> AvailableUpscalerValues { get; set; } = new();

    [ObservableProperty]
    public partial double ImagesCount { get; set; } = 1;

    [ObservableProperty]
    public partial string ImagesSummaryText { get; set; } = "1";

    [ObservableProperty]
    public partial string AdvancedBatchSummary { get; set; } = "Total: 1 image";

    [ObservableProperty]
    public partial bool IsImagesControlVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsBatchCountVisible { get; set; } = true;

    [ObservableProperty]
    public partial bool IsBatchSizeVisible { get; set; } = true;

    [ObservableProperty]
    public partial string? BatchCount { get; set; }

    [ObservableProperty]
    public partial string? BatchSize { get; set; }

    [ObservableProperty]
    public partial double BatchCountSliderValue { get; set; } = 1;

    [ObservableProperty]
    public partial double BatchSizeSliderValue { get; set; } = 1;

    [ObservableProperty]
    public partial string? Steps { get; set; }

    [ObservableProperty]
    public partial string? StepsPlaceholder { get; set; }

    [ObservableProperty]
    public partial string? CfgScale { get; set; }

    [ObservableProperty]
    public partial string? CfgScalePlaceholder { get; set; }

    [ObservableProperty]
    public partial string? DistilledCfgScale { get; set; }

    [ObservableProperty]
    public partial string? DistilledCfgScalePlaceholder { get; set; }

    [ObservableProperty]
    public partial string DistilledCfgScaleLabel { get; set; } = "Distilled CFG:";

    [ObservableProperty]
    public partial bool IsDistilledCfgScaleVisible { get; set; }

    [ObservableProperty]
    public partial bool IsVaeVisible { get; set; }

    [ObservableProperty]
    public partial bool IsTextEncoderVisible { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedModelDisplayText))]
    [NotifyPropertyChangedFor(nameof(SelectedModelFolderText))]
    [NotifyPropertyChangedFor(nameof(HasSelectedModelFolder))]
    [NotifyPropertyChangedFor(nameof(HasSelectedModel))]
    public partial IModelViewModel? Model { get; set; }

    public string SelectedModelDisplayText
    {
        get
        {
            if (Model == null)
            {
                return "Select a model";
            }

            var title = SearchableOptionHelper.SplitDisplayPath(Model.DisplayName).Title;
            return string.IsNullOrWhiteSpace(title) ? Model.Key : title;
        }
    }

    public string? SelectedModelFolderText => Model == null
        ? null
        : SearchableOptionHelper.SplitDisplayPath(Model.DisplayName).Subtitle;

    public bool HasSelectedModelFolder => !string.IsNullOrWhiteSpace(SelectedModelFolderText);

    public bool HasSelectedModel => Model != null;

    [ObservableProperty]
    public partial string? Sampler { get; set; }

    [ObservableProperty]
    public partial string? Width { get; set; }

    [ObservableProperty]
    public partial string? Height { get; set; }

    [ObservableProperty]
    public partial string? Seed { get; set; }

    [ObservableProperty]
    public partial bool IsSeedLocked { get; set; }

    [ObservableProperty]
    public partial string LockedSeedDisplayText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool EnableUpscaling { get; set; }

    [ObservableProperty]
    public partial string UpscalingSubtitle { get; set; } = "Pixel upscale model";

    [ObservableProperty]
    public partial bool IsUpscalerVisible { get; set; }

    [ObservableProperty]
    public partial bool IsUpscaleLevelVisible { get; set; }

    [ObservableProperty]
    public partial string? Upscaler { get; set; }

    [ObservableProperty]
    public partial string? UpscaleLevel { get; set; }

    [ObservableProperty]
    public partial string? UpscaleSteps { get; set; }

    [ObservableProperty]
    public partial string? UpscaleStepsPlaceholder { get; set; }

    [ObservableProperty]
    public partial bool IsHiresFixStepsVisible { get; set; }

    [ObservableProperty]
    public partial bool EnableTiling { get; set; }

    [ObservableProperty]
    public partial bool IsSeamlessVisible { get; set; }

    [ObservableProperty]
    public partial ModelType SelectedModelType { get; set; }

    public List<ModelTypeOption> AvailableModelTypeOptions { get; }

    [ObservableProperty]
    public partial ModelTypeOption? SelectedModelTypeOption { get; set; }

    [ObservableProperty]
    public partial string SelectedModelTypeDisplayText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsModelTypeUnverified { get; set; }

    [ObservableProperty]
    public partial bool IsAdvancedExpanded { get; set; }

    [ObservableProperty]
    public partial string AdvancedSummaryText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial List<string> AvailableSchedulers { get; set; } = new();

    [ObservableProperty]
    public partial string? Scheduler { get; set; }

    [ObservableProperty]
    public partial List<string> AvailableVaes { get; set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedVaeDisplayText))]
    [NotifyPropertyChangedFor(nameof(SelectedVaeFolderText))]
    [NotifyPropertyChangedFor(nameof(HasSelectedVaeFolder))]
    public partial string? Vae { get; set; }

    public string SelectedVaeDisplayText => string.IsNullOrWhiteSpace(Vae)
        ? "Automatic"
        : SearchableOptionHelper.SplitDisplayPath(Vae).Title;

    public string? SelectedVaeFolderText => string.IsNullOrWhiteSpace(Vae)
        ? null
        : SearchableOptionHelper.SplitDisplayPath(Vae).Subtitle;

    public bool HasSelectedVaeFolder => !string.IsNullOrWhiteSpace(SelectedVaeFolderText);

    [ObservableProperty]
    public partial List<string> AvailableTextEncoders { get; set; } = new();

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SelectedTextEncoderDisplayText))]
    [NotifyPropertyChangedFor(nameof(SelectedTextEncoderFolderText))]
    [NotifyPropertyChangedFor(nameof(HasSelectedTextEncoderFolder))]
    public partial string? TextEncoder { get; set; }

    public string SelectedTextEncoderDisplayText => string.IsNullOrWhiteSpace(TextEncoder)
        ? "None"
        : SearchableOptionHelper.SplitDisplayPath(TextEncoder).Title;

    public string? SelectedTextEncoderFolderText => string.IsNullOrWhiteSpace(TextEncoder)
        ? null
        : SearchableOptionHelper.SplitDisplayPath(TextEncoder).Subtitle;

    public bool HasSelectedTextEncoderFolder => !string.IsNullOrWhiteSpace(SelectedTextEncoderFolderText);

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasPresets))]
    public partial List<string> AvailablePresets { get; set; } = new();

    public bool HasPresets => AvailablePresets.Count > 0;

    [ObservableProperty]
    public partial BackendCapabilities CurrentCapabilities { get; set; } = BackendCapabilities.None;

    public GenerationSettingsPageViewModel(
        IImageGenerationCoordinator stableDiffusionService,
        IPopupService popupService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator,
        IPresetService presetService,
        ICheckpointSettingsService checkpointSettingsService,
        IPreferences preferences,
        IMainThreadService mainThreadService) : base(loadingCoordinator, navigationService)
    {
        _stableDiffusionService = stableDiffusionService ?? throw new ArgumentNullException(nameof(stableDiffusionService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _presetService = presetService ?? throw new ArgumentNullException(nameof(presetService));
        _checkpointSettingsService = checkpointSettingsService ?? throw new ArgumentNullException(nameof(checkpointSettingsService));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));

        AvailableModelTypeOptions = ModelTypeHelper.CreateOptions();
        SelectedModelTypeOption = findModelTypeOption(SelectedModelType);

        AvailableUpscaleLevelValues = new List<string> { "2", "4" };

        var defaultSettings = new PromptSettings();
        StepsPlaceholder = defaultSettings.Steps.ToString(CultureInfo.InvariantCulture);
        CfgScalePlaceholder = defaultSettings.GuidanceScale.ToString(CultureInfo.InvariantCulture);
        DistilledCfgScalePlaceholder = defaultSettings.DistilledCfgScale?.ToString(CultureInfo.InvariantCulture);
        UpscaleStepsPlaceholder = defaultSettings.UpscaleSteps.ToString(CultureInfo.InvariantCulture);

        updateDerivedState();
    }

    partial void OnSelectedModelTypeOptionChanged(ModelTypeOption? value)
    {
        if (_isSyncingModelType || value == null)
        {
            return;
        }

        _isSyncingModelType = true;
        try
        {
            SelectedModelType = value.Value;
        }
        finally
        {
            _isSyncingModelType = false;
        }
    }

    partial void OnSelectedModelTypeChanged(ModelType value)
    {
        syncModelTypeOption(value);

        if (_isInitializing)
        {
            return;
        }

        var currentDetectedType = resolveDetectedModelType(Model);
        var shouldReplaceModel = Model == null ||
            (currentDetectedType.HasValue && currentDetectedType.Value != value);

        if (shouldReplaceModel)
        {
            _isInitializing = true;
            try
            {
                Model = findModelForType(value);
                _isModelTypeUserOverride = false;
            }
            finally
            {
                _isInitializing = false;
            }
        }
        else
        {
            _isModelTypeUserOverride = true;
        }

        var profile = GenerationProfile.GetDefault(value);
        Steps = profile.DefaultSteps.ToString(CultureInfo.InvariantCulture);
        CfgScale = profile.DefaultCfg.ToString(CultureInfo.InvariantCulture);
        DistilledCfgScale = profile.DefaultDistilledCfg?.ToString(CultureInfo.InvariantCulture);
        Width = profile.DefaultWidth.ToString(CultureInfo.InvariantCulture);
        Height = profile.DefaultHeight.ToString(CultureInfo.InvariantCulture);
        Sampler = resolveSampler(profile.DefaultSampler);
        Scheduler = resolveScheduler(profile.DefaultScheduler);
        Vae = resolveVae(profile.DefaultVae);
        TextEncoder = resolveTextEncoder(profile.DefaultTextEncoder, value);

        if (value != ModelType.SDXL)
        {
            EnableTiling = false;
        }

        updateDerivedState();
    }

    partial void OnModelChanged(IModelViewModel? value)
    {
        if (_isInitializing || value == null)
        {
            return;
        }

        var savedCheckpoint = _checkpointSettingsService.Load(value.Key);
        var detectedModelType = resolveDetectedModelType(value);
        ModelType targetModelType;
        bool isUserOverride;
        CheckpointSettings? effectiveSavedCheckpoint;

        if (savedCheckpoint?.IsModelTypeUserOverride == true && savedCheckpoint.ModelType is ModelType overriddenModelType)
        {
            targetModelType = overriddenModelType;
            isUserOverride = true;
            effectiveSavedCheckpoint = savedCheckpoint;
        }
        else if (detectedModelType is ModelType detected)
        {
            targetModelType = detected;
            isUserOverride = false;
            effectiveSavedCheckpoint = savedCheckpoint != null &&
                (!savedCheckpoint.ModelType.HasValue || savedCheckpoint.ModelType.Value == detected)
                    ? savedCheckpoint
                    : null;
        }
        else if (savedCheckpoint?.ModelType is ModelType savedModelType)
        {
            targetModelType = savedModelType;
            isUserOverride = false;
            effectiveSavedCheckpoint = savedCheckpoint;
        }
        else
        {
            targetModelType = SelectedModelType;
            isUserOverride = false;
            effectiveSavedCheckpoint = savedCheckpoint;
        }

        var modelTypeChanged = targetModelType != SelectedModelType;
        var profile = GenerationProfile.GetDefault(targetModelType);

        _isInitializing = true;
        try
        {
            _isModelTypeUserOverride = isUserOverride;
            SelectedModelType = targetModelType;
            syncModelTypeOption(targetModelType);

            if (effectiveSavedCheckpoint != null)
            {
                Steps = effectiveSavedCheckpoint.Steps.ToString(CultureInfo.InvariantCulture);
                CfgScale = effectiveSavedCheckpoint.GuidanceScale.ToString(CultureInfo.InvariantCulture);
                DistilledCfgScale = effectiveSavedCheckpoint.DistilledCfgScale?.ToString(CultureInfo.InvariantCulture);
                Width = effectiveSavedCheckpoint.Width.ToString(CultureInfo.InvariantCulture);
                Height = effectiveSavedCheckpoint.Height.ToString(CultureInfo.InvariantCulture);
                BatchCount = effectiveSavedCheckpoint.BatchCount.ToString(CultureInfo.InvariantCulture);
                BatchSize = effectiveSavedCheckpoint.BatchSize.ToString(CultureInfo.InvariantCulture);
                EnableTiling = effectiveSavedCheckpoint.EnableTiling;

                Sampler = resolveSampler(
                    !string.IsNullOrWhiteSpace(effectiveSavedCheckpoint.Sampler) ? effectiveSavedCheckpoint.Sampler : profile.DefaultSampler,
                    profile.DefaultSampler);

                Scheduler = resolveScheduler(
                    !string.IsNullOrWhiteSpace(effectiveSavedCheckpoint.Scheduler) ? effectiveSavedCheckpoint.Scheduler : profile.DefaultScheduler,
                    profile.DefaultScheduler);

                if (effectiveSavedCheckpoint.Vae != null)
                {
                    Vae = resolveVae(effectiveSavedCheckpoint.Vae);
                }
                else if (tryGetPreference($"Vae_{value.Key}", "Automatic", out var prefVae))
                {
                    Vae = resolveVae(prefVae);
                }
                else
                {
                    Vae = resolveVae(profile.DefaultVae);
                }

                if (effectiveSavedCheckpoint.TextEncoder != null)
                {
                    TextEncoder = resolveTextEncoder(effectiveSavedCheckpoint.TextEncoder, targetModelType, fallbackToProfile: true);
                }
                else if (tryGetPreference($"TextEncoder_{value.Key}", "None", out var prefTextEncoder))
                {
                    TextEncoder = resolveTextEncoder(prefTextEncoder, targetModelType, fallbackToProfile: true);
                }
                else
                {
                    TextEncoder = resolveTextEncoder(profile.DefaultTextEncoder, targetModelType);
                }
            }
            else
            {
                if (modelTypeChanged)
                {
                    Steps = profile.DefaultSteps.ToString(CultureInfo.InvariantCulture);
                    CfgScale = profile.DefaultCfg.ToString(CultureInfo.InvariantCulture);
                    DistilledCfgScale = profile.DefaultDistilledCfg?.ToString(CultureInfo.InvariantCulture);
                    Width = profile.DefaultWidth.ToString(CultureInfo.InvariantCulture);
                    Height = profile.DefaultHeight.ToString(CultureInfo.InvariantCulture);
                    Sampler = resolveSampler(profile.DefaultSampler);
                    Scheduler = resolveScheduler(profile.DefaultScheduler);

                    if (targetModelType != ModelType.SDXL)
                    {
                        EnableTiling = false;
                    }
                }

                if (tryGetPreference($"Vae_{value.Key}", "Automatic", out var savedVae))
                {
                    Vae = resolveVae(savedVae);
                }
                else
                {
                    Vae = resolveVae(profile.DefaultVae);
                }

                if (tryGetPreference($"TextEncoder_{value.Key}", "None", out var savedTextEncoder))
                {
                    TextEncoder = resolveTextEncoder(savedTextEncoder, targetModelType, fallbackToProfile: true);
                }
                else
                {
                    TextEncoder = resolveTextEncoder(profile.DefaultTextEncoder, targetModelType);
                }
            }
        }
        finally
        {
            _isInitializing = false;
        }

        updateDerivedState();
    }

    partial void OnImagesCountChanged(double value)
    {
        if (_isInitializing || _isSyncingBatch)
        {
            return;
        }

        _isSyncingBatch = true;
        try
        {
            var rounded = Math.Clamp((int)Math.Round(value), 1, 9);
            if (IsBatchCountVisible)
            {
                BatchCount = rounded.ToString();
                BatchCountSliderValue = rounded;
                BatchSize = "1";
                BatchSizeSliderValue = 1;
            }
            else
            {
                BatchCount = "1";
                BatchCountSliderValue = 1;
                BatchSize = rounded.ToString();
                BatchSizeSliderValue = rounded;
            }

            updateBatchLabels();
        }
        finally
        {
            _isSyncingBatch = false;
        }
    }

    partial void OnBatchCountSliderValueChanged(double value)
    {
        if (_isInitializing || _isSyncingBatch)
        {
            return;
        }

        var rounded = Math.Clamp((int)Math.Round(value), 1, 9);
        BatchCount = rounded.ToString();
    }

    partial void OnBatchSizeSliderValueChanged(double value)
    {
        if (_isInitializing || _isSyncingBatch)
        {
            return;
        }

        var rounded = Math.Clamp((int)Math.Round(value), 1, 9);
        BatchSize = rounded.ToString();
    }

    partial void OnBatchCountChanged(string? value)
    {
        if (_isInitializing || _isSyncingBatch)
        {
            return;
        }

        syncImagesFromBatch();
    }

    partial void OnBatchSizeChanged(string? value)
    {
        if (_isInitializing || _isSyncingBatch)
        {
            return;
        }

        syncImagesFromBatch();
    }

    partial void OnEnableUpscalingChanged(bool value)
    {
        if (!_isInitializing && value && string.IsNullOrWhiteSpace(Upscaler) && AvailableUpscalerValues.Count > 0)
        {
            Upscaler = AvailableUpscalerValues[0];
        }

        updateUpscalingVisibility();
    }

    partial void OnSeedChanged(string? value)
    {
        updateSeedState();
    }

    partial void OnSamplerChanged(string? value)
    {
        updateAdvancedSummary();
    }

    partial void OnSchedulerChanged(string? value)
    {
        updateAdvancedSummary();
    }

    partial void OnDistilledCfgScaleChanged(string? value)
    {
        updateAdvancedSummary();
    }

    partial void OnIsDistilledCfgScaleVisibleChanged(bool value)
    {
        updateAdvancedSummary();
    }

    partial void OnEnableTilingChanged(bool value)
    {
        updateAdvancedSummary();
    }

    partial void OnIsSeamlessVisibleChanged(bool value)
    {
        updateAdvancedSummary();
    }

    partial void OnCurrentCapabilitiesChanged(BackendCapabilities value)
    {
        updateDerivedState();
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue(NavigationParams.PromptSettings, out var promptSettings) ||
            promptSettings is not PromptSettings settings)
        {
            throw new ArgumentException(nameof(NavigationParams.PromptSettings));
        }

        _settings = settings.Clone();
        _initialSettings = settings.Clone();
        _initialModelType = settings.ModelType;
        _initialIsModelTypeUserOverride = settings.IsModelTypeUserOverride;
        _initialVae = settings.Vae;
        _initialTextEncoder = settings.TextEncoder;

        // Workaround for https://github.com/dotnet/maui/issues/10294
        query.Clear();
    }

    public override async Task OnNavigatedToAsync()
    {
        await base.OnNavigatedToAsync();

        WeakReferenceMessenger.Default.Unregister<ModelMetadataUpdatedMessage>(this);

        var resourcesLoaded = false;
        try
        {
            CurrentCapabilities = _stableDiffusionService.Capabilities;

            var samplers = await _stableDiffusionService.GetSamplersAsync();
            AvailableSamplerValues = samplers.Select(s => s.Key).ToList();

            var upscalers = await _stableDiffusionService.GetUpscalersAsync();
            AvailableUpscalerValues = upscalers.Select(u => u.Name).ToList();

            var models = (await _stableDiffusionService.GetModelsAsync()).ToList();
            if (_settings.Model != null &&
                !models.Any(model => ModelIdentityHelper.AreEquivalent(
                    model.DisplayName,
                    model.Key,
                    _settings.Model.DisplayName,
                    _settings.Model.Key)))
            {
                models.Insert(0, _settings.Model);
            }

            AvailableModelValues = models;

            if (_settings.Model != null)
            {
                var matchedInitial = models.FirstOrDefault(model => ModelIdentityHelper.AreEquivalent(
                    model.DisplayName,
                    model.Key,
                    _settings.Model.DisplayName,
                    _settings.Model.Key));
                if (matchedInitial != null && matchedInitial.DetectedModelType == null)
                {
                    var detected = await _stableDiffusionService.DetectModelTypeAsync(matchedInitial);
                    if (detected.HasValue)
                    {
                        matchedInitial.DetectedModelType = detected.Value;
                    }
                }
            }

            var schedulers = await _stableDiffusionService.GetSchedulersAsync();
            AvailableSchedulers = schedulers;

            if (CurrentCapabilities.SupportsVaes)
            {
                AvailableVaes = await _stableDiffusionService.GetVaesAsync();
            }

            if (CurrentCapabilities.SupportsTextEncoders)
            {
                AvailableTextEncoders = await _stableDiffusionService.GetTextEncodersAsync();
            }

            AvailablePresets = await _presetService.GetPresetsAsync();
            resourcesLoaded = true;
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load generation settings. Please try again.");
        }

        mapSettingsToProperties(resourcesLoaded);
        WeakReferenceMessenger.Default.Register<ModelMetadataUpdatedMessage>(this);
    }

    public override async Task OnNavigatedFromAsync()
    {
        WeakReferenceMessenger.Default.Unregister<ModelMetadataUpdatedMessage>(this);
        cancelAndDisposeMetadataRefreshCts();
        await base.OnNavigatedFromAsync();
    }

    public void Receive(ModelMetadataUpdatedMessage message)
    {
        _ = refreshModelMetadataAsync();
    }

    private async Task refreshModelMetadataAsync()
    {
        cancelAndDisposeMetadataRefreshCts();
        var cts = new CancellationTokenSource();
        _metadataRefreshCts = cts;
        var token = cts.Token;

        try
        {
            var latestModels = (await _stableDiffusionService.GetModelsAsync(token))?.ToList();
            if (latestModels == null || token.IsCancellationRequested)
            {
                return;
            }

            if (_settings.Model != null &&
                !latestModels.Any(model => ModelIdentityHelper.AreEquivalent(
                    model.DisplayName,
                    model.Key,
                    _settings.Model.DisplayName,
                    _settings.Model.Key)))
            {
                latestModels.Insert(0, _settings.Model);
            }

            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                AvailableModelValues = latestModels;

                if (Model != null)
                {
                    var refreshed = latestModels.FirstOrDefault(model => ModelIdentityHelper.AreEquivalent(
                        model.DisplayName,
                        model.Key,
                        Model.DisplayName,
                        Model.Key));
                    if (refreshed != null)
                    {
                        Model.DetectedModelType = refreshed.DetectedModelType;
                    }
                }

                updateDerivedState();
            });
        }
        catch (OperationCanceledException)
        {
            // Navigation away or a newer metadata update superseded this refresh.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error refreshing model metadata: {ex}");
        }
    }

    private void cancelAndDisposeMetadataRefreshCts()
    {
        var cts = Interlocked.Exchange(ref _metadataRefreshCts, null);
        if (cts != null)
        {
            cts.Cancel();
            cts.Dispose();
        }
    }

    [RelayCommand]
    private void ToggleAdvanced()
    {
        IsAdvancedExpanded = !IsAdvancedExpanded;
    }

    [RelayCommand]
    private void ExpandAdvanced()
    {
        IsAdvancedExpanded = true;
    }

    [RelayCommand]
    private void RandomizeSeed()
    {
        Seed = string.Empty;
    }

    [RelayCommand]
    private async Task ResetValues()
    {
        var result = await _popupService.DisplayAlertAsync("Confirm Reset", "Are you sure you would like to reset back to defaults?", "RESET", "Cancel");

        if (!result)
        {
            return;
        }

        var defaultSettings = new PromptSettings();
        var profile = GenerationProfile.GetDefault(SelectedModelType);

        _isInitializing = true;
        try
        {
            CfgScale = profile.DefaultCfg.ToString(CultureInfo.InvariantCulture);
            DistilledCfgScale = profile.DefaultDistilledCfg?.ToString(CultureInfo.InvariantCulture);
            EnableUpscaling = defaultSettings.EnableUpscaling;
            Height = profile.DefaultHeight.ToString(CultureInfo.InvariantCulture);
            BatchCount = defaultSettings.BatchCount.ToString(CultureInfo.InvariantCulture);
            BatchSize = defaultSettings.BatchSize.ToString(CultureInfo.InvariantCulture);
            BatchCountSliderValue = defaultSettings.BatchCount;
            BatchSizeSliderValue = defaultSettings.BatchSize;
            EnableTiling = defaultSettings.EnableTiling;
            Sampler = resolveSampler(profile.DefaultSampler);
            Scheduler = resolveScheduler(profile.DefaultScheduler);
            Vae = resolveVae(profile.DefaultVae);
            TextEncoder = resolveTextEncoder(profile.DefaultTextEncoder, SelectedModelType);
            Seed = formatSeedForDisplay(defaultSettings.Seed);
            Steps = profile.DefaultSteps.ToString(CultureInfo.InvariantCulture);
            Upscaler = defaultSettings.Upscaler;
            UpscaleLevel = defaultSettings.UpscaleLevel.ToString(CultureInfo.InvariantCulture);
            UpscaleSteps = defaultSettings.UpscaleSteps.ToString(CultureInfo.InvariantCulture);
            Width = profile.DefaultWidth.ToString(CultureInfo.InvariantCulture);
        }
        finally
        {
            _isInitializing = false;
        }

        updateDerivedState();
    }

    [RelayCommand]
    private async Task Cancel()
    {
        if (_isSaving)
        {
            return;
        }

        await NavigationService.GoBackAsync();
    }

    [RelayCommand]
    private async Task ConfirmSettings()
    {
        if (_isSaving)
        {
            return;
        }

        if (Model == null && AvailableModelValues.Count > 0)
        {
            await _popupService.DisplayAlertAsync("Model Required", "Please select a model before applying settings.", "OK");
            return;
        }

        _isSaving = true;
        await LoadingCoordinator.ShowAsync("Saving...");

        var savedSuccessfully = false;
        Exception? saveException = null;
        try
        {
            mapPropertiesToSettings();

            var shouldPersistModelResources = true;
            if (CurrentCapabilities.ReloadsGlobalCheckpointOnModelChange)
            {
                var currentModel = await _stableDiffusionService.GetSelectedModelAsync();
                var modelChangeResult = currentModel?.Key == null;

                if (currentModel != null &&
                    _settings.Model != null &&
                    _settings.Model.Key != currentModel.Key)
                {
                    var modelChangeMessage = $"Would you like to keep the current model ({currentModel.DisplayName}) or CHANGE it to \"{_settings.Model.DisplayName}\"?";

                    modelChangeResult = await _popupService.DisplayAlertAsync("Confirm Model Change", modelChangeMessage, "CHANGE", "Keep");
                }
                else if (currentModel != null && _settings.Model != null && _settings.Model.Key == currentModel.Key)
                {
                    modelChangeResult = true;
                }

                if (!modelChangeResult)
                {
                    shouldPersistModelResources = false;
                    restoreKeptModelSettings(currentModel);
                }
            }

            if (_settings.Model != null && shouldPersistModelResources)
            {
                if (usesAuxiliaryModelResources(_settings.ModelType) && !string.IsNullOrEmpty(_settings.Vae))
                {
                    setPreference($"Vae_{_settings.Model.Key}", _settings.Vae);
                }
                else if (!usesAuxiliaryModelResources(_settings.ModelType))
                {
                    removePreference($"Vae_{_settings.Model.Key}");
                }

                if (usesAuxiliaryModelResources(_settings.ModelType) && !string.IsNullOrEmpty(_settings.TextEncoder))
                {
                    setPreference($"TextEncoder_{_settings.Model.Key}", _settings.TextEncoder);
                }
                else if (!usesAuxiliaryModelResources(_settings.ModelType))
                {
                    removePreference($"TextEncoder_{_settings.Model.Key}");
                }
            }

            _settings.NormalizeForBackend(CurrentCapabilities);

            await _stableDiffusionService.SaveSettingsAsync(_settings);
            savedSuccessfully = true;
        }
        catch (Exception ex)
        {
            saveException = ex;
        }
        finally
        {
            _isSaving = false;
            await LoadingCoordinator.HideAsync();
        }

        if (saveException != null)
        {
            await _popupService.DisplayErrorAsync(saveException, "Failed to save settings. Please try again.");
            return;
        }

        if (savedSuccessfully)
        {
            var parameters = new Dictionary<string, object> { { NavigationParams.PromptSettings, _settings } };

            await NavigationService.GoBackAsync(parameters);
        }
    }

    [RelayCommand]
    private async Task SelectModel()
    {
        var items = AvailableModelValues
            .Select(model =>
            {
                var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(model.DisplayName);
                var isSelected = Model != null && ModelIdentityHelper.AreEquivalent(
                    model.DisplayName,
                    model.Key,
                    Model.DisplayName,
                    Model.Key);

                return new SearchableOptionItem(
                    Key: model.Key,
                    Title: string.IsNullOrWhiteSpace(title) ? model.Key : title,
                    Subtitle: subtitle,
                    SearchText: $"{model.DisplayName} {model.Key}",
                    IsSelected: isSelected);
            })
            .ToList();

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, "Select Model" },
            { NavigationParams.OptionPlaceholder, "Search models..." },
            { NavigationParams.OptionEmptyMessage, "No models available." },
            { NavigationParams.OptionItems, items }
        };

        if (Model != null)
        {
            parameters[NavigationParams.SelectedOptionKey] = Model.Key;
        }

        var result = await _popupService.ShowPopupForResultAsync("SearchableOptionPopup", parameters);
        if (result is not string selectedKey || string.IsNullOrWhiteSpace(selectedKey))
        {
            return;
        }

        var matched = AvailableModelValues.FirstOrDefault(model =>
                string.Equals(model.Key, selectedKey, StringComparison.Ordinal))
            ?? AvailableModelValues.FirstOrDefault(model =>
                ModelIdentityHelper.AreEquivalent(model.DisplayName, model.Key, selectedKey, selectedKey));

        if (matched != null)
        {
            if (matched.DetectedModelType == null)
            {
                var detected = await _stableDiffusionService.DetectModelTypeAsync(matched);
                if (detected.HasValue)
                {
                    matched.DetectedModelType = detected.Value;
                }
            }

            Model = matched;
        }
    }

    [RelayCommand]
    private async Task SelectVae()
    {
        var items = AvailableVaes
            .Select(vae =>
            {
                var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(vae);
                return new SearchableOptionItem(
                    Key: vae,
                    Title: string.IsNullOrWhiteSpace(title) ? vae : title,
                    Subtitle: subtitle,
                    SearchText: vae,
                    IsSelected: string.Equals(vae, Vae, StringComparison.Ordinal));
            })
            .ToList();

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, "Select VAE" },
            { NavigationParams.OptionPlaceholder, "Search VAEs..." },
            { NavigationParams.OptionEmptyMessage, "No VAEs available." },
            { NavigationParams.OptionItems, items }
        };

        if (!string.IsNullOrWhiteSpace(Vae))
        {
            parameters[NavigationParams.SelectedOptionKey] = Vae;
        }

        var result = await _popupService.ShowPopupForResultAsync("SearchableOptionPopup", parameters);
        if (result is string selectedKey && !string.IsNullOrWhiteSpace(selectedKey))
        {
            Vae = selectedKey;
        }
    }

    [RelayCommand]
    private async Task SelectTextEncoder()
    {
        var items = AvailableTextEncoders
            .Select(textEncoder =>
            {
                var (title, subtitle) = SearchableOptionHelper.SplitDisplayPath(textEncoder);
                return new SearchableOptionItem(
                    Key: textEncoder,
                    Title: string.IsNullOrWhiteSpace(title) ? textEncoder : title,
                    Subtitle: subtitle,
                    SearchText: textEncoder,
                    IsSelected: string.Equals(textEncoder, TextEncoder, StringComparison.Ordinal));
            })
            .ToList();

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, "Select Text Encoder" },
            { NavigationParams.OptionPlaceholder, "Search text encoders..." },
            { NavigationParams.OptionEmptyMessage, "No text encoders available." },
            { NavigationParams.OptionItems, items }
        };

        if (!string.IsNullOrWhiteSpace(TextEncoder))
        {
            parameters[NavigationParams.SelectedOptionKey] = TextEncoder;
        }

        var result = await _popupService.ShowPopupForResultAsync("SearchableOptionPopup", parameters);
        if (result is string selectedKey && !string.IsNullOrWhiteSpace(selectedKey))
        {
            TextEncoder = selectedKey;
        }
    }

    [RelayCommand]
    private async Task ShowResolutionSelect()
    {
        var initImgString = !string.IsNullOrEmpty(_settings.InitImageThumbnail) ? _settings.InitImageThumbnail : _settings.InitImage;

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.Width, Width ?? "512" },
            { NavigationParams.Height, Height ?? "512" },
            { NavigationParams.InitImgString, initImgString ?? string.Empty },
            { NavigationParams.SourceImgString, _settings.InitImage ?? string.Empty },
            { NavigationParams.ModelType, SelectedModelType }
        };

        var result = await _popupService.ShowPopupForResultAsync("ResolutionSelectPopup", parameters) as IDictionary<string, object>;

        if (result != null)
        {
            if (result.TryGetValue(NavigationParams.Width, out var widthParam) &&
                widthParam is double width)
            {
                Width = width.ToString(CultureInfo.InvariantCulture);
            }

            if (result.TryGetValue(NavigationParams.Height, out var heightParam) &&
                heightParam is double height)
            {
                Height = height.ToString(CultureInfo.InvariantCulture);
            }
        }
    }

    [RelayCommand]
    private async Task SavePreset()
    {
        try
        {
            var name = await _popupService.DisplayPromptAsync("Save Preset", "Enter a name for this preset:");
            if (string.IsNullOrWhiteSpace(name))
            {
                return;
            }

            mapPropertiesToSettings();
            var presetToSave = _settings.Clone();
            presetToSave.NormalizeForBackend(CurrentCapabilities);
            await _presetService.SavePresetAsync(name, presetToSave);
            AvailablePresets = await _presetService.GetPresetsAsync();
            await _popupService.DisplayAlertAsync("Success", "Preset saved successfully.", "OK");
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to save preset. Please try again.");
        }
    }

    [RelayCommand]
    private async Task LoadPreset()
    {
        if (!HasPresets)
        {
            await _popupService.DisplayAlertAsync("No Presets", "No presets available to load.", "OK");
            return;
        }

        try
        {
            var presets = AvailablePresets.ToArray();
            var name = await _popupService.DisplayActionSheetAsync("Load Preset", "Cancel", null, presets);
            if (string.IsNullOrEmpty(name) || name == "Cancel")
            {
                return;
            }

            var settings = await _presetService.LoadPresetAsync(name);
            if (settings != null && _settings != null)
            {
                var currentPrompt = _settings.Prompt;
                var currentNegativePrompt = _settings.NegativePrompt;
                var currentPromptStyles = _settings.PromptStyles;
                var currentLoras = _settings.Loras;

                var currentInitImage = _settings.InitImage;
                var currentInitImageThumbnail = _settings.InitImageThumbnail;
                var currentMask = _settings.Mask;

                _settings = settings;

                if (!string.IsNullOrEmpty(currentPrompt))
                {
                    _settings.Prompt = currentPrompt;
                }

                if (!string.IsNullOrEmpty(currentNegativePrompt))
                {
                    _settings.NegativePrompt = currentNegativePrompt;
                }

                if (currentPromptStyles.Any())
                {
                    _settings.PromptStyles = currentPromptStyles;
                }

                if (currentLoras.Any())
                {
                    _settings.Loras = currentLoras;
                }

                if (!string.IsNullOrEmpty(currentInitImage))
                {
                    _settings.InitImage = currentInitImage;
                }

                if (!string.IsNullOrEmpty(currentInitImageThumbnail))
                {
                    _settings.InitImageThumbnail = currentInitImageThumbnail;
                }

                if (!string.IsNullOrEmpty(currentMask))
                {
                    _settings.Mask = currentMask;
                }

                mapSettingsToProperties();
            }
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load preset. Please try again.");
        }
    }

    [RelayCommand]
    private async Task DeletePreset()
    {
        if (!HasPresets)
        {
            return;
        }

        try
        {
            var name = await _popupService.DisplayActionSheetAsync("Delete Preset", "Cancel", null, AvailablePresets.ToArray());
            if (string.IsNullOrEmpty(name) || name == "Cancel")
            {
                return;
            }

            var confirmed = await _popupService.DisplayAlertAsync("Delete Preset", $"Are you sure you want to delete \"{name}\"?", "Delete", "Cancel");
            if (!confirmed)
            {
                return;
            }

            await _presetService.DeletePresetAsync(name);
            AvailablePresets = await _presetService.GetPresetsAsync();
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to delete preset. Please try again.");
        }
    }

    public override bool OnBackButtonPressed()
    {
        if (_isSaving)
        {
            return true;
        }

        CancelCommand.Execute(null);
        return true;
    }

    private void mapSettingsToProperties(bool resourcesLoaded = true)
    {
        _isInitializing = true;
        try
        {
            CfgScale = _settings.GuidanceScale.ToString(CultureInfo.InvariantCulture);
            DistilledCfgScale = _settings.DistilledCfgScale?.ToString(CultureInfo.InvariantCulture);
            EnableUpscaling = _settings.EnableUpscaling;
            Height = _settings.Height.ToString(CultureInfo.InvariantCulture);
            BatchCount = _settings.BatchCount.ToString(CultureInfo.InvariantCulture);
            BatchSize = _settings.BatchSize.ToString(CultureInfo.InvariantCulture);
            BatchCountSliderValue = Math.Clamp(_settings.BatchCount, 1, 9);
            BatchSizeSliderValue = Math.Clamp(_settings.BatchSize, 1, 9);
            EnableTiling = _settings.EnableTiling;

            if (resourcesLoaded)
            {
                Model = _settings.Model != null
                    ? AvailableModelValues?.FirstOrDefault(m => ModelIdentityHelper.AreEquivalent(
                        m.DisplayName,
                        m.Key,
                        _settings.Model.DisplayName,
                        _settings.Model.Key))
                    : null;
                Sampler = resolveSampler(_settings.Sampler);
                Scheduler = resolveScheduler(_settings.Scheduler);

                if (Model != null)
                {
                    if (_settings.Vae != null)
                    {
                        Vae = resolveVae(_settings.Vae);
                    }
                    else if (tryGetPreference($"Vae_{Model.Key}", "Automatic", out var savedVae))
                    {
                        Vae = resolveVae(savedVae);
                    }
                    else
                    {
                        var profile = GenerationProfile.GetDefault(_settings.ModelType);
                        Vae = resolveVae(profile.DefaultVae);
                    }

                    if (_settings.TextEncoder != null)
                    {
                        var currentTextEncoder = ModelResourceHelper.FindMatch(AvailableTextEncoders, _settings.TextEncoder);
                        var isKreaModel = _settings.ModelType is ModelType.Krea2Turbo or ModelType.Krea2Raw;
                        TextEncoder = currentTextEncoder != null &&
                            (!isKreaModel || ModelResourceHelper.IsKreaTextEncoder(currentTextEncoder))
                                ? currentTextEncoder
                                : "None";
                    }
                    else if (tryGetPreference($"TextEncoder_{Model.Key}", "None", out var savedTextEncoder))
                    {
                        TextEncoder = resolveTextEncoder(savedTextEncoder, _settings.ModelType);
                    }
                    else
                    {
                        var profile = GenerationProfile.GetDefault(_settings.ModelType);
                        TextEncoder = resolveTextEncoder(profile.DefaultTextEncoder, _settings.ModelType);
                    }
                }
                else
                {
                    Vae = _settings.Vae;
                    TextEncoder = _settings.TextEncoder;
                }
            }
            else
            {
                Model = _settings.Model;
                Sampler = _settings.Sampler;
                Scheduler = _settings.Scheduler;
                Vae = _settings.Vae;
                TextEncoder = _settings.TextEncoder;
            }

            Seed = formatSeedForDisplay(_settings.Seed);
            _isModelTypeUserOverride = _settings.IsModelTypeUserOverride ||
                (Model != null && _checkpointSettingsService.Load(Model.Key)?.IsModelTypeUserOverride == true);
            SelectedModelType = _settings.ModelType;
            syncModelTypeOption(SelectedModelType);
            Steps = _settings.Steps.ToString(CultureInfo.InvariantCulture);
            Upscaler = _settings.Upscaler;
            UpscaleLevel = _settings.UpscaleLevel == 0 ? "2" : _settings.UpscaleLevel.ToString(CultureInfo.InvariantCulture);
            UpscaleSteps = _settings.UpscaleSteps <= 0
                ? new PromptSettings().UpscaleSteps.ToString(CultureInfo.InvariantCulture)
                : _settings.UpscaleSteps.ToString(CultureInfo.InvariantCulture);
            Width = _settings.Width.ToString(CultureInfo.InvariantCulture);

            updateDerivedState();
        }
        finally
        {
            _isInitializing = false;
        }
    }

    private void mapPropertiesToSettings()
    {
        if (tryParseDouble(CfgScale, out var pCfgScale) ||
            tryParseDouble(CfgScalePlaceholder, out pCfgScale))
        {
            _settings.GuidanceScale = Math.Max(0, pCfgScale);
        }

        if (GenerationProfile.GetDefault(SelectedModelType).DefaultDistilledCfg is null)
        {
            _settings.DistilledCfgScale = null;
        }
        else if (tryParseDouble(DistilledCfgScale, out var pDistilledCfgScale) ||
                 tryParseDouble(DistilledCfgScalePlaceholder, out pDistilledCfgScale))
        {
            _settings.DistilledCfgScale = Math.Max(0, pDistilledCfgScale);
        }

        _settings.EnableUpscaling = EnableUpscaling;

        if (tryParseDouble(Height, out var pHeight))
        {
            _settings.Height = pHeight;
        }

        if (int.TryParse(BatchCount, out var pBatchCount))
        {
            _settings.BatchCount = Math.Clamp(pBatchCount, 1, 9);
        }

        if (int.TryParse(BatchSize, out var pBatchSize))
        {
            _settings.BatchSize = Math.Clamp(pBatchSize, 1, 9);
        }

        _settings.EnableTiling = EnableTiling;

        if (Model != null)
        {
            _settings.Model = Model;
        }

        _settings.Sampler = Sampler ?? "Euler a";

        _settings.Seed = long.TryParse(Seed, out var pSeed) && pSeed >= 0 ? pSeed : -1;

        if (int.TryParse(Steps, out var pSteps) ||
            int.TryParse(StepsPlaceholder, out pSteps))
        {
            _settings.Steps = Math.Max(1, pSteps);
        }

        if (int.TryParse(UpscaleLevel, out var pUpscaleLevel))
        {
            _settings.UpscaleLevel = pUpscaleLevel;
        }

        _settings.Upscaler = Upscaler;

        if (int.TryParse(UpscaleSteps, out var pUpscaleSteps))
        {
            _settings.UpscaleSteps = Math.Max(1, pUpscaleSteps);
        }

        if (tryParseDouble(Width, out var pWidth))
        {
            _settings.Width = pWidth;
        }

        _settings.ModelType = SelectedModelType;
        _settings.IsModelTypeUserOverride = _isModelTypeUserOverride;
        _settings.Scheduler = Scheduler;

        if (usesAuxiliaryModelResources(_settings.ModelType))
        {
            _settings.Vae = Vae;
            _settings.TextEncoder = TextEncoder;
            if (_settings.ModelType != ModelType.Flux)
            {
                _settings.TextEncoderSecondary = null;
            }
        }
        else
        {
            _settings.Vae = null;
            _settings.TextEncoder = null;
            _settings.TextEncoderSecondary = null;
        }
    }

    private void updateDerivedState()
    {
        var profile = GenerationProfile.GetDefault(SelectedModelType);
        SelectedModelTypeDisplayText = ModelTypeHelper.GetDisplayName(SelectedModelType);
        var detectedType = resolveDetectedModelType(Model);
        IsModelTypeUnverified = Model != null && !_isModelTypeUserOverride &&
            (detectedType == null || detectedType.Value != SelectedModelType);
        StepsPlaceholder = profile.DefaultSteps.ToString(CultureInfo.InvariantCulture);
        CfgScalePlaceholder = profile.DefaultCfg.ToString(CultureInfo.InvariantCulture);
        DistilledCfgScalePlaceholder = profile.DefaultDistilledCfg?.ToString(CultureInfo.InvariantCulture);

        updateResourceVisibility(SelectedModelType);
        IsDistilledCfgScaleVisible = CurrentCapabilities.SupportsDistilledCfgScale &&
            profile.DefaultDistilledCfg.HasValue;
        DistilledCfgScaleLabel = ModelTypeHelper.GetDistilledCfgLabel(SelectedModelType, CurrentCapabilities);
        IsSeamlessVisible = CurrentCapabilities.SupportsSeamless && SelectedModelType == ModelType.SDXL;

        updateBatchVisibility();
        syncImagesFromBatch();
        updateUpscalingVisibility();
        updateSeedState();
        updateAdvancedSummary();
    }

    private void updateBatchVisibility()
    {
        IsBatchCountVisible = CurrentCapabilities.SupportsBatchCount;
        IsBatchSizeVisible = string.IsNullOrEmpty(_settings.InitImage) || CurrentCapabilities.SupportsImg2ImgBatchSize;
        IsImagesControlVisible = IsBatchCountVisible || IsBatchSizeVisible;
    }

    private void syncImagesFromBatch()
    {
        if (_isSyncingBatch)
        {
            return;
        }

        _isSyncingBatch = true;
        try
        {
            var batchCount = parseClampedBatchValue(BatchCount);
            var batchSize = parseClampedBatchValue(BatchSize);
            var effectiveBatchCount = IsBatchCountVisible ? batchCount : 1;
            var effectiveBatchSize = IsBatchSizeVisible ? batchSize : 1;
            var total = effectiveBatchCount * effectiveBatchSize;

            BatchCountSliderValue = batchCount;
            BatchSizeSliderValue = batchSize;
            ImagesCount = Math.Clamp(total, 1, 9);
            ImagesSummaryText = ModelTypeHelper.FormatImagesSummary(batchCount, batchSize, IsBatchCountVisible, IsBatchSizeVisible);
            AdvancedBatchSummary = total == 1
                ? "Total: 1 image"
                : $"Total: {total} images ({effectiveBatchCount} × {effectiveBatchSize})";
        }
        finally
        {
            _isSyncingBatch = false;
        }
    }

    private void updateBatchLabels()
    {
        var batchCount = parseClampedBatchValue(BatchCount);
        var batchSize = parseClampedBatchValue(BatchSize);
        var effectiveBatchCount = IsBatchCountVisible ? batchCount : 1;
        var effectiveBatchSize = IsBatchSizeVisible ? batchSize : 1;
        var total = effectiveBatchCount * effectiveBatchSize;

        ImagesSummaryText = ModelTypeHelper.FormatImagesSummary(batchCount, batchSize, IsBatchCountVisible, IsBatchSizeVisible);
        AdvancedBatchSummary = total == 1
            ? "Total: 1 image"
            : $"Total: {total} images ({effectiveBatchCount} × {effectiveBatchSize})";
    }

    private void updateUpscalingVisibility()
    {
        var hasInitImage = !string.IsNullOrEmpty(_settings.InitImage);
        UpscalingSubtitle = ModelTypeHelper.GetUpscalingSubtitle(CurrentCapabilities, hasInitImage);
        IsUpscalerVisible = CurrentCapabilities.SupportsUpscaling && EnableUpscaling;
        IsUpscaleLevelVisible = CurrentCapabilities.SupportsUpscaling &&
            CurrentCapabilities.SupportsConfigurableUpscaleScale &&
            EnableUpscaling;
        IsHiresFixStepsVisible = CurrentCapabilities.SupportsUpscaling &&
            CurrentCapabilities.SupportsHiresFix &&
            !hasInitImage &&
            EnableUpscaling;
    }

    private void updateSeedState()
    {
        IsSeedLocked = long.TryParse(Seed, out var parsedSeed) && parsedSeed >= 0;
        LockedSeedDisplayText = IsSeedLocked ? $"Seed: {Seed?.Trim()}" : string.Empty;
    }

    private void updateAdvancedSummary()
    {
        AdvancedSummaryText = ModelTypeHelper.BuildAdvancedSummary(
            SelectedModelType,
            CurrentCapabilities,
            Sampler,
            Scheduler,
            IsDistilledCfgScaleVisible,
            DistilledCfgScale,
            IsSeamlessVisible,
            EnableTiling);
    }

    private void updateResourceVisibility(ModelType modelType)
    {
        var profile = GenerationProfile.GetDefault(modelType);
        IsVaeVisible = CurrentCapabilities.SupportsVaes &&
            !string.IsNullOrWhiteSpace(profile.DefaultVae);
        IsTextEncoderVisible = CurrentCapabilities.SupportsTextEncoders &&
            !string.IsNullOrWhiteSpace(profile.DefaultTextEncoder);
    }

    private void syncModelTypeOption(ModelType modelType)
    {
        if (_isSyncingModelType)
        {
            return;
        }

        _isSyncingModelType = true;
        try
        {
            SelectedModelTypeOption = findModelTypeOption(modelType);
        }
        finally
        {
            _isSyncingModelType = false;
        }
    }

    private ModelTypeOption? findModelTypeOption(ModelType modelType)
    {
        return AvailableModelTypeOptions.FirstOrDefault(option => option.Value == modelType);
    }

    private string resolveVae(string? requestedVae)
    {
        if (string.IsNullOrWhiteSpace(requestedVae))
        {
            return "Automatic";
        }

        return ModelResourceHelper.FindMatch(AvailableVaes, requestedVae) ?? "Automatic";
    }

    private string resolveTextEncoder(string? requestedTextEncoder, ModelType modelType, bool fallbackToProfile = false)
    {
        var matchedTextEncoder = ModelResourceHelper.FindMatch(AvailableTextEncoders, requestedTextEncoder);
        var isKreaModel = modelType is ModelType.Krea2Turbo or ModelType.Krea2Raw;

        if (matchedTextEncoder != null && (!isKreaModel || ModelResourceHelper.IsKreaTextEncoder(matchedTextEncoder)))
        {
            return matchedTextEncoder;
        }

        if (fallbackToProfile)
        {
            return ModelResourceHelper.FindMatch(AvailableTextEncoders, GenerationProfile.GetDefault(modelType).DefaultTextEncoder) ?? "None";
        }

        return "None";
    }

    private IModelViewModel? findModelForType(ModelType modelType)
    {
        if (AvailableModelValues.Count == 0)
        {
            return modelType is ModelType.ZImageTurbo or ModelType.Flux or ModelType.Krea2Turbo or ModelType.Krea2Raw
                ? null
                : Model;
        }

        return AvailableModelValues.FirstOrDefault(model =>
            resolveDetectedModelType(model) == modelType);
    }

    private static ModelType? resolveDetectedModelType(IModelViewModel? model)
    {
        if (model == null)
        {
            return null;
        }

        if (model.DetectedModelType.HasValue)
        {
            return model.DetectedModelType.Value;
        }

        return ModelTypeHelper.TryInferFromModelIdentity(model.Key, model.DisplayName, out var inferred)
            ? inferred
            : null;
    }

    private static string formatSeedForDisplay(long seed)
    {
        return seed < 0 ? string.Empty : seed.ToString();
    }

    private static int parseClampedBatchValue(string? value)
    {
        return int.TryParse(value, out var parsed) ? Math.Clamp(parsed, 1, 9) : 1;
    }

    private static bool tryParseDouble(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        var parsed = double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out value) ||
                     double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out value);

        if (!parsed || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        return true;
    }

    private bool tryGetPreference(string key, string defaultValue, out string value)
    {
        if (_preferences.ContainsKey(key))
        {
            value = _preferences.Get(key, defaultValue);
            return true;
        }

        value = defaultValue;
        return false;
    }

    private static bool usesAuxiliaryModelResources(ModelType modelType)
    {
        return modelType is not ModelType.SD15 and not ModelType.SDXL;
    }

    private void restoreKeptModelSettings(IModelViewModel? currentModel)
    {
        _settings.Model = currentModel;
        _settings.ModelType = _initialModelType;
        _settings.IsModelTypeUserOverride = _initialIsModelTypeUserOverride;
        _settings.Vae = _initialVae;
        _settings.TextEncoder = _initialTextEncoder;

        if (currentModel != null && !string.IsNullOrEmpty(currentModel.Key))
        {
            var savedCheckpoint = _checkpointSettingsService.Load(currentModel.Key);
            if (savedCheckpoint != null)
            {
                savedCheckpoint.ApplyTo(_settings);
                return;
            }
        }

        if (_initialSettings != null)
        {
            _settings.Steps = _initialSettings.Steps;
            _settings.GuidanceScale = _initialSettings.GuidanceScale;
            _settings.DistilledCfgScale = _initialSettings.DistilledCfgScale;
            _settings.Width = _initialSettings.Width;
            _settings.Height = _initialSettings.Height;
            _settings.BatchCount = _initialSettings.BatchCount;
            _settings.BatchSize = _initialSettings.BatchSize;
            _settings.EnableTiling = _initialSettings.EnableTiling;
            _settings.Sampler = _initialSettings.Sampler;
            _settings.Scheduler = _initialSettings.Scheduler;
        }
    }

    private string? resolveSampler(string? requestedSampler, string? fallbackSampler = null)
    {
        if (AvailableSamplerValues.Count == 0)
        {
            return requestedSampler;
        }

        return ComfyUiSamplingHelper.FindSampler(AvailableSamplerValues, requestedSampler)
            ?? (fallbackSampler != null ? ComfyUiSamplingHelper.FindSampler(AvailableSamplerValues, fallbackSampler) : null)
            ?? AvailableSamplerValues[0];
    }

    private string? resolveScheduler(string? requestedScheduler, string? fallbackScheduler = null)
    {
        if (AvailableSchedulers.Count == 0)
        {
            return requestedScheduler;
        }

        return ComfyUiSamplingHelper.FindScheduler(AvailableSchedulers, requestedScheduler)
            ?? (fallbackScheduler != null ? ComfyUiSamplingHelper.FindScheduler(AvailableSchedulers, fallbackScheduler) : null)
            ?? AvailableSchedulers[0];
    }

    private void setPreference(string key, string value)
    {
        _preferences.Set(key, value);
    }

    private void removePreference(string key)
    {
        _preferences.Remove(key);
    }
}

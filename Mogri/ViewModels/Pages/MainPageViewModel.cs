using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using CommunityToolkit.Mvvm.Input;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Models;
using System.Collections.ObjectModel;
using SkiaSharp.Views.Maui.Controls;
using Mogri.Enums;
using Mogri.Helpers;

namespace Mogri.ViewModels;

public partial class MainPageViewModel : PageViewModel, IMainPageViewModel
{
    const string _defaultPrompt = "Photo of a lone tree on a hill, golden hour";
    private const int SingleResultDisplayMaxDimension = 1024;
    private const int BatchResultDisplayMaxDimension = 640;
    private const int MaxConcurrentResultDecodes = 3;

#if ANDROID
    private static bool _notificationPermissionRequested;
#endif

    private readonly IFileService _fileService;
    private readonly IImageGenerationCoordinator _stableDiffusionService;
    private readonly IGenerationTaskCoordinator _generationTaskCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly IImageService _imageService;
    private readonly IPopupService _popupService;
    private readonly ICheckpointSettingsService _checkpointSettingsService;
    private readonly IAnimationService _animationService;
    private readonly IToastService _toastService;
    private readonly IHapticsService _hapticsService;
    private readonly IBackendConnectionSettingsService _connectionSettingsService;
    private readonly IDeviceDisplay? _deviceDisplay;

    private PromptSettings _settings = new();
    private string? _resizedInitImage;
    private string? _resizedMaskImage;
    private bool _initImageNeedsResize = true;
    private bool _forceReinitialize;
    private bool _hasAttemptedConnection;
    private bool _isConnectionConfigured = true;
    private bool _lastInitShowedErrorAlert;
    private bool _isCurrentSourceFromCanvasSnip;
    private bool _lastGenerationFromCanvasSnip;
    private float _targetProgress = 0;

    [ObservableProperty]
    public partial bool HasInitImage { get; set; }

    [ObservableProperty]
    public partial string? Prompt { get; set; } = _defaultPrompt;

    [ObservableProperty]
    public partial string? NegativePrompt { get; set; }

    [ObservableProperty]
    public partial float Progress { get; set; }

    [ObservableProperty]
    public partial bool ServerConnected { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCancelButton))]
    public partial bool IsGenerating { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowCancelButton))]
    public partial BackendCapabilities CurrentCapabilities { get; set; } = BackendCapabilities.None;

    public bool ShowCancelButton => IsGenerating && CurrentCapabilities.SupportsCancellation;

    [ObservableProperty]
    public partial string ActiveBackendName { get; set; } = Constants.BackendNames.SdForgeNeo;

    [ObservableProperty]
    public partial string ModelChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasModelChip { get; set; }

    [ObservableProperty]
    public partial string SizeChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSizeChip { get; set; }

    [ObservableProperty]
    public partial string SourceChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSourceChip { get; set; }

    [ObservableProperty]
    public partial string StylesChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasStylesChip { get; set; }

    [ObservableProperty]
    public partial string LorasChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasLorasChip { get; set; }

    [ObservableProperty]
    public partial string SeedChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSeedChip { get; set; }

    [ObservableProperty]
    public partial string UpscaleChipText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasUpscaleChip { get; set; }

    [ObservableProperty]
    public partial bool ShowDisconnectedBanner { get; set; }

    [ObservableProperty]
    public partial string DisconnectedBannerMessage { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ObservableCollection<IResultItemViewModel> Results { get; set; } = new();

    public MainPageViewModel(
        IFileService fileService,
        IImageGenerationCoordinator stableDiffusionService,
        IGenerationTaskCoordinator generationTaskCoordinator,
        IServiceProvider serviceProvider,
        IImageService imageService,
        IPopupService popupService,
        ICheckpointSettingsService checkpointSettingsService,
        IAnimationService animationService,
        IToastService toastService,
        IHapticsService hapticsService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator,
        IBackendConnectionSettingsService connectionSettingsService,
        IDeviceDisplay? deviceDisplay = null) : base(loadingCoordinator, navigationService)
    {
        _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
        _stableDiffusionService = stableDiffusionService ?? throw new ArgumentNullException(nameof(stableDiffusionService));
        _generationTaskCoordinator = generationTaskCoordinator ?? throw new ArgumentNullException(nameof(generationTaskCoordinator));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _checkpointSettingsService = checkpointSettingsService ?? throw new ArgumentNullException(nameof(checkpointSettingsService));
        _animationService = animationService ?? throw new ArgumentNullException(nameof(animationService));
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
        _hapticsService = hapticsService ?? throw new ArgumentNullException(nameof(hapticsService));
        _connectionSettingsService = connectionSettingsService ?? throw new ArgumentNullException(nameof(connectionSettingsService));
        _deviceDisplay = deviceDisplay;

        refreshStatusSummary();
    }

    public override async Task OnNavigatedToAsync()
    {
        _generationTaskCoordinator.ProgressChanged += onGenerationProgressChanged;
        _generationTaskCoordinator.Completed += onGenerationCompleted;

        await base.OnNavigatedToAsync();

        if (_generationTaskCoordinator.IsRunning)
        {
            IsGenerating = true;
        }
        else if (_generationTaskCoordinator.LastResult != null)
        {
            // Process the result that completed while we were away
            onGenerationCompleted(this, _generationTaskCoordinator.LastResult);
        }

        await initializeStableDiffusionService();
        refreshStatusSummary();
    }

    public override async Task OnNavigatedFromAsync()
    {
        _generationTaskCoordinator.ProgressChanged -= onGenerationProgressChanged;
        _generationTaskCoordinator.Completed -= onGenerationCompleted;

        await base.OnNavigatedFromAsync();
    }

    private enum InitializeResult
    {
        Failed,
        AlreadyInitialized,
        FreshlyInitialized
    }

    private async Task<InitializeResult> initializeStableDiffusionService()
    {
        _lastInitShowedErrorAlert = false;

        var selectedBackend = getSelectedBackendName();
        var backendChanged = !string.Equals(ActiveBackendName, selectedBackend, StringComparison.Ordinal);
        ActiveBackendName = selectedBackend;

        try
        {
            _isConnectionConfigured = await _connectionSettingsService.HasConfiguredConnectionAsync(selectedBackend);
            if (!_isConnectionConfigured)
            {
                _forceReinitialize = false;
                _stableDiffusionService.ResetActiveBackend();
                ServerConnected = false;
                CurrentCapabilities = BackendCapabilities.None;
                _hasAttemptedConnection = true;
                if (backendChanged)
                {
                    _settings.Model = null;
                }

                refreshStatusSummary();
                return InitializeResult.Failed;
            }

            if (_stableDiffusionService.Initialized && !_forceReinitialize && !backendChanged)
            {
                ServerConnected = true;
                CurrentCapabilities = _stableDiffusionService.Capabilities;
                _hasAttemptedConnection = true;
                refreshStatusSummary();
                return InitializeResult.AlreadyInitialized;
            }

            _forceReinitialize = false;
            if (backendChanged)
            {
                _settings.Model = null;
            }

            await LoadingCoordinator.ShowAsync("Connecting...");

            await _stableDiffusionService.InitializeAsync();

            if (!_stableDiffusionService.Initialized)
            {
                ServerConnected = false;
                CurrentCapabilities = BackendCapabilities.None;
                return InitializeResult.Failed;
            }

            var currentModelType = await _stableDiffusionService.GetCurrentModelTypeAsync();
            _settings.ModelType = currentModelType;
            var profile = GenerationProfile.GetDefault(currentModelType);

            var selectedModel = await _stableDiffusionService.GetSelectedModelAsync();
            _settings.Model = selectedModel;

            CheckpointSettings? persistedSettings = null;
            if (selectedModel != null && !string.IsNullOrEmpty(selectedModel.Key))
            {
                persistedSettings = _checkpointSettingsService.Load(selectedModel.Key);
            }

            if (persistedSettings != null)
            {
                persistedSettings.ApplyTo(_settings);
            }
            else
            {
                _settings.Steps = profile.DefaultSteps;
                _settings.GuidanceScale = profile.DefaultCfg;
                _settings.DistilledCfgScale = profile.DefaultDistilledCfg;
                _settings.Width = profile.DefaultWidth;
                _settings.Height = profile.DefaultHeight;
                _settings.Sampler = profile.DefaultSampler;
                _settings.Scheduler = profile.DefaultScheduler;
                _settings.Vae = profile.DefaultVae;
                _settings.TextEncoder = profile.DefaultTextEncoder;
                _settings.TextEncoderSecondary = profile.DefaultTextEncoderSecondary;
            }

            var samplers = await _stableDiffusionService.GetSamplersAsync();
            var currentSampler = _settings.Sampler;

            if (samplers != null && samplers.Any())
            {
                if (!string.IsNullOrEmpty(currentSampler) && samplers.ContainsKey(currentSampler))
                {
                    _settings.Sampler = currentSampler;
                }
                else if (samplers.ContainsKey(profile.DefaultSampler))
                {
                    _settings.Sampler = profile.DefaultSampler;
                }
                else
                {
                    _settings.Sampler = samplers.FirstOrDefault().Key ?? "Euler";
                }
            }
            else
            {
                _settings.Sampler = profile.DefaultSampler;
            }

            var schedulers = await _stableDiffusionService.GetSchedulersAsync();
            var currentScheduler = _settings.Scheduler;

            if (schedulers != null && schedulers.Any())
            {
                if (!string.IsNullOrEmpty(currentScheduler) && schedulers.Contains(currentScheduler))
                {
                    _settings.Scheduler = currentScheduler;
                }
                else if (!string.IsNullOrEmpty(profile.DefaultScheduler) && schedulers.Contains(profile.DefaultScheduler))
                {
                    _settings.Scheduler = profile.DefaultScheduler;
                }
                else
                {
                    _settings.Scheduler = schedulers.FirstOrDefault();
                }
            }
            else
            {
                _settings.Scheduler = profile.DefaultScheduler;
            }

            var vaes = await _stableDiffusionService.GetVaesAsync();
            var currentVae = _settings.Vae;

            if (vaes != null && vaes.Any())
            {
                var currentVaeMatch = ModelResourceHelper.FindMatch(vaes, currentVae);
                if (currentVaeMatch != null)
                {
                    _settings.Vae = currentVaeMatch;
                }
                else if (!string.IsNullOrEmpty(profile.DefaultVae))
                {
                    _settings.Vae = ModelResourceHelper.FindMatch(vaes, profile.DefaultVae)
                        ?? vaes.FirstOrDefault();
                }
                else
                {
                    _settings.Vae = vaes.FirstOrDefault();
                }
            }

            var textEncoders = await _stableDiffusionService.GetTextEncodersAsync();
            var currentTextEncoder = _settings.TextEncoder;

            if (textEncoders != null && textEncoders.Any())
            {
                var currentTextEncoderMatch = ModelResourceHelper.FindMatch(textEncoders, currentTextEncoder);
                var isKreaModel = _settings.ModelType is ModelType.Krea2Turbo or ModelType.Krea2Raw;
                if (currentTextEncoderMatch != null &&
                    (!isKreaModel || ModelResourceHelper.IsKreaTextEncoder(currentTextEncoderMatch)))
                {
                    _settings.TextEncoder = currentTextEncoderMatch;
                }
                else if (!string.IsNullOrEmpty(profile.DefaultTextEncoder))
                {
                    _settings.TextEncoder = ModelResourceHelper.FindMatch(textEncoders, profile.DefaultTextEncoder)
                        ?? textEncoders.FirstOrDefault();
                }
                else
                {
                    _settings.TextEncoder = textEncoders.FirstOrDefault();
                }
            }
            ServerConnected = true;
            CurrentCapabilities = _stableDiffusionService.Capabilities;
            return InitializeResult.FreshlyInitialized;
        }
        catch (Exception ex)
        {
            _lastInitShowedErrorAlert = true;
            await _popupService.DisplayErrorAsync(
                ex,
                "Unable to connect to the configured server. Check your App Settings and network connection, then try again.",
                "Connection Error");

            ServerConnected = false;
            CurrentCapabilities = BackendCapabilities.None;
            return InitializeResult.Failed;
        }
        finally
        {
            _hasAttemptedConnection = true;
            refreshStatusSummary();
            await LoadingCoordinator.HideAsync();
        }
    }

    [RelayCommand]
    private async Task Create()
    {
        if (_generationTaskCoordinator.IsRunning)
        {
            await _popupService.DisplayAlertAsync(
                "Generation in progress",
                "An image generation is already running. Please wait for it to finish or cancel it.",
                "OK");
            return;
        }

#if ANDROID
        if (OperatingSystem.IsAndroidVersionAtLeast(33) && !_notificationPermissionRequested)
        {
            _notificationPermissionRequested = true;

            try
            {
                var status = await Permissions.CheckStatusAsync<Permissions.PostNotifications>();
                if (status == PermissionStatus.Granted)
                {
                    Preferences.Default.Remove("NotificationPermissionDenied");
                }
                else
                {
                    var hasPreviouslyDenied = Preferences.Default.Get("NotificationPermissionDenied", false);
                    if (hasPreviouslyDenied)
                    {
                        await _toastService.ShowAsync("Enable notifications for background progress updates");
                    }
                    else
                    {
                        status = await Permissions.RequestAsync<Permissions.PostNotifications>();
                        if (status != PermissionStatus.Granted)
                        {
                            Preferences.Default.Set("NotificationPermissionDenied", true);
                            await _popupService.DisplayAlertAsync(
                                "Notification Permission Denied",
                                "Background generation notifications will not appear.",
                                "OK");
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error requesting notification permission: {ex}");
            }
        }
#endif

        var selectedBackend = getSelectedBackendName();
        ActiveBackendName = selectedBackend;
        if (!await _connectionSettingsService.HasConfiguredConnectionAsync(selectedBackend))
        {
            _stableDiffusionService.ResetActiveBackend();
            _isConnectionConfigured = false;
            _hasAttemptedConnection = true;
            ServerConnected = false;
            CurrentCapabilities = BackendCapabilities.None;
            refreshStatusSummary();

            var openSettings = BackendConnectionHelper.IsComfyCloudBackend(selectedBackend)
                ? await _popupService.DisplayAlertAsync(
                    "No API key",
                    "There is no Comfy Cloud API key configured. Please set the API key in app settings and try again.",
                    "App Settings",
                    "Cancel")
                : await _popupService.DisplayAlertAsync(
                    "No server URL",
                    "There is no server URL configured. Please set the server URL in app settings and try again.",
                    "App Settings",
                    "Cancel");

            if (openSettings)
            {
                await ShowAppSettings();
            }

            return;
        }

        _isConnectionConfigured = true;

        var initResult = await initializeStableDiffusionService();
        if (initResult == InitializeResult.Failed)
        {
            if (!_lastInitShowedErrorAlert)
            {
                await ShowConnectivityStatus();
            }

            return;
        }

        if (initResult == InitializeResult.AlreadyInitialized && !await _stableDiffusionService.CheckServerAsync())
        {
            ServerConnected = false;
            refreshStatusSummary();

            await _popupService.DisplayAlertAsync(
                "Connection Problems",
                "Unable to connect to the server. Please verify your connectivity and try again.",
                "OK");

            return;
        }

        setKeepScreenOn(true);

        try
        {
            IsGenerating = true;
            Progress = 0;
            var previousResults = Results;
            Results = [];
            disposeResultItems(previousResults);

            var settings = _settings.Clone();
            if (settings == null)
            {
                return;
            }

            var expectedImageCount = settings.GetExpectedImageCount(_stableDiffusionService.Capabilities);
            _lastGenerationFromCanvasSnip = HasInitImage && _isCurrentSourceFromCanvasSnip;
            for (var i = 0; i < expectedImageCount; i++)
            {
                var resultItem = _serviceProvider.GetService<IResultItemViewModel>();
                if (resultItem == null)
                {
                    continue;
                }

                resultItem.ParentCollection = Results;
                resultItem.IsFromCanvasSnip = _lastGenerationFromCanvasSnip;
                resultItem.ApplyQueryParamsFromResultItemCommand = new RelayCommand<IDictionary<string, object>>(ApplyQueryAttributes);

                Results.Add(resultItem);
            }

            if (HasInitImage && settings.FitClientSide)
            {
                if (_initImageNeedsResize)
                {
                    var initImageResult = await GetResizedImageStringFromSettingsAsync(settings, settings.InitImage ?? string.Empty, filterImage: true);
                    if (!string.IsNullOrEmpty(initImageResult.ImageString))
                    {
                        settings.InitImage = initImageResult.ImageString;

                        _resizedInitImage = initImageResult.ImageString;
                        _initImageNeedsResize = false;
                    }

                    if (!string.IsNullOrEmpty(settings.Mask))
                    {
                        var maskImageResult = await GetResizedImageStringFromWidthAndHeightAsync(initImageResult.ActualWidth, initImageResult.ActualHeight, settings.Mask, true, true);
                        if (!string.IsNullOrEmpty(maskImageResult.ImageString))
                        {
                            settings.Mask = maskImageResult.ImageString;

                            _resizedMaskImage = maskImageResult.ImageString;
                        }
                    }
                }
                else
                {
                    settings.InitImage = _resizedInitImage;
                    settings.Mask = _resizedMaskImage;
                }
            }

            settings.Prompt = string.IsNullOrEmpty(settings.Prompt) ? _defaultPrompt : settings.Prompt;

            var request = new GenerationTaskRequest
            {
                Settings = settings,
                TotalExpectedImages = expectedImageCount,
                SanitizedPrompt = FileNameHelper.SanitizePrompt(settings.Prompt)
            };

            if (_settings.Model != null && !string.IsNullOrEmpty(_settings.Model.Key))
            {
                var checkpointSettings = CheckpointSettings.FromPromptSettings(_settings);
                _checkpointSettingsService.Save(_settings.Model.Key, checkpointSettings);
            }

            await _generationTaskCoordinator.StartAsync(request);
        }
        catch (Exception e)
        {
            foreach (var resultItem in Results)
            {
                if (resultItem.IsLoading)
                {
                    resultItem.IsLoading = false;
                    resultItem.Failed = true;
                }
            }

            await _popupService.DisplayErrorAsync(e, "Unable to start image generation. Please try again.");
            IsGenerating = false;
            setKeepScreenOn(false);
        }
    }

    private void onGenerationProgressChanged(object? sender, float progress)
    {
        reportProgress(progress);
    }

    private async void onGenerationCompleted(object? sender, GenerationTaskResult result)
    {
        try
        {
            try
            {
                // If we were backgrounded and the collection was cleared, rebuild placeholders
                if (Results.Count == 0 && result.Images.Count > 0)
                {
                    for (var i = 0; i < result.Images.Count; i++)
                    {
                        var resultItem = _serviceProvider.GetService<IResultItemViewModel>();
                        if (resultItem != null)
                        {
                            resultItem.ParentCollection = Results;
                            resultItem.IsFromCanvasSnip = _lastGenerationFromCanvasSnip;
                            resultItem.ApplyQueryParamsFromResultItemCommand = new RelayCommand<IDictionary<string, object>>(ApplyQueryAttributes);
                            Results.Add(resultItem);
                        }
                    }
                }

                var wasCancelled = !result.Success && string.Equals(result.ErrorMessage, "Generation cancelled.", StringComparison.Ordinal);

                if (result.Success)
                {
                    var maxDimension = result.Images.Count > 1
                        ? BatchResultDisplayMaxDimension
                        : SingleResultDisplayMaxDimension;
                    var pendingLoads = new List<(IResultItemViewModel Item, string InternalUri)>(result.Images.Count);

                    foreach (var image in result.Images)
                    {
                        var resultItem = Results.FirstOrDefault(r => r.ApiResponse == null);
                        if (resultItem != null)
                        {
                            resultItem.ApiResponse = image.Response;
                            resultItem.Settings = image.Settings;
                            resultItem.InternalUri = image.InternalUri;
                            pendingLoads.Add((resultItem, image.InternalUri));
                        }
                    }

                    using var decodeThrottle = new SemaphoreSlim(MaxConcurrentResultDecodes, MaxConcurrentResultDecodes);
                    var loadTasks = pendingLoads.Select(async entry =>
                    {
                        await decodeThrottle.WaitAsync();
                        try
                        {
                            await retrieveResultImageAsync(entry.Item, entry.InternalUri, maxDimension);
                        }
                        catch (Exception ex)
                        {
                            System.Diagnostics.Debug.WriteLine($"Error retrieving result image '{entry.InternalUri}': {ex}");
                            entry.Item.IsLoading = false;
                            entry.Item.Failed = true;
                        }
                        finally
                        {
                            decodeThrottle.Release();
                        }
                    });

                    await Task.WhenAll(loadTasks);
                }
                else if (!wasCancelled)
                {
                    var userError = !string.IsNullOrWhiteSpace(result.ErrorTitle) && !string.IsNullOrWhiteSpace(result.ErrorMessage)
                        ? new UserErrorMessage(result.ErrorTitle, result.ErrorMessage, result.ErrorDetails)
                        : UserErrorMessageHelper.FromErrorMessage(result.ErrorMessage, "Image generation failed.");

                    await _popupService.DisplayErrorAsync(userError);
                }

                if (wasCancelled)
                {
                    var pendingItems = Results.Where(item => item.IsLoading).ToList();
                    foreach (var pendingItem in pendingItems)
                    {
                        Results.Remove(pendingItem);
                    }
                }
                else
                {
                    // Any remaining results that weren't set have failed
                    foreach (var resultItem in Results)
                    {
                        if (resultItem.IsLoading)
                        {
                            resultItem.IsLoading = false;
                            resultItem.Failed = true;
                        }
                    }
                }

                vibrate(HapticType.LongPress);
            }
            finally
            {
                IsGenerating = false;
                setKeepScreenOn(false);
                _generationTaskCoordinator.ClearLastResult();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error handling generation completion: {ex}");
        }
    }

    private void reportProgress(float progress)
    {
        _targetProgress = progress;

        _animationService.AnimateProgress(Progress, _targetProgress, value => Progress = value);
    }

    private Task<(string ImageString, int ActualWidth, int ActualHeight)> GetResizedImageStringFromSettingsAsync(PromptSettings settings, string sourceImageString, bool forceExactSize = false, bool filterImage = false)
    {
        if (string.IsNullOrEmpty(sourceImageString) ||
            !settings.FitClientSide)
        {
            return Task.FromResult((string.Empty, 0, 0));
        }

        return GetResizedImageStringFromWidthAndHeightAsync((int)settings.Width, (int)settings.Height, sourceImageString, forceExactSize, filterImage);
    }

    private Task<(string ImageString, int ActualWidth, int ActualHeight)> GetResizedImageStringFromWidthAndHeightAsync(int width, int height, string sourceImageString, bool forceExactSize = false, bool filterImage = false)
    {
        if (string.IsNullOrEmpty(sourceImageString))
        {
            return Task.FromResult((string.Empty, 0, 0));
        }

        return Task.Run(async () =>
        {
            using var stream = await _imageService.GetStreamFromContentTypeStringAsync(sourceImageString, CancellationToken.None);
            var result = _imageService.GetResizedImageStreamBytes(stream, width, height, forceExactSize, filterImage);
            if (result.Bytes == null ||
                result.Bytes.Length == 0)
            {
                return (string.Empty, 0, 0);
            }

            var imageString = Convert.ToBase64String(result.Bytes);

            return (string.Format(Constants.ImageDataFormat, "image/png", imageString), result.ActualWidth, result.ActualHeight);
        });
    }

    private async Task retrieveResultImageAsync(IResultItemViewModel result, string internalUri, int maxDimension)
    {
        var bitmap = await Task.Run(async () =>
        {
            using var fileStream = await _fileService.GetFileStreamFromInternalStorageAsync(internalUri);
            if (fileStream == null)
            {
                return null;
            }

            var decoded = _imageService.GetSkBitmapFromStream(fileStream);
            if (decoded == null)
            {
                return null;
            }

            var resized = _imageService.GetResizedSKBitmap(decoded, maxDimension, maxDimension, filterImage: true, onlyIfLarger: true);
            if (resized == null)
            {
                decoded.Dispose();
                return null;
            }

            if (!ReferenceEquals(resized, decoded))
            {
                decoded.Dispose();
            }

            return resized;
        });

        if (bitmap == null)
        {
            result.IsLoading = false;
            result.Failed = true;
            return;
        }

        result.ImageSource = new SKBitmapImageSource
        {
            Bitmap = bitmap
        };
        result.IsLoading = false;
    }

    private static void disposeResultItems(IEnumerable<IResultItemViewModel>? items)
    {
        if (items == null)
        {
            return;
        }

        foreach (var item in items)
        {
            if (item.ImageSource is SKBitmapImageSource { Bitmap: { } bitmap })
            {
                item.ImageSource = null!;
                bitmap.Dispose();
            }
        }
    }

    [RelayCommand]
    private async Task ShowAppSettings()
    {
        await NavigationService.GoToAsync("AppSettingsPage");
    }

    [RelayCommand]
    private async Task ShowHistory()
    {
        await NavigationService.GoToAsync("HistoryPage");
    }

    [RelayCommand]
    private async Task Cancel()
    {
        try
        {
            await _generationTaskCoordinator.CancelAsync();
        }
        catch
        {
            // Ignore
        }
    }

    [RelayCommand]
    private async Task ShowImageToImageSettings()
    {
        var parameters = new Dictionary<string, object> { { NavigationParams.PromptSettings, _settings } };

        await NavigationService.GoToAsync("ImageToImageSettingsPage", parameters);
    }

    [RelayCommand]
    private async Task ShowPromptPage()
    {
        var parameters = new Dictionary<string, object> {
            { NavigationParams.PromptPlaceholder, _defaultPrompt },
            { NavigationParams.PromptSettings, _settings },
        };

        await NavigationService.GoToAsync("PromptPage", parameters);
    }

    [RelayCommand]
    private async Task ShowPromptSettings()
    {
        if (!_stableDiffusionService.Initialized)
        {
            if (await initializeStableDiffusionService() == InitializeResult.Failed)
            {
                if (!_lastInitShowedErrorAlert)
                {
                    await ShowConnectivityStatus();
                }

                return;
            }
        }

        var parameters = new Dictionary<string, object> { { NavigationParams.PromptSettings, _settings } };

        await NavigationService.GoToAsync("GenerationSettingsPage", parameters);
    }


    [RelayCommand]
    private async Task RetryConnection()
    {
        _forceReinitialize = true;
        await initializeStableDiffusionService();
    }

    [RelayCommand]
    private void ClearSourceImage()
    {
        _settings.InitImage = null;
        _settings.InitImageThumbnail = null;
        _settings.Mask = null;
        _resizedInitImage = null;
        _resizedMaskImage = null;
        _isCurrentSourceFromCanvasSnip = false;
        updateHasInitImage();
        refreshStatusSummary();
    }

    [RelayCommand]
    private void ClearSeed()
    {
        _settings.Seed = -1;
        refreshStatusSummary();
    }

    [RelayCommand]
    private async Task ShowConnectivityStatus()
    {
        if (ServerConnected)
        {
            await _popupService.DisplayAlertAsync("Connection Status", $"Connected to {ActiveBackendName}.", "OK");
            return;
        }

        var action = await _popupService.DisplayActionSheetAsync(
            $"Not connected to {ActiveBackendName}",
            "Cancel",
            null,
            "Retry",
            "App Settings");

        if (action == "Retry")
        {
            await RetryConnection();
        }
        else if (action == "App Settings")
        {
            await ShowAppSettings();
        }
    }

    [RelayCommand]
    private Task NavigateToAboutPage()
    {
        return NavigationService.GoToAsync("AboutPage");
    }

    public override async void ApplyQueryAttributes(IDictionary<string, object>? query)
    {
        if (query == null)
        {
            return;
        }

        try
        {
            if (query.ContainsKey(NavigationParams.ForceReinitialize))
            {
                _forceReinitialize = true;
            }

            Dictionary<string, object>? pendingCanvasParameters = null;
            string? pendingResolutionUndoMessage = null;
            string? pendingResolutionToastMessage = null;
            double? undoPreviousWidth = null;
            double? undoPreviousHeight = null;
            double? undoTargetWidth = null;
            double? undoTargetHeight = null;
            PromptSettings? undoSettingsRef = null;
            string? pendingShareUri = null;
            string pendingShareContentType = "image/png";

            if (query.TryGetValue(NavigationParams.PromptSettings, out var promptSettings) &&
                promptSettings is PromptSettings settings)
            {
                // Validate that the model/resources exist in the current backend
                _ = validateSettingsResourcesAsync(settings);

                var previousInitImage = _settings?.InitImage;
                _settings = settings;
                if (_settings.Model != null && !string.IsNullOrEmpty(_settings.Model.Key))
                {
                    var checkpointSettings = CheckpointSettings.FromPromptSettings(_settings);
                    _checkpointSettingsService.Save(_settings.Model.Key, checkpointSettings);
                }

                Prompt = string.IsNullOrEmpty(settings.Prompt) ? _defaultPrompt : settings.Prompt;
                NegativePrompt = settings.NegativePrompt;

                if (string.IsNullOrEmpty(settings.InitImage) ||
                    !string.Equals(previousInitImage, settings.InitImage, StringComparison.Ordinal))
                {
                    _isCurrentSourceFromCanvasSnip = false;
                }

                updateHasInitImage();
            }

            if (query.TryGetValue(NavigationParams.InitImgString, out var initImageParam))
            {
                _settings.InitImage = initImageParam as string;
                _resizedInitImage = null;
                _settings.Mask = null;
                _resizedMaskImage = null;
                _isCurrentSourceFromCanvasSnip = query.TryGetValue(NavigationParams.IsBoundingBoxSnip, out var isSnipObj) && isSnipObj is true;

                if (query.TryGetValue(NavigationParams.InitImgThumbnail, out var initImageThumbnailParam))
                {
                    _settings.InitImageThumbnail = initImageThumbnailParam as string;
                }
                else
                {
                    _settings.InitImageThumbnail = null;
                }

                updateHasInitImage();
            }

            if (query.TryGetValue(NavigationParams.MaskImgString, out var maskImageParam))
            {
                _settings.Mask = maskImageParam as string;

                updateHasInitImage();
            }

            if (query.TryGetValue(NavigationParams.CanvasImageString, out var canvasImageParam) &&
                canvasImageParam is string imageString)
            {
                pendingCanvasParameters = new Dictionary<string, object>
                {
                    { NavigationParams.CanvasImageString, imageString }
                };

                if (query.TryGetValue(NavigationParams.IsBoundingBoxSnip, out var isSnipObj) && isSnipObj is true)
                {
                    pendingCanvasParameters[NavigationParams.IsBoundingBoxSnip] = true;
                }
            }

            double? requestedWidth = null, requestedHeight = null;

            if (query.TryGetValue(NavigationParams.ImageWidth, out var imageWidthParam))
            {
                if (imageWidthParam is float imageWidthFloat)
                {
                    requestedWidth = imageWidthFloat;
                }
                else if (imageWidthParam is double imageWidthDouble)
                {
                    requestedWidth = imageWidthDouble;
                }
            }

            if (query.TryGetValue(NavigationParams.ImageHeight, out var imageHeightParam))
            {
                if (imageHeightParam is float imageHeightFloat)
                {
                    requestedHeight = imageHeightFloat;
                }
                else if (imageHeightParam is double imageHeightDouble)
                {
                    requestedHeight = imageHeightDouble;
                }
            }

            if (requestedWidth != null && requestedHeight != null)
            {
                if (requestedWidth.Value != _settings.Width ||
                    requestedHeight.Value != _settings.Height)
                {
                    undoPreviousWidth = _settings.Width;
                    undoPreviousHeight = _settings.Height;
                    undoTargetWidth = requestedWidth.Value;
                    undoTargetHeight = requestedHeight.Value;
                    undoSettingsRef = _settings;

                    _settings.Width = undoTargetWidth.Value;
                    _settings.Height = undoTargetHeight.Value;
                    _initImageNeedsResize = true;

                    pendingResolutionUndoMessage = _isCurrentSourceFromCanvasSnip
                        ? $"Section cropped • Resolution set to {undoTargetWidth:F0}×{undoTargetHeight:F0}"
                        : $"Resolution matched to {undoTargetWidth:F0}×{undoTargetHeight:F0}";
                }
                else if (_isCurrentSourceFromCanvasSnip)
                {
                    pendingResolutionToastMessage = "Section cropped and set as source image.";
                }
            }

            if (query.TryGetValue(NavigationParams.Seed, out var seedParam) &&
                seedParam is long seed)
            {
                _settings.BatchSize = 1;
                _settings.BatchCount = 1;
                _settings.Seed = seed;
            }

            if (query.TryGetValue(NavigationParams.AppShareFileUri, out var appShareFileUriParam) &&
                appShareFileUriParam is string imageUri)
            {
                pendingShareUri = imageUri;
                if (query.TryGetValue(NavigationParams.AppShareContentType, out var appShareContentTypeParam) &&
                    appShareContentTypeParam is string shareContentType)
                {
                    pendingShareContentType = shareContentType;
                }
            }

            // Apply all synchronous state updates and clear query before awaiting so async void
            // suspension cannot interleave with OnNavigatedToAsync.
            refreshStatusSummary();
            if (!query.IsReadOnly)
            {
                // Workaround for https://github.com/dotnet/maui/issues/10294
                query.Clear();
            }

            if (pendingCanvasParameters != null)
            {
                await NavigationService.PopToRootAndGoToAsync("///CanvasPageTab", pendingCanvasParameters);
                return;
            }

            if (pendingResolutionUndoMessage != null && undoSettingsRef != null &&
                undoPreviousWidth.HasValue && undoPreviousHeight.HasValue &&
                undoTargetWidth.HasValue && undoTargetHeight.HasValue)
            {
                var capturedSettings = undoSettingsRef;
                var prevW = undoPreviousWidth.Value;
                var prevH = undoPreviousHeight.Value;
                var targetW = undoTargetWidth.Value;
                var targetH = undoTargetHeight.Value;

                await _toastService.ShowActionAsync(
                    pendingResolutionUndoMessage,
                    "Undo",
                    () =>
                    {
                        if (ReferenceEquals(_settings, capturedSettings) &&
                            _settings.Width == targetW &&
                            _settings.Height == targetH)
                        {
                            _settings.Width = prevW;
                            _settings.Height = prevH;
                            _initImageNeedsResize = true;
                            refreshStatusSummary();
                        }

                        return Task.CompletedTask;
                    });
            }
            else if (pendingResolutionToastMessage != null)
            {
                await _toastService.ShowAsync(pendingResolutionToastMessage);
            }

            if (pendingShareUri != null)
            {
                await LoadSharedImage(pendingShareUri, pendingShareContentType);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error applying query attributes: {ex}");

            try
            {
                await _popupService.DisplayErrorAsync(ex, "Unable to open the requested item. Please try again.");
            }
            catch (Exception alertEx)
            {
                System.Diagnostics.Debug.WriteLine($"Error displaying query attribute error alert: {alertEx}");
            }
        }
        finally
        {
            refreshStatusSummary();

            if (!query.IsReadOnly)
            {
                // Workaround for https://github.com/dotnet/maui/issues/10294
                query.Clear();
            }
        }
    }

    private async Task validateSettingsResourcesAsync(PromptSettings settings)
    {
        try 
        {
            // Only validate if we are connected, otherwise getting models/loras might fail or try to init unnecessarily
            if (!_stableDiffusionService.Initialized && !await _stableDiffusionService.CheckServerAsync()) return;

            var messages = new List<string>();
            
            // Validate Model
            if (settings.Model != null)
            {
                var models = await _stableDiffusionService.GetModelsAsync();
                var currentModel = await _stableDiffusionService.GetSelectedModelAsync();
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
                     messages.Add($"Model: {settings.Model.DisplayName}");
                }
            }

            // Validate Loras
            if (settings.Loras != null && settings.Loras.Any())
            {
                var loras = await _stableDiffusionService.GetLorasAsync();
                if (loras != null) 
                {
                    foreach (var lora in settings.Loras)
                    {
                        if (!loras.Any(l => l.Name == lora.Name))
                        {
                            messages.Add($"LoRA: {lora.Name}");
                        }
                    }
                }
            }

            if (messages.Any())
            {
                var list = string.Join("\n", messages);
                await _popupService.DisplayAlertAsync("Missing Resources", 
                    $"The following resources are missing from the current backend:\n\n{list}\n\nGeneration may look different or fail.", 
                    "OK");
            }
        }
        catch(Exception ex)
        {
            Console.WriteLine($"Error validating resources: {ex}");
        }
    }

    private async Task LoadSharedImage(string imageUri, string contentType)
    {
        var useAsSourceImage = !await _popupService.DisplayAlertAsync(
                "Where to?",
                "Would you like to use the image as a source image or put it in the canvas for masking?",
                "Canvas",
                "Source Image");

        if (useAsSourceImage)
        {
            await SetSourceImageFromUri(imageUri, contentType);
        }
        else
        {
            var parameters = new Dictionary<string, object>
            {
                { NavigationParams.AppShareFileUri, imageUri },
                { NavigationParams.AppShareContentType, contentType }
            };

            await NavigationService.GoToAsync("///CanvasPageTab", parameters);
        }
    }

    private async Task SetSourceImageFromUri(string imageUri, string contentType)
    {
        try
        {
            using var stream = await _fileService.GetFileStreamUsingExactUriAsync(imageUri);

            if (stream == null)
            {
                Console.WriteLine("Stream is null");
                throw new FileNotFoundException(imageUri);
            }

            using var memoryStream = new MemoryStream();
            await stream.CopyToAsync(memoryStream);

            var imageBytes = memoryStream.ToArray();
            var imageString = Convert.ToBase64String(imageBytes);

            var formattedImageString = string.Format(Constants.ImageDataFormat, contentType ?? "image/png", imageString);

            _settings.InitImage = formattedImageString;
            _isCurrentSourceFromCanvasSnip = false;

            memoryStream.Seek(0, SeekOrigin.Begin);
            using var bitmap = _imageService.GetSkBitmapFromStream(memoryStream);

            if (bitmap != null)
            {
                _settings.InitImageThumbnail = _imageService.GetThumbnailString(bitmap, contentType ?? "image/png");
            }
        }
        catch
        {
            await _toastService.ShowAsync("Unable to load requested image. Please try again.");
            return;
        }
        finally
        {
            updateHasInitImage();
            refreshStatusSummary();
        }
    }

    private void updateHasInitImage()
    {
        HasInitImage = !string.IsNullOrEmpty(_settings?.InitImage);
        _initImageNeedsResize = true;
    }

    private string getSelectedBackendName()
    {
        var selectedBackend = _connectionSettingsService.GetSelectedBackend(Constants.BackendNames.SdForgeNeo);
        return string.IsNullOrWhiteSpace(selectedBackend)
            ? Constants.BackendNames.SdForgeNeo
            : selectedBackend;
    }

    private void refreshStatusSummary()
    {
        ActiveBackendName = getSelectedBackendName();
        ModelChipText = MainPageStatusHelper.FormatModelChipName(_settings.Model?.DisplayName, _settings.Model?.Key);
        HasModelChip = !string.IsNullOrEmpty(ModelChipText);
        SizeChipText = MainPageStatusHelper.FormatSizeChip(_settings.Width, _settings.Height);
        HasSizeChip = !string.IsNullOrEmpty(SizeChipText);
        SourceChipText = MainPageStatusHelper.FormatSourceChip(HasInitImage, !string.IsNullOrEmpty(_settings.Mask));
        HasSourceChip = !string.IsNullOrEmpty(SourceChipText);
        StylesChipText = MainPageStatusHelper.FormatStylesChip(_settings.PromptStyles?.Count ?? 0);
        HasStylesChip = !string.IsNullOrEmpty(StylesChipText);
        LorasChipText = MainPageStatusHelper.FormatLorasChip(_settings.Loras?.Count ?? 0);
        HasLorasChip = !string.IsNullOrEmpty(LorasChipText);
        SeedChipText = MainPageStatusHelper.FormatSeedChip(_settings.Seed);
        HasSeedChip = !string.IsNullOrEmpty(SeedChipText);
        UpscaleChipText = MainPageStatusHelper.FormatUpscaleChip(_settings.EnableUpscaling, CurrentCapabilities, _settings.UpscaleLevel);
        HasUpscaleChip = !string.IsNullOrEmpty(UpscaleChipText);
        ShowDisconnectedBanner = !ServerConnected && _hasAttemptedConnection;
        DisconnectedBannerMessage = !_isConnectionConfigured
            ? BackendConnectionHelper.IsComfyCloudBackend(ActiveBackendName)
                ? "No Comfy Cloud API key configured."
                : $"No server URL configured for {ActiveBackendName}."
            : $"Not connected to {ActiveBackendName}.";
    }

    private void vibrate(HapticType type)
    {
        _hapticsService.Perform(type);
    }

    private void setKeepScreenOn(bool keepScreenOn)
    {
        (_deviceDisplay ?? DeviceDisplay.Current).KeepScreenOn = keepScreenOn;
    }

}
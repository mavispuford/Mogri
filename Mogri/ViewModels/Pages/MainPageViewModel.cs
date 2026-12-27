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

    private readonly IFileService _fileService;
    private readonly IGenerationWorkflowCoordinator _generationWorkflowCoordinator;
    private readonly IGenerationTaskCoordinator _generationTaskCoordinator;
    private readonly IServiceProvider _serviceProvider;
    private readonly IImageService _imageService;
    private readonly IPopupService _popupService;
    private readonly IAnimationService _animationService;
    private readonly IToastService _toastService;
    private readonly IHapticsService _hapticsService;
    private readonly IDeviceDisplay _deviceDisplay;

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
    private string _lastInitializedBackendName = string.Empty;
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
        IGenerationWorkflowCoordinator generationWorkflowCoordinator,
        IGenerationTaskCoordinator generationTaskCoordinator,
        IServiceProvider serviceProvider,
        IImageService imageService,
        IPopupService popupService,
        IAnimationService animationService,
        IToastService toastService,
        IHapticsService hapticsService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator,
        IDeviceDisplay deviceDisplay) : base(loadingCoordinator, navigationService)
    {
        _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
        _generationWorkflowCoordinator = generationWorkflowCoordinator ?? throw new ArgumentNullException(nameof(generationWorkflowCoordinator));
        _generationTaskCoordinator = generationTaskCoordinator ?? throw new ArgumentNullException(nameof(generationTaskCoordinator));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _animationService = animationService ?? throw new ArgumentNullException(nameof(animationService));
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
        _hapticsService = hapticsService ?? throw new ArgumentNullException(nameof(hapticsService));
        _deviceDisplay = deviceDisplay ?? throw new ArgumentNullException(nameof(deviceDisplay));

        refreshStatusSummary();
        _lastInitializedBackendName = ActiveBackendName;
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

    private async Task<BackendInitializationStatus> initializeStableDiffusionService()
    {
        _lastInitShowedErrorAlert = false;

        try
        {
            var result = await _generationWorkflowCoordinator.InitializeBackendAsync(new BackendInitializationRequest
            {
                Settings = _settings,
                PreviousBackendName = _lastInitializedBackendName,
                ForceReinitialize = _forceReinitialize
            });

            ActiveBackendName = result.ActiveBackendName;
            _lastInitializedBackendName = result.ActiveBackendName;
            _isConnectionConfigured = result.IsConnectionConfigured;
            CurrentCapabilities = result.Capabilities;

            if (result.Status != BackendInitializationStatus.AlreadyInitialized)
            {
                _forceReinitialize = false;
            }

            ServerConnected = result.Status is BackendInitializationStatus.AlreadyInitialized or BackendInitializationStatus.FreshlyInitialized;
            return result.Status;
        }
        catch (Exception ex)
        {
            ActiveBackendName = _generationWorkflowCoordinator.GetSelectedBackendName();
            _lastInitializedBackendName = ActiveBackendName;
            _isConnectionConfigured = true;
            _forceReinitialize = false;
            _lastInitShowedErrorAlert = true;
            await _popupService.DisplayErrorAsync(
                ex,
                "Unable to connect to the configured server. Check your App Settings and network connection, then try again.",
                "Connection Error");

            ServerConnected = false;
            CurrentCapabilities = BackendCapabilities.None;
            return BackendInitializationStatus.Failed;
        }
        finally
        {
            _hasAttemptedConnection = true;
            refreshStatusSummary();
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

        await _generationWorkflowCoordinator.EnsureNotificationPermissionAsync();

        var initResult = await initializeStableDiffusionService();
        if (initResult == BackendInitializationStatus.Unconfigured)
        {
            var openSettings = BackendConnectionHelper.IsComfyCloudBackend(ActiveBackendName)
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

        if (initResult == BackendInitializationStatus.Failed)
        {
            if (!_lastInitShowedErrorAlert)
            {
                await ShowConnectivityStatus();
            }

            return;
        }

        if (initResult == BackendInitializationStatus.AlreadyInitialized && !await _generationWorkflowCoordinator.CheckServerAsync())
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

            var expectedImageCount = _settings.GetExpectedImageCount(CurrentCapabilities);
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

            var prepared = await _generationWorkflowCoordinator.PrepareGenerationRequestAsync(new GenerationPreparationRequest
            {
                Settings = _settings,
                DefaultPrompt = _defaultPrompt,
                HasInitImage = HasInitImage,
                InitImageNeedsResize = _initImageNeedsResize,
                CachedResizedInitImage = _resizedInitImage,
                CachedResizedMaskImage = _resizedMaskImage
            });

            _resizedInitImage = prepared.ResizedInitImage;
            _resizedMaskImage = prepared.ResizedMaskImage;
            _initImageNeedsResize = prepared.InitImageNeedsResize;

            await _generationTaskCoordinator.StartAsync(prepared.TaskRequest);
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
        if (!_generationWorkflowCoordinator.IsBackendInitialized)
        {
            var initStatus = await initializeStableDiffusionService();
            if (initStatus is not BackendInitializationStatus.AlreadyInitialized and not BackendInitializationStatus.FreshlyInitialized)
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
                _generationWorkflowCoordinator.SaveCheckpointSettings(_settings);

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
            var messages = await _generationWorkflowCoordinator.ValidateSettingsResourcesAsync(settings);
            if (messages.Count > 0)
            {
                var list = string.Join("\n", messages);
                await _popupService.DisplayAlertAsync("Missing Resources",
                    $"The following resources are missing from the current backend:\n\n{list}\n\nGeneration may look different or fail.",
                    "OK");
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error validating settings resources: {ex}");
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
        return _generationWorkflowCoordinator.GetSelectedBackendName();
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
        _deviceDisplay.KeepScreenOn = keepScreenOn;
    }

}
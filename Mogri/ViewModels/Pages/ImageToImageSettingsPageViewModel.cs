using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.Models;
using SkiaSharp.Views.Maui.Controls;

namespace Mogri.ViewModels;

/// <summary>
/// Coordinates image-to-image denoising strength, source/mask image selection, mask blur, and client-side resize preferences.
/// </summary>
public partial class ImageToImageSettingsPageViewModel : PageViewModel, IImageToImageSettingsPageViewModel
{
    private readonly IFileService _fileService;
    private readonly IImageService _imageService;
    private readonly IPopupService _popupService;
    private readonly IMainThreadService _mainThreadService;

    private PromptSettings? _settings;

    private CancellationTokenSource? _initCancellationTokenSource;

    private CancellationTokenSource? _maskCancellationTokenSource;

    private bool _isSyncingStrength;
    private bool _isNavigatedAway;

    [ObservableProperty]
    public partial bool FitImageClientSide { get; set; } = true;

    [ObservableProperty]
    public partial bool IsLoadingInitImage { get; set; }

    [ObservableProperty]
    public partial bool IsLoadingMaskImage { get; set; }

    [ObservableProperty]
    public partial double Strength { get; set; } = 0.5;

    [ObservableProperty]
    public partial string StrengthText { get; set; } = "0.50";

    [ObservableProperty]
    public partial bool IsOriginalStrength { get; set; }

    [ObservableProperty]
    public partial bool CanDecrementStrength { get; set; } = true;

    [ObservableProperty]
    public partial bool CanIncrementStrength { get; set; } = true;

    [ObservableProperty]
    public partial string? MaskBlur { get; set; }

    [ObservableProperty]
    public partial string? MaskBlurPlaceholder { get; set; }

    [ObservableProperty]
    public partial bool HasInitImage { get; set; }

    [ObservableProperty]
    public partial bool HasMaskImage { get; set; }

    [ObservableProperty]
    public partial bool IsMaskSectionVisible { get; set; }

    [ObservableProperty]
    public partial bool IsAdvancedExpanded { get; set; }

    [ObservableProperty]
    public partial string AdvancedSummaryText { get; set; } = "Auto-resize before upload: On";

    [ObservableProperty]
    public partial ImageSource? InitImageSource { get; set; }

    [ObservableProperty]
    public partial ImageSource? MaskImageSource { get; set; }

    public ImageToImageSettingsPageViewModel(
        IFileService fileService,
        IImageService imageService,
        IPopupService popupService,
        IMainThreadService mainThreadService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator) : base(loadingCoordinator, navigationService)
    {
        _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));

        var defaultSettings = new PromptSettings();
        MaskBlurPlaceholder = defaultSettings.MaskBlur.ToString();
        updateStrengthState(Strength, updateText: true);
        updateAdvancedSummaryText(FitImageClientSide);
    }

    partial void OnStrengthChanged(double value)
    {
        var clamped = Math.Clamp(Math.Round(value, 2), 0.0, 1.0);
        if (Math.Abs(value - clamped) > 1e-9)
        {
            Strength = clamped;
            return;
        }

        updateStrengthState(clamped, updateText: !_isSyncingStrength);
    }

    partial void OnStrengthTextChanged(string value)
    {
        if (_isSyncingStrength || string.IsNullOrWhiteSpace(value))
        {
            return;
        }

        var trimmed = value.Trim();
        var parsedValid = double.TryParse(trimmed, NumberStyles.Float, CultureInfo.InvariantCulture, out var parsed) ||
            double.TryParse(trimmed, NumberStyles.Float, CultureInfo.CurrentCulture, out parsed);

        if (!parsedValid || !double.IsFinite(parsed))
        {
            return;
        }

        _isSyncingStrength = true;
        try
        {
            Strength = Math.Clamp(Math.Round(parsed, 2), 0.0, 1.0);
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    partial void OnFitImageClientSideChanged(bool value)
    {
        updateAdvancedSummaryText(value);
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        if (!query.TryGetValue(NavigationParams.PromptSettings, out var promptSettings) ||
            promptSettings is not PromptSettings settings)
        {
            throw new ArgumentException(nameof(NavigationParams.PromptSettings));
        }

        _settings = settings.Clone();

        // Workaround for https://github.com/dotnet/maui/issues/10294
        query.Clear();
    }

    [RelayCommand]
    private async Task ResetValues()
    {
        if (_settings == null)
        {
            return;
        }

        var result = await _popupService.DisplayAlertAsync("Confirm Reset", "Are you sure you would like to reset back to defaults?", "RESET", "Cancel");

        if (!result)
        {
            return;
        }

        cancelInitImageLoading();
        cancelMaskImageLoading();

        var defaultSettings = new PromptSettings();
        Strength = defaultSettings.DenoisingStrength;
        updateStrengthState(Strength, updateText: true);
        MaskBlur = defaultSettings.MaskBlur.ToString();
        FitImageClientSide = defaultSettings.FitClientSide;
        _settings.InitImage = null;
        _settings.InitImageThumbnail = null;
        _settings.Mask = null;
        IsLoadingInitImage = false;
        IsLoadingMaskImage = false;
        replaceInitImageSource(null);
        replaceMaskImageSource(null);
        updateImagePresenceState();
    }

    [RelayCommand]
    private void ClearInitImage()
    {
        if (_settings == null)
        {
            return;
        }

        cancelInitImageLoading();
        _settings.InitImage = null;
        _settings.InitImageThumbnail = null;
        IsLoadingInitImage = false;
        replaceInitImageSource(null);
        updateImagePresenceState();
    }

    [RelayCommand]
    private void ClearMaskImage()
    {
        if (_settings == null)
        {
            return;
        }

        cancelMaskImageLoading();
        _settings.Mask = null;
        IsLoadingMaskImage = false;
        replaceMaskImageSource(null);
        updateImagePresenceState();
    }

    [RelayCommand]
    private async Task EditOnCanvas()
    {
        if (_settings == null || string.IsNullOrEmpty(_settings.InitImage))
        {
            return;
        }

        mapPropertiesToSettings();
        cancelInitImageLoading();
        cancelMaskImageLoading();

        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.PromptSettings, _settings },
            { NavigationParams.CanvasImageString, _settings.InitImage }
        };

        await NavigationService.GoBackAsync(parameters);
    }

    [RelayCommand]
    private void ToggleAdvanced()
    {
        IsAdvancedExpanded = !IsAdvancedExpanded;
    }

    [RelayCommand]
    private void DecrementStrength()
    {
        Strength = Math.Clamp(Math.Round(Strength - 0.01, 2), 0.0, 1.0);
    }

    [RelayCommand]
    private void IncrementStrength()
    {
        Strength = Math.Clamp(Math.Round(Strength + 0.01, 2), 0.0, 1.0);
    }

    [RelayCommand]
    private void CommitStrengthText()
    {
        updateStrengthState(Strength, updateText: true);
    }

    [RelayCommand]
    private async Task Cancel()
    {
        cancelInitImageLoading();
        cancelMaskImageLoading();

        await NavigationService.GoBackAsync();
    }

    [RelayCommand]
    private async Task ConfirmSettings()
    {
        if (_settings == null)
        {
            return;
        }

        mapPropertiesToSettings();

        var parameters = new Dictionary<string, object> { { NavigationParams.PromptSettings, _settings }, };

        await NavigationService.GoBackAsync(parameters);
    }

    public override bool OnBackButtonPressed()
    {
        CancelCommand.Execute(null);

        return true;
    }

    private async Task mapSettingsToPropertiesAsync()
    {
        if (_settings == null)
        {
            return;
        }

        Strength = Math.Clamp(_settings.DenoisingStrength, 0.0, 1.0);
        MaskBlur = _settings.MaskBlur.ToString();
        FitImageClientSide = _settings.FitClientSide;
        updateStrengthState(Strength, updateText: true);
        updateAdvancedSummaryText(FitImageClientSide);
        updateImagePresenceState();

        cancelInitImageLoading();
        cancelMaskImageLoading();

        var initCts = new CancellationTokenSource();
        var maskCts = new CancellationTokenSource();
        _initCancellationTokenSource = initCts;
        _maskCancellationTokenSource = maskCts;

        var imageToLoad = !string.IsNullOrEmpty(_settings.InitImageThumbnail) ? _settings.InitImageThumbnail : _settings.InitImage;
        var maskToLoad = _settings.Mask;

        await Task.WhenAll(
            loadInitImageAsync(imageToLoad, initCts),
            loadMaskImageAsync(maskToLoad, maskCts));
    }

    private async Task loadInitImageAsync(string? imageToLoad, CancellationTokenSource cts)
    {
        var token = cts.Token;
        ImageSource? loadedSource = null;

        try
        {
            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_initCancellationTokenSource, cts))
                {
                    IsLoadingInitImage = true;
                }
            });

            loadedSource = await Task.Run(async () =>
            {
                token.ThrowIfCancellationRequested();
                return await _imageService.GetImageSourceFromContentTypeStringAsync(imageToLoad, token);
            });

            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_initCancellationTokenSource, cts))
                {
                    disposeImageSourceBitmap(loadedSource);
                }
                else
                {
                    replaceInitImageSource(loadedSource);
                }

                loadedSource = null;
            });
        }
        catch (OperationCanceledException)
        {
            // Expected when navigation or reset cancels an in-flight decode.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading init image: {ex}");
        }
        finally
        {
            disposeImageSourceBitmap(loadedSource);

            var isCurrent = Interlocked.CompareExchange(ref _initCancellationTokenSource, null, cts) == cts;
            if (isCurrent)
            {
                cts.Dispose();
                await _mainThreadService.InvokeOnMainThreadAsync(() =>
                {
                    IsLoadingInitImage = false;
                });
            }
        }
    }

    private async Task loadMaskImageAsync(string? maskToLoad, CancellationTokenSource cts)
    {
        var token = cts.Token;
        ImageSource? loadedSource = null;

        try
        {
            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (!token.IsCancellationRequested && ReferenceEquals(_maskCancellationTokenSource, cts))
                {
                    IsLoadingMaskImage = true;
                }
            });

            loadedSource = await Task.Run(async () =>
            {
                token.ThrowIfCancellationRequested();
                return await _imageService.GetImageSourceFromContentTypeStringAsync(maskToLoad, token);
            });

            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (token.IsCancellationRequested || !ReferenceEquals(_maskCancellationTokenSource, cts))
                {
                    disposeImageSourceBitmap(loadedSource);
                }
                else
                {
                    replaceMaskImageSource(loadedSource);
                }

                loadedSource = null;
            });
        }
        catch (OperationCanceledException)
        {
            // Expected when navigation or reset cancels an in-flight decode.
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error loading mask image: {ex}");
        }
        finally
        {
            disposeImageSourceBitmap(loadedSource);

            var isCurrent = Interlocked.CompareExchange(ref _maskCancellationTokenSource, null, cts) == cts;
            if (isCurrent)
            {
                cts.Dispose();
                await _mainThreadService.InvokeOnMainThreadAsync(() =>
                {
                    IsLoadingMaskImage = false;
                });
            }
        }
    }

    private void mapPropertiesToSettings()
    {
        if (_settings == null) return;

        _settings.DenoisingStrength = Math.Clamp(Math.Round(Strength, 2), 0.0, 1.0);

        if (int.TryParse(MaskBlur, out var maskBlur) ||
            int.TryParse(MaskBlurPlaceholder, out maskBlur))
        {
            _settings.MaskBlur = Math.Max(0, maskBlur);
        }

        _settings.FitClientSide = FitImageClientSide;
    }

    private void updateStrengthState(double strength, bool updateText = true)
    {
        IsOriginalStrength = strength <= 0;
        CanDecrementStrength = strength > 0;
        CanIncrementStrength = strength < 1;

        if (!updateText)
        {
            return;
        }

        _isSyncingStrength = true;
        try
        {
            StrengthText = strength.ToString("0.00", CultureInfo.InvariantCulture);
        }
        finally
        {
            _isSyncingStrength = false;
        }
    }

    private void updateAdvancedSummaryText(bool autoResize)
    {
        AdvancedSummaryText = autoResize
            ? "Auto-resize before upload: On"
            : "Auto-resize before upload: Off";
    }

    private void updateImagePresenceState()
    {
        HasInitImage = !string.IsNullOrEmpty(_settings?.InitImage);
        HasMaskImage = !string.IsNullOrEmpty(_settings?.Mask);
        IsMaskSectionVisible = HasInitImage || HasMaskImage;
    }

    [RelayCommand]
    private async Task ShowMediaPicker(bool forInitImage)
    {
        try
        {
            var photo = await _popupService.PickSinglePhotoAsync();

            if (photo == null || _settings == null)
            {
                return;
            }

            if (forInitImage)
            {
                cancelInitImageLoading();
                IsLoadingInitImage = true;
            }
            else
            {
                cancelMaskImageLoading();
                IsLoadingMaskImage = true;
            }

            var (normalizedStream, contentType) = await _fileService.OpenNormalizedPhotoStreamAsync(photo);
            using var fileStream = normalizedStream;

            if (fileStream == null)
            {
                await _popupService.DisplayAlertAsync("Error", "Could not load the selected image.", "OK");
                return;
            }

            using var memoryStream = new MemoryStream();
            await fileStream.CopyToAsync(memoryStream);
            var imageBytes = memoryStream.ToArray();
            var imageString = Convert.ToBase64String(imageBytes);
            memoryStream.Seek(0, SeekOrigin.Begin);

            var formattedImageString = string.Format(Constants.ImageDataFormat, contentType, imageString);

            if (forInitImage)
            {
                memoryStream.Seek(0, SeekOrigin.Begin);
                var bitmap = _imageService.GetSkBitmapFromStream(memoryStream);
                if (bitmap == null)
                {
                    await _popupService.DisplayAlertAsync("Error", "Could not decode the selected image.", "OK");
                    return;
                }

                if (_isNavigatedAway)
                {
                    bitmap.Dispose();
                    return;
                }

                var ownershipTransferred = false;
                try
                {
                    _settings.InitImage = formattedImageString;
                    _settings.InitImageThumbnail = _imageService.GetThumbnailString(bitmap, contentType);

                    // Attempt to match the aspect ratio of the image within the resolution constraints
                    var constrainedDimensions = MathHelper.GetAspectCorrectConstrainedDimensions(bitmap.Width, bitmap.Height, 0, 0, MathHelper.DimensionConstraint.ClosestMatch);

                    _settings.Width = constrainedDimensions.Width;
                    _settings.Height = constrainedDimensions.Height;

                    replaceInitImageSource(new SKBitmapImageSource
                    {
                        Bitmap = bitmap
                    });
                    ownershipTransferred = true;
                    updateImagePresenceState();
                }
                finally
                {
                    if (!ownershipTransferred)
                    {
                        bitmap.Dispose();
                    }
                }
            }
            else
            {
                memoryStream.Seek(0, SeekOrigin.Begin);
                var maskBitmap = _imageService.GetSkBitmapFromStream(memoryStream);
                if (maskBitmap == null)
                {
                    await _popupService.DisplayAlertAsync("Error", "Could not decode the selected image.", "OK");
                    return;
                }

                if (_isNavigatedAway)
                {
                    maskBitmap.Dispose();
                    return;
                }

                _settings.Mask = formattedImageString;
                replaceMaskImageSource(new SKBitmapImageSource
                {
                    Bitmap = maskBitmap
                });
                updateImagePresenceState();
            }
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load image. Please try again.");
        }
        finally
        {
            if (forInitImage)
            {
                IsLoadingInitImage = false;
            }
            else
            {
                IsLoadingMaskImage = false;
            }
        }
    }

    public override async Task OnNavigatedToAsync()
    {
        _isNavigatedAway = false;
        await base.OnNavigatedToAsync();

        await mapSettingsToPropertiesAsync();
    }

    public override async Task OnNavigatedFromAsync()
    {
        _isNavigatedAway = true;
        cancelInitImageLoading();
        cancelMaskImageLoading();
        IsLoadingInitImage = false;
        IsLoadingMaskImage = false;
        replaceInitImageSource(null);
        replaceMaskImageSource(null);

        await base.OnNavigatedFromAsync();
    }

    private void replaceInitImageSource(ImageSource? newSource)
    {
        var oldSource = InitImageSource as SKBitmapImageSource;
        var oldBitmap = oldSource?.Bitmap;
        var newBitmap = (newSource as SKBitmapImageSource)?.Bitmap;

        InitImageSource = newSource;

        if (oldSource != null && !ReferenceEquals(oldSource, newSource))
        {
            oldSource.Bitmap = null;
        }

        if (oldBitmap != null && !ReferenceEquals(oldBitmap, newBitmap))
        {
            oldBitmap.Dispose();
        }
    }

    private void replaceMaskImageSource(ImageSource? newSource)
    {
        var oldSource = MaskImageSource as SKBitmapImageSource;
        var oldBitmap = oldSource?.Bitmap;
        var newBitmap = (newSource as SKBitmapImageSource)?.Bitmap;

        MaskImageSource = newSource;

        if (oldSource != null && !ReferenceEquals(oldSource, newSource))
        {
            oldSource.Bitmap = null;
        }

        if (oldBitmap != null && !ReferenceEquals(oldBitmap, newBitmap))
        {
            oldBitmap.Dispose();
        }
    }

    private static void disposeImageSourceBitmap(ImageSource? source)
    {
        if (source is SKBitmapImageSource skSource)
        {
            var bitmap = skSource.Bitmap;
            skSource.Bitmap = null;
            bitmap?.Dispose();
        }
    }

    private void cancelInitImageLoading()
    {
        var cts = Interlocked.Exchange(ref _initCancellationTokenSource, null);
        if (cts == null)
        {
            return;
        }

        if (!cts.IsCancellationRequested)
        {
            cts.Cancel();
        }

        cts.Dispose();
    }

    private void cancelMaskImageLoading()
    {
        var cts = Interlocked.Exchange(ref _maskCancellationTokenSource, null);
        if (cts == null)
        {
            return;
        }

        if (!cts.IsCancellationRequested)
        {
            cts.Cancel();
        }

        cts.Dispose();
    }

}
using System.Globalization;
using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Models;
using SkiaSharp.Views.Maui.Controls;

namespace Mogri.ViewModels;

/// <summary>
/// Manages resolution selection, preset and arbitrary aspect ratios, orientation swapping, and locked-ratio slider snapping.
/// </summary>
public partial class ResolutionSelectPopupViewModel : PopupBaseViewModel, IResolutionSelectPopupViewModel
{
    private static readonly (string Label, double Ratio)[] PresetAspectRatios =
    [
        ("1:1", 1d),
        ("3:4", 3d / 4d),
        ("4:3", 4d / 3d),
        ("9:16", 9d / 16d),
        ("16:9", 16d / 9d)
    ];

    private readonly IImageService _imageService;
    private string? _initImgString;
    private string? _sourceImgString;
    private CancellationTokenSource? _loadImageCts;
    private bool _isDisappearing;
    private double _targetPixelBudget = 1024d * 1024d;
    private double _sourceImageAspectWidth;
    private double _sourceImageAspectHeight;

    [ObservableProperty]
    public partial double AspectRatioDouble { get; set; }

    [ObservableProperty]
    public partial string? AspectRatioString { get; set; }

    [ObservableProperty]
    public partial string? AspectRatioEntryValue { get; set; }

    [ObservableProperty]
    public partial string? SelectedPresetRatio { get; set; }

    [ObservableProperty]
    public partial bool HasSourceImageAspectRatio { get; set; }

    [ObservableProperty]
    public partial double Width { get; set; }

    [ObservableProperty]
    public partial double Height { get; set; }

    [ObservableProperty]
    public partial double WidthSliderValue { get; set; }

    [ObservableProperty]
    public partial double HeightSliderValue { get; set; }

    [ObservableProperty]
    public partial string? WidthEntryValue { get; set; }

    [ObservableProperty]
    public partial string? HeightEntryValue { get; set; }

    [ObservableProperty]
    public partial bool PreserveAspectRatio { get; set; } = true;

    [ObservableProperty]
    public partial ImageSource? InitImageSource { get; set; }

    [ObservableProperty]
    public partial double ExampleRectangleContainerWidth { get; set; }

    [ObservableProperty]
    public partial double ExampleRectangleContainerHeight { get; set; }

    [ObservableProperty]
    public partial double ExampleRectangleWidth { get; set; }

    [ObservableProperty]
    public partial double ExampleRectangleHeight { get; set; }

    [ObservableProperty]
    public partial double MinimumWidthHeight { get; set; } = Constants.MinimumWidthHeight;

    [ObservableProperty]
    public partial double MaximumWidthHeight { get; set; } = Constants.MaximumWidthHeight;

    private bool _isUpdating;

    public ResolutionSelectPopupViewModel(IPopupService popupService,
        IImageService imageService) : base(popupService)
    {
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        if (query.TryGetValue(NavigationParams.Width, out var widthParam) &&
            widthParam is double width)
        {
            Width = width;
        }
        else if (widthParam is string widthString &&
            tryParseNumber(widthString, out double widthParsed))
        {
            Width = widthParsed;
        }
        else
        {
            throw new ArgumentNullException(nameof(width));
        }

        if (query.TryGetValue(NavigationParams.Height, out var heightParam) &&
            heightParam is double height)
        {
            Height = height;
        }
        else if (heightParam is string heightString &&
            tryParseNumber(heightString, out double heightParsed))
        {
            Height = heightParsed;
        }
        else
        {
            throw new ArgumentNullException(nameof(height));
        }

        if (query.TryGetValue(NavigationParams.InitImgString, out var initImgParam) &&
            initImgParam is string initImgString &&
            !string.IsNullOrEmpty(initImgString))
        {
            _initImgString = initImgString;
        }

        if (query.TryGetValue(NavigationParams.SourceImgString, out var sourceImgParam) &&
            sourceImgParam is string sourceImgString &&
            !string.IsNullOrEmpty(sourceImgString))
        {
            _sourceImgString = sourceImgString;
        }

        if (!double.IsFinite(Width) || Width <= 0)
        {
            Width = MinimumWidthHeight;
        }

        if (!double.IsFinite(Height) || Height <= 0)
        {
            Height = MinimumWidthHeight;
        }

        // Capture the exact ratio before clamping so large source/canvas dimensions keep arbitrary ratios intact.
        var aspectRatioResult = MathHelper.CalculateAspectRatio(Width, Height);
        AspectRatioDouble = aspectRatioResult.AspectRatioDouble > 0
            ? aspectRatioResult.AspectRatioDouble
            : (Width > 0 && Height > 0 ? Width / Height : 1d);
        AspectRatioString = !string.IsNullOrEmpty(aspectRatioResult.AspectRatioString)
            ? aspectRatioResult.AspectRatioString
            : MathHelper.FormatAspectRatio(Width, Height);

        if (query.TryGetValue(NavigationParams.ModelType, out var modelTypeParam) &&
            modelTypeParam is ModelType modelType)
        {
            var profile = GenerationProfile.GetDefault(modelType);
            _targetPixelBudget = profile.DefaultWidth * profile.DefaultHeight;
        }
        else
        {
            _targetPixelBudget = Math.Clamp(
                Width * Height,
                MinimumWidthHeight * MinimumWidthHeight,
                MaximumWidthHeight * MaximumWidthHeight);
        }

        if (Width < MinimumWidthHeight || Width > MaximumWidthHeight ||
            Height < MinimumWidthHeight || Height > MaximumWidthHeight)
        {
            var constrained = MathHelper.GetAspectCorrectConstrainedDimensions(
                Width,
                Height,
                dimensionConstraint: MathHelper.DimensionConstraint.ClosestMatch);
            if (constrained.Width > 0 && constrained.Height > 0)
            {
                Width = constrained.Width;
                Height = constrained.Height;
            }
        }

        // Workaround for https://github.com/dotnet/maui/issues/10294
        query.Clear();

        updateSelectedPresetRatio();
        UpdateAllValues();
        updateExampleRectangle();
    }

    public override async Task OnAppearingAsync()
    {
        await base.OnAppearingAsync();

        _isDisappearing = false;
        cancelAndDisposeLoadImageCts();

        var cts = new CancellationTokenSource();
        _loadImageCts = cts;
        var token = cts.Token;

        try
        {
            if (InitImageSource == null && !string.IsNullOrEmpty(_initImgString))
            {
                var initImgString = _initImgString;
                var loadedSource = await Task.Run(
                    () => _imageService.GetImageSourceFromContentTypeStringAsync(initImgString, token),
                    token);

                if (token.IsCancellationRequested || _isDisappearing || !ReferenceEquals(_loadImageCts, cts))
                {
                    disposeImageSource(loadedSource);
                    return;
                }

                InitImageSource = loadedSource;
            }

            if (!string.IsNullOrEmpty(_sourceImgString))
            {
                var sourceImgString = _sourceImgString;
                var dimensions = await Task.Run(async () =>
                {
                    using var stream = await _imageService.GetStreamFromContentTypeStringAsync(sourceImgString, token);
                    return _imageService.GetImageDimensionsFromStream(stream);
                }, token);

                if (!token.IsCancellationRequested && !_isDisappearing && ReferenceEquals(_loadImageCts, cts) &&
                    dimensions is { Width: > 0, Height: > 0 })
                {
                    _sourceImageAspectWidth = dimensions.Value.Width;
                    _sourceImageAspectHeight = dimensions.Value.Height;
                    HasSourceImageAspectRatio = true;
                    return;
                }
            }

            if (!_isDisappearing && !token.IsCancellationRequested && ReferenceEquals(_loadImageCts, cts) &&
                InitImageSource is SKBitmapImageSource { Bitmap: { Width: > 0, Height: > 0 } bitmap })
            {
                _sourceImageAspectWidth = bitmap.Width;
                _sourceImageAspectHeight = bitmap.Height;
                HasSourceImageAspectRatio = true;
            }
        }
        catch (OperationCanceledException)
        {
            // Popup closed before image loading completed.
        }
        finally
        {
            if (ReferenceEquals(Interlocked.CompareExchange(ref _loadImageCts, null, cts), cts))
            {
                cts.Dispose();
            }
        }
    }

    public override Task OnDisappearingAsync()
    {
        _isDisappearing = true;
        cancelAndDisposeLoadImageCts();

        var oldSource = InitImageSource;
        InitImageSource = null;
        disposeImageSource(oldSource);

        return base.OnDisappearingAsync();
    }

    private void cancelAndDisposeLoadImageCts()
    {
        var cts = Interlocked.Exchange(ref _loadImageCts, null);
        if (cts == null)
        {
            return;
        }

        cts.Cancel();
        cts.Dispose();
    }

    private static void disposeImageSource(ImageSource? source)
    {
        if (source is SKBitmapImageSource skSource)
        {
            var bitmap = skSource.Bitmap;
            skSource.Bitmap = null;
            bitmap?.Dispose();
        }
    }

    [RelayCommand]
    private async Task Cancel()
    {
        await ClosePopupAsync();
    }

    [RelayCommand]
    private async Task Confirm()
    {
        var parameters = new Dictionary<string, object>
        {
            { NavigationParams.Width, Width },
            { NavigationParams.Height, Height }
        };

        await ClosePopupAsync(parameters);
    }

    [RelayCommand]
    private void SelectAspectRatioPreset(string? preset)
    {
        if (!MathHelper.TryParseAspectRatio(preset, out var aspectWidth, out var aspectHeight))
        {
            return;
        }

        applyAspectRatio(aspectWidth, aspectHeight);
    }

    [RelayCommand]
    private void MatchSourceImageAspectRatio()
    {
        if (_sourceImageAspectWidth <= 0 || _sourceImageAspectHeight <= 0)
        {
            return;
        }

        applyAspectRatio(_sourceImageAspectWidth, _sourceImageAspectHeight);
    }

    [RelayCommand]
    private void SwapOrientation()
    {
        (Width, Height) = (Height, Width);

        AspectRatioDouble = AspectRatioDouble > 0 && double.IsFinite(AspectRatioDouble)
            ? 1d / AspectRatioDouble
            : (Height > 0 ? Width / Height : 1d);

        if (MathHelper.TryParseAspectRatio(AspectRatioString, out var aspectWidth, out var aspectHeight))
        {
            AspectRatioString = MathHelper.FormatAspectRatio(aspectHeight, aspectWidth);
        }
        else
        {
            var aspectRatioResult = MathHelper.CalculateAspectRatio(Width, Height);
            AspectRatioString = aspectRatioResult.AspectRatioString;
        }

        updateSelectedPresetRatio();
        UpdateAllValues();
        updateExampleRectangle();
    }

    partial void OnExampleRectangleContainerWidthChanged(double value)
    {
        updateExampleRectangle();
    }

    partial void OnExampleRectangleContainerHeightChanged(double value)
    {
        updateExampleRectangle();
    }

    partial void OnAspectRatioEntryValueChanged(string? value)
    {
        if (_isUpdating || string.IsNullOrWhiteSpace(value) || value == AspectRatioString)
        {
            return;
        }

        if (!MathHelper.TryParseAspectRatio(value, out var aspectWidth, out var aspectHeight))
        {
            return;
        }

        applyAspectRatio(aspectWidth, aspectHeight, nameof(AspectRatioEntryValue));
    }

    partial void OnWidthSliderValueChanged(double value)
    {
        if (_isUpdating) return;
        updateWidth(value, nameof(WidthSliderValue));
    }

    partial void OnHeightSliderValueChanged(double value)
    {
        if (_isUpdating) return;
        updateHeight(value, nameof(HeightSliderValue));
    }

    partial void OnWidthEntryValueChanged(string? value)
    {
        if (_isUpdating) return;
        if (tryParseNumber(value, out double width))
        {
            updateWidth(width, nameof(WidthEntryValue));
        }
    }

    partial void OnHeightEntryValueChanged(string? value)
    {
        if (_isUpdating) return;
        if (tryParseNumber(value, out double height))
        {
            updateHeight(height, nameof(HeightEntryValue));
        }
    }

    private static bool tryParseNumber(string? text, out double value)
    {
        value = 0;
        if (string.IsNullOrWhiteSpace(text))
        {
            return false;
        }

        var trimmed = text.Trim();
        const NumberStyles styles = NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint;
        var parsed = double.TryParse(trimmed, styles, CultureInfo.InvariantCulture, out value) ||
                     double.TryParse(trimmed, styles, CultureInfo.CurrentCulture, out value);

        if (!parsed || !double.IsFinite(value))
        {
            value = 0;
            return false;
        }

        return true;
    }

    private void applyAspectRatio(double aspectWidth, double aspectHeight, params string[] excludeFromUpdate)
    {
        var ratio = aspectWidth / aspectHeight;
        var (newWidth, newHeight) = MathHelper.GetDimensionsForAspectRatio(ratio, _targetPixelBudget);
        if (newWidth <= 0 || newHeight <= 0)
        {
            return;
        }

        AspectRatioDouble = ratio;
        AspectRatioString = MathHelper.FormatAspectRatio(aspectWidth, aspectHeight);
        Width = newWidth;
        Height = newHeight;

        updateSelectedPresetRatio();
        UpdateAllValues(excludeFromUpdate);
        updateExampleRectangle();
    }

    private void updateWidth(double value, params string[] excludeFromUpdate)
    {
        if (PreserveAspectRatio && AspectRatioDouble > 0 && double.IsFinite(AspectRatioDouble))
        {
            var (newWidth, newHeight) = MathHelper.CalculateLockedDimensionsFromWidth(value, AspectRatioDouble);
            if (newWidth <= 0 || newHeight <= 0)
            {
                return;
            }

            Width = newWidth;
            Height = newHeight;
        }
        else
        {
            Width = MathHelper.ConstrainDimensionValue(value);

            var aspectRatioResult = MathHelper.CalculateAspectRatio(Width, Height);
            AspectRatioDouble = aspectRatioResult.AspectRatioDouble;
            AspectRatioString = aspectRatioResult.AspectRatioString;
            updateSelectedPresetRatio();
        }

        UpdateAllValues(excludeFromUpdate);
        updateExampleRectangle();
    }

    private void updateHeight(double value, params string[] excludeFromUpdate)
    {
        if (PreserveAspectRatio && AspectRatioDouble > 0 && double.IsFinite(AspectRatioDouble))
        {
            var (newWidth, newHeight) = MathHelper.CalculateLockedDimensionsFromHeight(value, AspectRatioDouble);
            if (newWidth <= 0 || newHeight <= 0)
            {
                return;
            }

            Width = newWidth;
            Height = newHeight;
        }
        else
        {
            Height = MathHelper.ConstrainDimensionValue(value);

            var aspectRatioResult = MathHelper.CalculateAspectRatio(Width, Height);
            AspectRatioDouble = aspectRatioResult.AspectRatioDouble;
            AspectRatioString = aspectRatioResult.AspectRatioString;
            updateSelectedPresetRatio();
        }

        UpdateAllValues(excludeFromUpdate);
        updateExampleRectangle();
    }

    private void updateSelectedPresetRatio()
    {
        if (!double.IsFinite(AspectRatioDouble) || AspectRatioDouble <= 0)
        {
            SelectedPresetRatio = null;
            return;
        }

        string? matched = null;
        foreach (var (label, ratio) in PresetAspectRatios)
        {
            if (Math.Abs(Math.Log(AspectRatioDouble / ratio)) < 0.005d)
            {
                matched = label;
                break;
            }
        }

        SelectedPresetRatio = matched;
    }

    [RelayCommand]
    private void UpdateAllValues(params string[] excludeFromUpdate)
    {
        _isUpdating = true;
        try
        {
            if (excludeFromUpdate == null || !excludeFromUpdate.Contains(nameof(AspectRatioEntryValue)))
            {
                AspectRatioEntryValue = AspectRatioString;
            }

            if (excludeFromUpdate == null || !excludeFromUpdate.Contains(nameof(WidthSliderValue)))
            {
                WidthSliderValue = Width;
            }

            if (excludeFromUpdate == null || !excludeFromUpdate.Contains(nameof(WidthEntryValue)))
            {
                WidthEntryValue = Width.ToString();
            }

            if (excludeFromUpdate == null || !excludeFromUpdate.Contains(nameof(HeightSliderValue)))
            {
                HeightSliderValue = Height;
            }

            if (excludeFromUpdate == null || !excludeFromUpdate.Contains(nameof(HeightEntryValue)))
            {
                HeightEntryValue = Height.ToString();
            }
        }
        finally
        {
            _isUpdating = false;
        }
    }

    private void updateExampleRectangle()
    {
        if (ExampleRectangleContainerWidth <= 0 || ExampleRectangleContainerHeight <= 0 || Width <= 0 || Height <= 0)
        {
            return;
        }

        var ratio = Width / Height;
        if (ratio <= 1d)
        {
            ExampleRectangleWidth = Math.Max(4, ExampleRectangleContainerWidth * ratio);
            ExampleRectangleHeight = ExampleRectangleContainerHeight;
        }
        else
        {
            ExampleRectangleWidth = ExampleRectangleContainerWidth;
            ExampleRectangleHeight = Math.Max(4, ExampleRectangleContainerHeight / ratio);
        }

        // Broadcast every time since there are times where the view doesn't look right
        OnPropertyChanged(nameof(ExampleRectangleWidth));
        OnPropertyChanged(nameof(ExampleRectangleHeight));
    }
}
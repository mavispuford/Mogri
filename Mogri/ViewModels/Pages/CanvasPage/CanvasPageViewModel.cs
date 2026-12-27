using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.Messages;
using Mogri.Models;
using SkiaSharp;
using System.Collections.ObjectModel;
using System.Collections.Specialized;

namespace Mogri.ViewModels;

/// <summary>
/// Root canvas page view model partial that owns dependency injection, observable state,
/// tool initialization, and shared state consumed across the canvas feature.
/// Sibling partials own the remaining coordination concerns:
/// - CanvasPageViewModel.Workflows.cs: save, send, crop, flatten, and patch orchestration.
/// - CanvasPageViewModel.Navigation.cs: query handling and applying returned canvas results.
/// - CanvasPageViewModel.TextAndHistory.cs: text commands, undo/history flow, snapshot save/restore helpers, ordering helpers, and editing-state restore plumbing.
/// - CanvasPageViewModel.SourceImage.cs: source-image changes, palette updates, media replacement, bitmap decoding, persisted restore, and stored overlay save/cleanup.
/// - CanvasPageViewModel.Segmentation.cs: segmentation model readiness, interactive mask commands, and segmentation state resets.
/// Canvas-action-driven workflow layers and patch masks are built by ICanvasActionBitmapService instead of a viewmodel partial.
/// </summary>
public partial class CanvasPageViewModel : PageViewModel, ICanvasPageViewModel
{
    // Root partial constants, injected services, and shared state consumed across the remaining sibling partials.
    private const double DefaultMaskToolAlpha = 0.5d;
    private const double DefaultTextToolAlpha = 1.0d;
    private const double DefaultMaskToolNoise = 0.5d;
    private const double DefaultTextToolNoise = 0.0d;

    private enum CanvasResultTextHandling
    {
        Cancel,
        KeepEditable,
        ResolveText
    }

    private readonly SemaphoreSlim _autoMaskSaveLock = new(1, 1);
    private readonly ICanvasActionBitmapService _canvasActionBitmapService;
    private readonly ICanvasSegmentationCoordinator _canvasSegmentationCoordinator;
    private readonly ICanvasWorkflowCoordinator _canvasWorkflowCoordinator;
    private readonly IFileService _fileService;
    private readonly IImageService _imageService;
    private readonly ICanvasBitmapService _canvasBitmapService;
    private readonly IPopupService _popupService;
    private readonly IPatchService _patchService;
    private readonly IToastService _toastService;
    private readonly IHapticsService _hapticsService;
    private readonly IMainThreadService _mainThreadService;

    private List<Color> _colorPalette = new();
    private long _sourceBitmapVersion;
    private long _segmentationBitmapVersion = -1;
    private long _colorPaletteVersion = -1;
    private bool _isPageActive;
    private Color _paletteIconDarkColor = Colors.Black;
    private string? _sourceFileName;
    private double _maskToolAlpha = DefaultMaskToolAlpha;
    private double _textToolAlpha = DefaultTextToolAlpha;
    private double _maskToolNoise = DefaultMaskToolNoise;
    private double _textToolNoise = DefaultTextToolNoise;

    private CanvasUseMode _currentCanvasUseMode = CanvasUseMode.Inpaint;
    private ObservableCollection<CanvasActionViewModel>? _subscribedCanvasActions;
    private bool _isMutatingHistory;
    private bool _isSyncingSelectedTextStyle;
    private bool _hasCapturedSelectedTextStyleUndo;

    [ObservableProperty]
    public partial IRelayCommand? ResetZoomCommand { get; set; }

    [ObservableProperty]
    public partial IRelayCommand? FlipSelectedTextHorizontallyCommand { get; set; }

    [ObservableProperty]
    public partial IRelayCommand? FlipSelectedTextVerticallyCommand { get; set; }

    [ObservableProperty]
    public partial List<IPaintingToolViewModel> AvailableTools { get; set; } = new();

    [ObservableProperty]
    public partial IPaintingToolViewModel CurrentTool { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(AlphaLabel))]
    public partial double CurrentAlpha { get; set; } = DefaultMaskToolAlpha;

    public string AlphaLabel => $"{CurrentAlpha:P0}";

    [ObservableProperty]
    public partial double CurrentBrushSize { get; set; } = 10d;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsNoiseActive))]
    [NotifyPropertyChangedFor(nameof(NoiseLabel))]
    public partial double CurrentNoise { get; set; } = DefaultMaskToolNoise;

    public bool IsNoiseActive => CurrentNoise > 0.005;

    public string NoiseLabel => IsNoiseActive ? $"{CurrentNoise:P0}" : "Off";

    [ObservableProperty]
    public partial Color CurrentColor { get; set; } = Colors.Black;

    [ObservableProperty]
    public partial Color PaletteIconColor { get; set; } = Colors.White;

    [ObservableProperty]
    public partial double BoundingBoxScale { get; set; }

    [ObservableProperty]
    public partial float BoundingBoxSize { get; set; }

    [ObservableProperty]
    public partial double BoundingBoxEdgeBlend { get; set; } = 10d;

    [ObservableProperty]
    public partial bool IsBusy { get; set; }

    [ObservableProperty]
    public partial ObservableCollection<CanvasActionViewModel> CanvasActions { get; set; } = new();

    [ObservableProperty]
    public partial ObservableCollection<TextElementViewModel> TextElements { get; set; } = new();

    [ObservableProperty]
    public partial SKBitmap? SourceBitmap { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(SegmentationModeLabel))]
    public partial bool SegmentationAdd { get; set; } = true;

    public string SegmentationModeLabel => SegmentationAdd ? "Add" : "Sub";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(ShowMagicWandHint))]
    [NotifyPropertyChangedFor(nameof(MagicWandHintText))]
    public partial bool HasCommittedMagicWandFill { get; set; }

    public bool ShowMagicWandHint => CurrentTool?.Type == ToolType.MagicWand && !HasCommittedMagicWandFill;

    public string MagicWandHintText => SettingSegmentationImage && SegmentationBitmap == null
        ? "Preparing Magic Wand..."
        : SegmentationBitmap == null
            ? "Tap or drag to select an area"
            : "Tap Fill to apply selection as a mask";

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MagicWandHintText))]
    public partial SKBitmap? SegmentationBitmap { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasSelectedText))]
    public partial TextElementViewModel? SelectedTextElement { get; set; }

    public bool HasSelectedText => CurrentTool?.Type == ToolType.Text && SelectedTextElement != null;

    [ObservableProperty]
    public partial bool HasMaskActions { get; set; }

    [ObservableProperty]
    public partial SKRect BoundingBox { get; set; }

    [ObservableProperty]
    public partial bool ShowMaskLayer { get; set; } = true;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(MagicWandHintText))]
    public partial bool SettingSegmentationImage { get; set; } = false;

    [ObservableProperty]
    public partial bool HasSegmentationImage { get; set; } = false;

    [ObservableProperty]
    public partial bool ShowActions { get; set; }

    [ObservableProperty]
    public partial bool GettingColorPalette { get; set; } = false;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsZoomed))]
    [NotifyPropertyChangedFor(nameof(ZoomLabel))]
    public partial double ZoomScale { get; set; } = CanvasZoomHelper.MinScale;

    public bool IsZoomed => ZoomScale > CanvasZoomHelper.ZoomedThreshold;

    public string ZoomLabel => $"{ZoomScale:F1}×";

    [ObservableProperty]
    public partial bool PreserveZoomOnNextBitmapChange { get; set; }

    [ObservableProperty]
    private IAsyncRelayCommand? _prepareForSavingCommand;

    private readonly ICanvasHistoryService _canvasHistoryService;

    // Root partial constructor sets up shared tool state; workflow and navigation logic live in sibling partials.
    public CanvasPageViewModel(
        ICanvasActionBitmapService canvasActionBitmapService,
        ICanvasSegmentationCoordinator canvasSegmentationCoordinator,
        ICanvasWorkflowCoordinator canvasWorkflowCoordinator,
        IFileService fileService,
        IPopupService popupService,
        IImageService imageService,
        ICanvasBitmapService canvasBitmapService,
        IPatchService patchService,
        ICanvasHistoryService canvasHistoryService,
        IToastService toastService,
        IHapticsService hapticsService,
        IMainThreadService mainThreadService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator) : base(loadingCoordinator, navigationService)
    {
        _canvasActionBitmapService = canvasActionBitmapService ?? throw new ArgumentNullException(nameof(canvasActionBitmapService));
        _canvasSegmentationCoordinator = canvasSegmentationCoordinator ?? throw new ArgumentNullException(nameof(canvasSegmentationCoordinator));
        _canvasWorkflowCoordinator = canvasWorkflowCoordinator ?? throw new ArgumentNullException(nameof(canvasWorkflowCoordinator));
        _fileService = fileService ?? throw new ArgumentNullException(nameof(fileService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
        _canvasBitmapService = canvasBitmapService ?? throw new ArgumentNullException(nameof(canvasBitmapService));
        _patchService = patchService ?? throw new ArgumentNullException(nameof(patchService));
        _canvasHistoryService = canvasHistoryService ?? throw new ArgumentNullException(nameof(canvasHistoryService));
        _toastService = toastService ?? throw new ArgumentNullException(nameof(toastService));
        _hapticsService = hapticsService ?? throw new ArgumentNullException(nameof(hapticsService));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));

        _canvasSegmentationCoordinator.ImageStateChanged += onSegmentationImageStateChanged;

        // Precompute the noise bitmap on a background thread so the first stroke is smooth
        NoiseShaderHelper.Initialize();

        if (Application.Current?.Resources.TryGetValue("Cadet", out var independenceColor) == true &&
            independenceColor is Color paletteIconDarkColor)
        {
            _paletteIconDarkColor = paletteIconDarkColor;
        }

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Brush",
            IconCode = "\ue3ae",
            Effect = MaskEffect.Paint,
            Type = ToolType.PaintBrush,
            ContextButtons =
            [
                ContextButtonType.BrushSize,
                ContextButtonType.Alpha,
                ContextButtonType.ColorPicker,
                ContextButtonType.Noise
            ]
        });

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Eraser",
            IconCode = "\ue6d0",
            Effect = MaskEffect.Erase,
            Type = ToolType.Eraser,
            ContextButtons =
            [
                ContextButtonType.BrushSize
            ]
        });

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Magic Wand",
            IconImagePath = "wand_stars.png",
            Effect = MaskEffect.Paint,
            Type = ToolType.MagicWand,
            ContextButtons =
            [
                ContextButtonType.Alpha,
                ContextButtonType.ColorPicker,
                ContextButtonType.AddRemove,
                ContextButtonType.MaskPadding,
                ContextButtonType.Noise
            ]
        });

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Text",
            IconCode = "\uea1e",
            Effect = MaskEffect.None,
            Type = ToolType.Text,
            ContextButtons =
            [
                ContextButtonType.Alpha,
                ContextButtonType.ColorPicker,
                ContextButtonType.Noise
            ]
        });

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Bounding Box",
            IconCode = "\ue3c6",
            Effect = MaskEffect.None,
            Type = ToolType.BoundingBox,
            ContextButtons =
            [
                ContextButtonType.BoundingBoxSize,
                ContextButtonType.EdgeBlend
            ]
        });

        AvailableTools.Add(new PaintingToolViewModel
        {
            Name = "Eyedropper",
            IconCode = "\ue3b8",
            Effect = MaskEffect.None,
            Type = ToolType.Eyedropper,
            ContextButtons =
            [
                ContextButtonType.ColorPicker
            ]
        });

        attachCanvasActionsCollection(CanvasActions);

        CurrentTool = AvailableTools.FirstOrDefault()!;

        var initialBitmap = new SKBitmap(768, 1024);
        using (var canvas = new SKCanvas(initialBitmap))
        {
            canvas.Clear(SKColors.WhiteSmoke);
        }

        SourceBitmap = initialBitmap;

        BoundingBoxSize = BoundingBoxGeometryHelper.ResolveSizeForCanvas(
            initialBitmap.Width,
            initialBitmap.Height,
            0f,
            preferDefault: true);

        WeakReferenceMessenger.Default.Register<AppStoppedMessage>(this, (r, m) =>
        {
            _ = ((CanvasPageViewModel)r).autoSaveOrDeleteMaskAsync();
        });

        WeakReferenceMessenger.Default.Register<AppLifecycleMessage>(this, (r, m) =>
        {
            ((CanvasPageViewModel)r).onAppLifecycleChanged(m.Value);
        });
    }

    partial void OnBoundingBoxEdgeBlendChanged(double value)
    {
        var clamped = BoundingBoxBlendHelper.NormalizeBlendPercent(value);
        if (double.IsNaN(value) || clamped != value)
        {
            BoundingBoxEdgeBlend = clamped;
        }
    }

    partial void OnCurrentColorChanged(Color value)
    {
        if (value != null)
        {
            PaletteIconColor = value.GetLuminosity() > .8 ? _paletteIconDarkColor : Colors.White;

            if (!_isSyncingSelectedTextStyle && CurrentTool?.Type == ToolType.Text && SelectedTextElement != null && !Equals(SelectedTextElement.Color, value))
            {
                PushTextSnapshot();
                _hasCapturedSelectedTextStyleUndo = false;
                SelectedTextElement.Color = value;
            }
        }
    }

    partial void OnSelectedTextElementChanged(TextElementViewModel? value)
    {
        _hasCapturedSelectedTextStyleUndo = false;
        EditSelectedTextCommand.NotifyCanExecuteChanged();
        DeleteSelectedTextCommand.NotifyCanExecuteChanged();

        if (value != null && CurrentTool?.Type == ToolType.Text)
        {
            _isSyncingSelectedTextStyle = true;
            try
            {
                CurrentColor = value.Color;
                CurrentAlpha = value.Alpha;
                CurrentNoise = value.Noise;
            }
            finally
            {
                _isSyncingSelectedTextStyle = false;
            }
        }
    }

    partial void OnCanvasActionsChanged(ObservableCollection<CanvasActionViewModel> value)
    {
        attachCanvasActionsCollection(value);
        HasMaskActions = hasMaskActions();
        notifyHistoryCommandsChanged();
    }

    public void ResetSelectedTextStyleUndoCapture()
    {
        _hasCapturedSelectedTextStyleUndo = false;
    }

    private void attachCanvasActionsCollection(ObservableCollection<CanvasActionViewModel>? collection)
    {
        if (ReferenceEquals(_subscribedCanvasActions, collection))
        {
            return;
        }

        if (_subscribedCanvasActions != null)
        {
            _subscribedCanvasActions.CollectionChanged -= onCanvasActionsCollectionChanged;
        }

        _subscribedCanvasActions = collection;

        if (_subscribedCanvasActions != null)
        {
            _subscribedCanvasActions.CollectionChanged += onCanvasActionsCollectionChanged;
        }
    }

    private void onCanvasActionsCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        HasMaskActions = hasMaskActions();

        if (!_isMutatingHistory && e.Action == NotifyCollectionChangedAction.Add)
        {
            clearRedoStack();
        }

        notifyHistoryCommandsChanged();
    }

    [RelayCommand]
    private async Task ShowColorPicker()
    {
        if (GettingColorPalette)
        {
            return;
        }

        try
        {
            _hapticsService.Perform(HapticType.Click);

            await ensureColorPaletteAsync();

            var parameters = new Dictionary<string, object> {
                { NavigationParams.Color, CurrentColor },
                { NavigationParams.ColorPalette, _colorPalette },
            };

            var color = await _popupService.ShowPopupForResultAsync("ColorPickerPopup", parameters) as Color;

            if (color != null)
            {
                CurrentColor = color;
            }
        }
        catch (Exception)
        {
            await _toastService.ShowAsync("Unable to show color picker.");
        }
    }

    [RelayCommand]
    private void ChangeBoundingBoxSize()
    {
        if (SourceBitmap == null)
        {
            return;
        }

        var supportedSizes = BoundingBoxGeometryHelper.GetSupportedSizes(SourceBitmap.Width, SourceBitmap.Height);
        if (supportedSizes.Count <= 1)
        {
            if (supportedSizes.Count == 1)
            {
                BoundingBoxSize = supportedSizes[0];
            }

            _ = showSingleSizeToastAsync();
            return;
        }

        BoundingBoxSize = BoundingBoxGeometryHelper.GetNextSize(SourceBitmap.Width, SourceBitmap.Height, BoundingBoxSize);
    }

    private async Task showSingleSizeToastAsync()
    {
        try
        {
            await _toastService.ShowAsync($"Bounding box size is fixed at {BoundingBoxSize:F0}px for this canvas.");
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Failed to show bounding box size toast: {ex.Message}");
        }
    }

    [RelayCommand]
    private void ToggleMaskLayerVisibility()
    {
        ShowMaskLayer = !ShowMaskLayer;
    }

    [RelayCommand]
    private void SelectTool(IPaintingToolViewModel tool)
    {
        if (tool == null ||
            CurrentTool == tool)
        {
            return;
        }

        CurrentTool = tool;
    }

    partial void OnCurrentToolChanged(IPaintingToolViewModel value)
    {
        if (value == null)
        {
            return;
        }

        applyStoredAlphaForTool(value.Type);
        applyStoredNoiseForTool(value.Type);

        OnPropertyChanged(nameof(ShowMagicWandHint));
        OnPropertyChanged(nameof(MagicWandHintText));
        OnPropertyChanged(nameof(HasSelectedText));
        EditSelectedTextCommand.NotifyCanExecuteChanged();
        DeleteSelectedTextCommand.NotifyCanExecuteChanged();

        if (value.Type == ToolType.MagicWand)
        {
            ensureSegmentationImageForCurrentSourceBitmap();
        }
    }

    partial void OnCurrentAlphaChanged(double value)
    {
        if (_isSyncingSelectedTextStyle)
        {
            return;
        }

        if (CurrentTool?.Type == ToolType.Text && SelectedTextElement != null)
        {
            if (!_hasCapturedSelectedTextStyleUndo)
            {
                PushTextSnapshot();
                _hasCapturedSelectedTextStyleUndo = true;
            }

            SelectedTextElement.Alpha = (float)value;
            return;
        }

        switch (CurrentTool?.Type)
        {
            case ToolType.Text:
                _textToolAlpha = value;
                break;
            case ToolType.PaintBrush:
            case ToolType.MagicWand:
                _maskToolAlpha = value;
                break;
        }
    }

    partial void OnCurrentNoiseChanged(double value)
    {
        if (_isSyncingSelectedTextStyle)
        {
            return;
        }

        if (CurrentTool?.Type == ToolType.Text && SelectedTextElement != null)
        {
            if (!_hasCapturedSelectedTextStyleUndo)
            {
                PushTextSnapshot();
                _hasCapturedSelectedTextStyleUndo = true;
            }

            SelectedTextElement.Noise = value;
            return;
        }

        switch (CurrentTool?.Type)
        {
            case ToolType.Text:
                _textToolNoise = value;
                break;
            case ToolType.PaintBrush:
            case ToolType.MagicWand:
                _maskToolNoise = value;
                break;
        }
    }

    private void applyStoredAlphaForTool(ToolType toolType)
    {
        if (!tryGetStoredAlphaForTool(toolType, out var storedAlpha)
            || Math.Abs(CurrentAlpha - storedAlpha) < double.Epsilon)
        {
            return;
        }

        CurrentAlpha = storedAlpha;
    }

    private void applyStoredNoiseForTool(ToolType toolType)
    {
        if (!tryGetStoredNoiseForTool(toolType, out var storedNoise)
            || Math.Abs(CurrentNoise - storedNoise) < double.Epsilon)
        {
            return;
        }

        CurrentNoise = storedNoise;
    }

    private bool tryGetStoredAlphaForTool(ToolType toolType, out double alpha)
    {
        switch (toolType)
        {
            case ToolType.Text:
                alpha = _textToolAlpha;
                return true;
            case ToolType.PaintBrush:
            case ToolType.MagicWand:
                alpha = _maskToolAlpha;
                return true;
            default:
                alpha = 0d;
                return false;
        }
    }

    private bool tryGetStoredNoiseForTool(ToolType toolType, out double noise)
    {
        switch (toolType)
        {
            case ToolType.Text:
                noise = _textToolNoise;
                return true;
            case ToolType.PaintBrush:
            case ToolType.MagicWand:
                noise = _maskToolNoise;
                return true;
            default:
                noise = 0d;
                return false;
        }
    }

    [RelayCommand]
    private void ToggleActionsVisibility()
    {
        ShowActions = !ShowActions;

        vibrate(HapticType.Click);
    }

    public override bool OnBackButtonPressed()
    {
        if (IsZoomed)
        {
            ResetZoomCommand?.Execute(null);
            return true;
        }

        return base.OnBackButtonPressed();
    }

    private void vibrate(HapticType type)
    {
        _hapticsService.Perform(type);
    }
}
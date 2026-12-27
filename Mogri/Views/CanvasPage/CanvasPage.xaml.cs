using CommunityToolkit.Maui.Extensions;
using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.HarfBuzz;
using SkiaSharp.Views.Maui;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using System.Globalization;
using System.Text;
using Mogri.Models;

namespace Mogri.Views;

/// <summary>
/// Root canvas page partial that keeps the bindable-property surface, binding handlers,
/// compiled bindings, page lifecycle wiring, and layout wiring together.
/// Sibling partials own the remaining page concerns:
/// - CanvasPage.Touch.cs: drawing, eyedropper, bounding-box, and segmentation touch routing.
/// - CanvasPage.TextInteraction.cs: text selection, dragging, scaling, rotation, and tap flow.
/// - CanvasPage.Rendering.cs: Skia paint callbacks, capture rendering, and temporary overlays.
/// - CanvasPage.Chrome.cs: slider chrome, action tray animation, timers, haptics, and tool-context button visibility.
/// </summary>
public partial class CanvasPage : BasePage
{
    // Root partial surface exposed to XAML bindings and the remaining sibling partials.
    public SKBitmap Bitmap
    {
        get => (SKBitmap)GetValue(BitmapProperty);
        set => SetValue(BitmapProperty, value);
    }

    public SKBitmap? SegmentationBitmap
    {
        get => (SKBitmap?)GetValue(SegmentationBitmapProperty);
        set => SetValue(SegmentationBitmapProperty, value);
    }

    public double CurrentAlpha
    {
        get => (double)GetValue(CurrentAlphaProperty);
        set => SetValue(CurrentAlphaProperty, value);
    }

    public Color CurrentColor
    {
        get => (Color)GetValue(CurrentColorProperty);
        set => SetValue(CurrentColorProperty, value);
    }

    public double CurrentBrushSize
    {
        get => (double)GetValue(CurrentBrushSizeProperty);
        set => SetValue(CurrentBrushSizeProperty, value);
    }

    public int SegmentationPadding
    {
        get => (int)GetValue(SegmentationPaddingProperty);
        set => SetValue(SegmentationPaddingProperty, value);
    }

    public double BoundingBoxEdgeBlend
    {
        get => (double)GetValue(BoundingBoxEdgeBlendProperty);
        set => SetValue(BoundingBoxEdgeBlendProperty, value);
    }

    public IPaintingToolViewModel CurrentTool
    {
        get => (IPaintingToolViewModel)GetValue(CurrentToolProperty);
        set => SetValue(CurrentToolProperty, value);
    }

    public ObservableCollection<CanvasActionViewModel> CanvasActions
    {
        get => (ObservableCollection<CanvasActionViewModel>)GetValue(CanvasActionsProperty);
        set => SetValue(CanvasActionsProperty, value);
    }

    public ObservableCollection<TextElementViewModel> TextElements
    {
        get => (ObservableCollection<TextElementViewModel>)GetValue(TextElementsProperty);
        set => SetValue(TextElementsProperty, value);
    }

    public SKRect BoundingBox
    {
        get => (SKRect)GetValue(BoundingBoxProperty);
        set => SetValue(BoundingBoxProperty, value);
    }

    public bool ShowBoundingBox
    {
        get => (bool)GetValue(ShowBoundingBoxProperty);
        set => SetValue(ShowBoundingBoxProperty, value);
    }

    public bool ShowMaskLayer
    {
        get => (bool)GetValue(ShowMaskLayerProperty);
        set => SetValue(ShowMaskLayerProperty, value);
    }

    public IAsyncRelayCommand<IAsyncRelayCommand> PrepareForSavingCommand
    {
        get => (IAsyncRelayCommand<IAsyncRelayCommand>)GetValue(PrepareForSavingCommandProperty);
        set => SetValue(PrepareForSavingCommandProperty, value);
    }


    public IAsyncRelayCommand<SKPoint[]> DoSegmentationCommand
    {
        get => (IAsyncRelayCommand<SKPoint[]>)GetValue(DoSegmentationCommandProperty);
        set => SetValue(DoSegmentationCommandProperty, value);
    }

    public IRelayCommand ResetZoomCommand
    {
        get => (IRelayCommand)GetValue(ResetZoomCommandProperty);
        set => SetValue(ResetZoomCommandProperty, value);
    }

    public IRelayCommand FlipSelectedTextHorizontallyCommand
    {
        get => (IRelayCommand)GetValue(FlipSelectedTextHorizontallyCommandProperty);
        set => SetValue(FlipSelectedTextHorizontallyCommandProperty, value);
    }

    public IRelayCommand FlipSelectedTextVerticallyCommand
    {
        get => (IRelayCommand)GetValue(FlipSelectedTextVerticallyCommandProperty);
        set => SetValue(FlipSelectedTextVerticallyCommandProperty, value);
    }

    public TextElementViewModel? SelectedTextElement
    {
        get => (TextElementViewModel?)GetValue(SelectedTextElementProperty);
        set => SetValue(SelectedTextElementProperty, value);
    }

    public double ZoomScale
    {
        get => (double)GetValue(ZoomScaleProperty);
        set => SetValue(ZoomScaleProperty, value);
    }

    public float BoundingBoxSize
    {
        get => (float)GetValue(BoundingBoxSizeProperty);
        set => SetValue(BoundingBoxSizeProperty, value);
    }

    public double BoundingBoxScale
    {
        get => (double)GetValue(BoundingBoxScaleProperty);
        set => SetValue(BoundingBoxScaleProperty, value);
    }

    public static BindableProperty BitmapProperty = BindableProperty.Create(nameof(Bitmap), typeof(SKBitmap), typeof(CanvasPage), propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).OnSourceBitmapChanged();
    });

    public static BindableProperty SegmentationBitmapProperty = BindableProperty.Create(nameof(SegmentationBitmap), typeof(SKBitmap), typeof(CanvasPage), propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).OnSegmentationBitmapChanged();
    });

    public static BindableProperty CurrentBrushSizeProperty = BindableProperty.Create(nameof(CurrentBrushSize), typeof(double), typeof(CanvasPage), 10d, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).AutoHideBrushSizeSlider();
    });

    public static BindableProperty SegmentationPaddingProperty = BindableProperty.Create(nameof(SegmentationPadding), typeof(int), typeof(CanvasPage), 2, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).AutoHideMaskPaddingSlider();
    });

    public static BindableProperty BoundingBoxEdgeBlendProperty = BindableProperty.Create(nameof(BoundingBoxEdgeBlend), typeof(double), typeof(CanvasPage), 0d, propertyChanged: (bindable, oldValue, newValue) =>
    {
        var page = (CanvasPage)bindable;
        page.AutoHideEdgeBlendSlider();
        page.TemporaryCanvasView.InvalidateSurface();
    });

    public static BindableProperty CurrentAlphaProperty = BindableProperty.Create(nameof(CurrentAlpha), typeof(double), typeof(CanvasPage), .5d, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).AutoHideAlphaSlider();
    });

    public double CurrentNoise
    {
        get => (double)GetValue(CurrentNoiseProperty);
        set => SetValue(CurrentNoiseProperty, value);
    }

    public static BindableProperty CurrentNoiseProperty = BindableProperty.Create(nameof(CurrentNoise), typeof(double), typeof(CanvasPage), 0d, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).AutoHideNoiseSlider();
    });

    public static BindableProperty CurrentColorProperty = BindableProperty.Create(nameof(CurrentColor), typeof(Color), typeof(CanvasPage), Colors.Black);

    public static BindableProperty CurrentToolProperty = BindableProperty.Create(nameof(CurrentTool), typeof(IPaintingToolViewModel), typeof(CanvasPage), null, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).OnCurrentToolChanged();
    });

    public static BindableProperty BoundingBoxProperty = BindableProperty.Create(nameof(BoundingBox), typeof(SKRect), typeof(CanvasPage), default(SKRect));

    public static BindableProperty BoundingBoxScaleProperty = BindableProperty.Create(nameof(BoundingBoxScale), typeof(double), typeof(CanvasPage), 1d, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).UpdateBoundingBox(true, false);
    });

    public static BindableProperty BoundingBoxSizeProperty = BindableProperty.Create(nameof(BoundingBoxSize), typeof(float), typeof(CanvasPage), 0f, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).UpdateBoundingBox(true);
    });

    public static BindableProperty CanvasActionsProperty = BindableProperty.Create(nameof(CanvasActions), typeof(ObservableCollection<CanvasActionViewModel>), typeof(CanvasPage), default(ObservableCollection<CanvasActionViewModel>), propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).OnCanvasActionsChanged(oldValue as ObservableCollection<CanvasActionViewModel>, newValue as ObservableCollection<CanvasActionViewModel>);
    });

    public static BindableProperty TextElementsProperty = BindableProperty.Create(nameof(TextElements), typeof(ObservableCollection<TextElementViewModel>), typeof(CanvasPage), default(ObservableCollection<TextElementViewModel>), propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).OnTextElementsChanged(oldValue as ObservableCollection<TextElementViewModel>, newValue as ObservableCollection<TextElementViewModel>);
    });

    public static BindableProperty PrepareForSavingCommandProperty = BindableProperty.Create(nameof(PrepareForSavingCommand), typeof(IAsyncRelayCommand), typeof(CanvasPage), default(IAsyncRelayCommand));


    public static BindableProperty DoSegmentationCommandProperty = BindableProperty.Create(nameof(DoSegmentationCommand), typeof(IAsyncRelayCommand<SKPoint[]>), typeof(CanvasPage), default(IAsyncRelayCommand<SKPoint[]>));

    public static BindableProperty ResetZoomCommandProperty = BindableProperty.Create(nameof(ResetZoomCommand), typeof(IRelayCommand), typeof(CanvasPage), default(IRelayCommand));

    public static BindableProperty FlipSelectedTextHorizontallyCommandProperty = BindableProperty.Create(nameof(FlipSelectedTextHorizontallyCommand), typeof(IRelayCommand), typeof(CanvasPage), default(IRelayCommand));

    public static BindableProperty FlipSelectedTextVerticallyCommandProperty = BindableProperty.Create(nameof(FlipSelectedTextVerticallyCommand), typeof(IRelayCommand), typeof(CanvasPage), default(IRelayCommand));

    public static BindableProperty SelectedTextElementProperty = BindableProperty.Create(nameof(SelectedTextElement), typeof(TextElementViewModel), typeof(CanvasPage), default(TextElementViewModel), propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).onSelectedTextElementPropertyChanged(oldValue as TextElementViewModel, newValue as TextElementViewModel);
    });

    public static BindableProperty ZoomScaleProperty = BindableProperty.Create(nameof(ZoomScale), typeof(double), typeof(CanvasPage), 1d);

    public static BindableProperty ShowBoundingBoxProperty = BindableProperty.Create(nameof(ShowBoundingBox), typeof(bool), typeof(CanvasPage), false, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).UpdateBoundingBox(false);
    });

    public static BindableProperty ShowMaskLayerProperty = BindableProperty.Create(nameof(ShowMaskLayer), typeof(bool), typeof(CanvasPage), true, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).UpdateMaskLayer();
    });

    public static BindableProperty ShowActionsProperty = BindableProperty.Create(nameof(ShowActions), typeof(bool), typeof(CanvasPage), false, propertyChanged: (bindable, oldValue, newValue) =>
    {
        ((CanvasPage)bindable).AnimateActionsContainer((bool)newValue);
        ((CanvasPage)bindable).ShowHideActiveSlider(false);
    });

    public bool ShowActions
    {
        get => (bool)GetValue(ShowActionsProperty);
        set => SetValue(ShowActionsProperty, value);
    }

    // Page-level layout state used by lifecycle and size-changed handlers.
    private bool _hasCreatedBoundingBox;
    private SKPoint _normalizedBoundingBoxAnchor = new(0.5f, 0.5f);
    private SKSizeI _lastBoundingBoxBitmapSize;
    private readonly HashSet<CanvasActionViewModel> _subscribedCanvasActions = new();
    private readonly HashSet<TextElementViewModel> _subscribedTextElements = new();
    private bool _suppressTextElementInvalidation;
    private bool _pendingTextSurfaceInvalidation;
    private bool _pendingTemporarySurfaceInvalidation;

    private void subscribeCanvasAction(CanvasActionViewModel item)
    {
        if (_subscribedCanvasActions.Add(item))
        {
            item.PropertyChanged += OnCanvasActionPropertyChanged;
        }
    }

    private void unsubscribeCanvasAction(CanvasActionViewModel item)
    {
        if (_subscribedCanvasActions.Remove(item))
        {
            item.PropertyChanged -= OnCanvasActionPropertyChanged;
        }
    }

    private void unsubscribeAllCanvasActions()
    {
        foreach (var item in _subscribedCanvasActions)
        {
            item.PropertyChanged -= OnCanvasActionPropertyChanged;
        }

        _subscribedCanvasActions.Clear();
    }

    private void subscribeTextElement(TextElementViewModel item)
    {
        if (_subscribedTextElements.Add(item))
        {
            item.PropertyChanged += OnTextElementPropertyChanged;
        }
    }

    private void unsubscribeTextElement(TextElementViewModel item)
    {
        if (_subscribedTextElements.Remove(item))
        {
            item.PropertyChanged -= OnTextElementPropertyChanged;
        }
    }

    private void unsubscribeAllTextElements()
    {
        foreach (var item in _subscribedTextElements)
        {
            item.PropertyChanged -= OnTextElementPropertyChanged;
        }

        _subscribedTextElements.Clear();
    }

    private void OnCanvasActionsChanged(ObservableCollection<CanvasActionViewModel>? oldValue, ObservableCollection<CanvasActionViewModel>? newValue)
    {
        if (oldValue != null)
        {
            oldValue.CollectionChanged -= CanvasActions_CollectionChanged;
        }

        unsubscribeAllCanvasActions();

        if (newValue != null)
        {
            newValue.CollectionChanged += CanvasActions_CollectionChanged;
            foreach (var item in newValue)
            {
                subscribeCanvasAction(item);
            }
        }

        invalidateCommittedMaskCache();
        MaskCanvasView.InvalidateSurface();
    }

    private void CanvasActions_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        var affectsMaskLayer = false;
        var handledIncrementally = false;

        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            unsubscribeAllCanvasActions();

            if (sender is IEnumerable<CanvasActionViewModel> currentItems)
            {
                foreach (var item in currentItems)
                {
                    subscribeCanvasAction(item);
                }
            }

            affectsMaskLayer = true;
        }
        else if (e.Action == NotifyCollectionChangedAction.Move)
        {
            affectsMaskLayer = containsMaskAction(e.OldItems) || containsMaskAction(e.NewItems);
        }
        else
        {
            if (e.OldItems != null)
            {
                foreach (CanvasActionViewModel item in e.OldItems)
                {
                    unsubscribeCanvasAction(item);
                    if (item.CanvasActionType == CanvasActionType.Mask)
                    {
                        affectsMaskLayer = true;
                    }
                }
            }

            if (e.NewItems != null)
            {
                var newContainsMask = false;
                foreach (CanvasActionViewModel item in e.NewItems)
                {
                    subscribeCanvasAction(item);
                    if (item.CanvasActionType == CanvasActionType.Mask)
                    {
                        newContainsMask = true;
                        affectsMaskLayer = true;
                    }
                }

                if (e.Action == NotifyCollectionChangedAction.Add && newContainsMask)
                {
                    handledIncrementally = tryEnqueueAppendedMaskActions(e.NewItems, e.NewStartingIndex);
                }
            }
        }

        if (!affectsMaskLayer)
        {
            return;
        }

        if (!handledIncrementally)
        {
            invalidateCommittedMaskCache();
        }

        MaskCanvasView.InvalidateSurface();
    }

    private static bool containsMaskAction(System.Collections.IList? items)
    {
        if (items == null)
        {
            return false;
        }

        foreach (var item in items)
        {
            if (item is CanvasActionViewModel { CanvasActionType: CanvasActionType.Mask })
            {
                return true;
            }
        }

        return false;
    }

    private void OnCanvasActionPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        if (sender is CanvasActionViewModel { CanvasActionType: CanvasActionType.Mask })
        {
            invalidateCommittedMaskCache();
            MaskCanvasView.InvalidateSurface();
        }
    }

    private void OnTextElementsChanged(ObservableCollection<TextElementViewModel>? oldValue, ObservableCollection<TextElementViewModel>? newValue)
    {
        if (oldValue != null)
        {
            oldValue.CollectionChanged -= TextElements_CollectionChanged;
        }

        unsubscribeAllTextElements();

        if (newValue != null)
        {
            newValue.CollectionChanged += TextElements_CollectionChanged;
            foreach (var item in newValue)
            {
                subscribeTextElement(item);
            }
        }

        TextCanvasView.InvalidateSurface();
        TemporaryCanvasView.InvalidateSurface();
    }

    private void TextElements_CollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        if (e.Action == NotifyCollectionChangedAction.Reset)
        {
            unsubscribeAllTextElements();

            if (sender is IEnumerable<TextElementViewModel> currentItems)
            {
                foreach (var item in currentItems)
                {
                    subscribeTextElement(item);
                }
            }
        }
        else if (e.Action != NotifyCollectionChangedAction.Move)
        {
            if (e.OldItems != null)
            {
                foreach (TextElementViewModel item in e.OldItems)
                {
                    unsubscribeTextElement(item);
                }
            }

            if (e.NewItems != null)
            {
                foreach (TextElementViewModel item in e.NewItems)
                {
                    subscribeTextElement(item);
                }
            }
        }

        if (_textInteraction.SelectedTextElement != null && (TextElements == null || !TextElements.Contains(_textInteraction.SelectedTextElement)))
        {
            resetTextInteractionState(clearSelection: true, clearTapState: true);
        }

        TextCanvasView.InvalidateSurface();
        TemporaryCanvasView.InvalidateSurface();
    }

    private void beginCoalescedTextInvalidation()
    {
        _suppressTextElementInvalidation = true;
        _pendingTextSurfaceInvalidation = false;
        _pendingTemporarySurfaceInvalidation = false;
    }

    private bool endCoalescedTextInvalidation()
    {
        _suppressTextElementInvalidation = false;
        var shouldInvalidateText = _pendingTextSurfaceInvalidation;
        var shouldInvalidateTemporary = _pendingTemporarySurfaceInvalidation;
        _pendingTextSurfaceInvalidation = false;
        _pendingTemporarySurfaceInvalidation = false;

        if (shouldInvalidateText)
        {
            TextCanvasView.InvalidateSurface();
        }

        if (shouldInvalidateTemporary)
        {
            TemporaryCanvasView.InvalidateSurface();
        }

        return shouldInvalidateTemporary;
    }

    private void OnTextElementPropertyChanged(object? sender, System.ComponentModel.PropertyChangedEventArgs e)
    {
        var invalidateText = isTextElementRenderProperty(e.PropertyName);
        var invalidateTemporary = sender is TextElementViewModel textElement
            && shouldInvalidateTemporaryCanvas(textElement, e.PropertyName);

        if (_suppressTextElementInvalidation)
        {
            _pendingTextSurfaceInvalidation |= invalidateText;
            _pendingTemporarySurfaceInvalidation |= invalidateTemporary;
            return;
        }

        if (invalidateText)
        {
            TextCanvasView.InvalidateSurface();
        }

        if (invalidateTemporary)
        {
            TemporaryCanvasView.InvalidateSurface();
        }
    }

    private void OnSourceBitmapChanged()
    {
        var bitmapDimensionsChanged = Bitmap == null
            || _lastBoundingBoxBitmapSize.Width != Bitmap.Width
            || _lastBoundingBoxBitmapSize.Height != Bitmap.Height;

        if (bitmapDimensionsChanged)
        {
            _normalizedBoundingBoxAnchor = new SKPoint(0.5f, 0.5f);
            _hasCreatedBoundingBox = false;
            _lastBoundingBoxBitmapSize = Bitmap != null
                ? new SKSizeI(Bitmap.Width, Bitmap.Height)
                : default;
        }

        invalidateCommittedMaskCache(disposeBitmap: Bitmap == null || bitmapDimensionsChanged);
        SegmentationBitmap = null;

        UpdateCanvasSizes();

        if (BindingContext is ICanvasPageViewModel vm && vm.PreserveZoomOnNextBitmapChange)
        {
            vm.PreserveZoomOnNextBitmapChange = false;
        }
        else
        {
            ZoomContainer.Reset();
        }
    }

    private void OnSegmentationBitmapChanged()
    {
        SegmentationMaskCanvasView.InvalidateSurface();
    }

    private static bool isTextElementRenderProperty(string? propertyName)
    {
        return propertyName is nameof(TextElementViewModel.Text)
            or nameof(TextElementViewModel.X)
            or nameof(TextElementViewModel.Y)
            or nameof(TextElementViewModel.Scale)
            or nameof(TextElementViewModel.ScaleXMultiplier)
            or nameof(TextElementViewModel.ScaleYMultiplier)
            or nameof(TextElementViewModel.Rotation)
            or nameof(TextElementViewModel.Color)
            or nameof(TextElementViewModel.Alpha)
            or nameof(TextElementViewModel.Noise)
            or nameof(TextElementViewModel.IsSelected);
    }

    private static bool shouldInvalidateTemporaryCanvas(TextElementViewModel textElement, string? propertyName)
    {
        return propertyName == nameof(TextElementViewModel.IsSelected)
            || (textElement.IsSelected && isTextElementRenderProperty(propertyName));
    }

    // Root partial constructor, lifecycle hooks, and layout wiring keep page setup in one place.
    public CanvasPage()
    {
        InitializeComponent();

        this.SetBinding(BitmapProperty, nameof(ICanvasPageViewModel.SourceBitmap));
        this.SetBinding(CurrentAlphaProperty, nameof(ICanvasPageViewModel.CurrentAlpha), BindingMode.TwoWay);
        this.SetBinding(CurrentBrushSizeProperty, nameof(ICanvasPageViewModel.CurrentBrushSize), BindingMode.TwoWay);
        this.SetBinding(CurrentNoiseProperty, nameof(ICanvasPageViewModel.CurrentNoise), BindingMode.TwoWay);
        this.SetBinding(CurrentColorProperty, nameof(ICanvasPageViewModel.CurrentColor), BindingMode.TwoWay);
        this.SetBinding(CurrentToolProperty, nameof(ICanvasPageViewModel.CurrentTool));
        this.SetBinding(CanvasActionsProperty, nameof(ICanvasPageViewModel.CanvasActions), BindingMode.TwoWay);
        this.SetBinding(TextElementsProperty, nameof(ICanvasPageViewModel.TextElements), BindingMode.TwoWay);
        this.SetBinding(BoundingBoxProperty, nameof(ICanvasPageViewModel.BoundingBox), BindingMode.OneWayToSource);
        this.SetBinding(PrepareForSavingCommandProperty, nameof(ICanvasPageViewModel.PrepareForSavingCommand), BindingMode.OneWayToSource);
        this.SetBinding(BoundingBoxScaleProperty, nameof(ICanvasPageViewModel.BoundingBoxScale), BindingMode.OneWayToSource);
        this.SetBinding(BoundingBoxSizeProperty, nameof(ICanvasPageViewModel.BoundingBoxSize), BindingMode.TwoWay);
        this.SetBinding(BoundingBoxEdgeBlendProperty, nameof(ICanvasPageViewModel.BoundingBoxEdgeBlend), BindingMode.TwoWay);
        this.SetBinding(ShowMaskLayerProperty, nameof(ICanvasPageViewModel.ShowMaskLayer), BindingMode.TwoWay);
        this.SetBinding(DoSegmentationCommandProperty, nameof(ICanvasPageViewModel.DoSegmentationCommand), BindingMode.OneWay);
        this.SetBinding(SegmentationBitmapProperty, nameof(ICanvasPageViewModel.SegmentationBitmap), BindingMode.TwoWay);
        this.SetBinding(SegmentationPaddingProperty, nameof(ICanvasPageViewModel.SegmentationPadding), BindingMode.TwoWay);
        this.SetBinding(ShowActionsProperty, nameof(ICanvasPageViewModel.ShowActions), BindingMode.OneWay);
        this.SetBinding(ResetZoomCommandProperty, nameof(ICanvasPageViewModel.ResetZoomCommand), BindingMode.OneWayToSource);
        this.SetBinding(FlipSelectedTextHorizontallyCommandProperty, nameof(ICanvasPageViewModel.FlipSelectedTextHorizontallyCommand), BindingMode.OneWayToSource);
        this.SetBinding(FlipSelectedTextVerticallyCommandProperty, nameof(ICanvasPageViewModel.FlipSelectedTextVerticallyCommand), BindingMode.OneWayToSource);
        this.SetBinding(SelectedTextElementProperty, nameof(ICanvasPageViewModel.SelectedTextElement), BindingMode.TwoWay);
        this.SetBinding(ZoomScaleProperty, nameof(ICanvasPageViewModel.ZoomScale), BindingMode.OneWayToSource);

        PrepareForSavingCommand = new AsyncRelayCommand<IAsyncRelayCommand>(PrepareForSaving);
        ResetZoomCommand = new RelayCommand(() =>
        {
            ZoomContainer.Reset(true);
            ZoomScale = ZoomContainer.CurrentScale;
        });
        FlipSelectedTextHorizontallyCommand = new RelayCommand(flipSelectedTextHorizontally, canFlipSelectedText);
        FlipSelectedTextVerticallyCommand = new RelayCommand(flipSelectedTextVertically, canFlipSelectedText);
    }

    protected override void OnAppearing()
    {
        base.OnAppearing();
        TemporaryCanvasView.SizeChanged -= TemporaryCanvasView_SizeChanged;
        TemporaryCanvasView.SizeChanged += TemporaryCanvasView_SizeChanged;
        ActionsContainer.SizeChanged -= ActionsContainer_SizeChanged;
        ActionsContainer.SizeChanged += ActionsContainer_SizeChanged;
        ZoomContainer.ScaleChanged -= OnZoomScaleChanged;
        ZoomContainer.ScaleChanged += OnZoomScaleChanged;
        ZoomScale = ZoomContainer.CurrentScale;
        syncBoundingBoxToArrangedCanvas();
    }

    private void OnZoomScaleChanged(object? sender, double scale)
    {
        ZoomScale = scale;
    }

    protected override void OnNavigatedTo(NavigatedToEventArgs args)
    {
        base.OnNavigatedTo(args);

        if (args.WasPreviousPageACommunityToolkitPopupPage())
        {
            return;
        }

        _ = Task.Run(async () =>
        {
            await Task.Delay(500);

            _hapticsEnabled = true;
        });
    }


    protected override void OnNavigatedFrom(NavigatedFromEventArgs args)
    {
        base.OnNavigatedFrom(args);

        if (args.IsDestinationPageACommunityToolkitPopupPage())
        {
            return;
        }

        resetTextInteractionState(clearSelection: true, clearTapState: true);
    }

    protected override void OnDisappearing()
    {
        base.OnDisappearing();
        resetCanvasMultiTouchState();
        resetTextInteractionState(clearSelection: false, clearTapState: true);
        _currentLine?.Dispose();
        _currentLine = null;
        _segmentationLine?.Dispose();
        _segmentationLine = null;
        disposeRenderingCaches();
        TemporaryCanvasView.SizeChanged -= TemporaryCanvasView_SizeChanged;
        ActionsContainer.SizeChanged -= ActionsContainer_SizeChanged;
        ZoomContainer.ScaleChanged -= OnZoomScaleChanged;
        HideSliders(animate: false);
        disposeTimers();
    }

    private void TemporaryCanvasView_SizeChanged(object? sender, EventArgs e)
    {
        syncBoundingBoxToArrangedCanvas();
    }

    private void syncBoundingBoxToArrangedCanvas()
    {
        if (TemporaryCanvasView.Width > 0 &&
            TemporaryCanvasView.Height > 0)
        {
            if (Bitmap != null)
            {
                var arrangedScale = Math.Max(
                    Bitmap.Width / TemporaryCanvasView.Width,
                    Bitmap.Height / TemporaryCanvasView.Height);

                if (arrangedScale > 0d && Math.Abs(arrangedScale - BoundingBoxScale) > 1e-6)
                {
                    BoundingBoxScale = arrangedScale;
                    return;
                }
            }

            UpdateBoundingBox(true, false);
        }
    }

    private void UpdateBoundingBox(bool sizeChanged, bool resetPosition = false)
    {
        var (boundsWidth, boundsHeight) = getEffectiveBoundingBoxCanvasBounds();

        if (boundsWidth <= 0f ||
            boundsHeight <= 0f ||
            BoundingBoxScale <= 0d ||
            BoundingBoxSize <= 0f)
        {
            TemporaryCanvasView.InvalidateSurface();
            return;
        }

        if (!_hasCreatedBoundingBox || resetPosition)
        {
            _normalizedBoundingBoxAnchor = new SKPoint(0.5f, 0.5f);
            _hasCreatedBoundingBox = true;
        }

        var rectSize = (float)(BoundingBoxSize / BoundingBoxScale);
        BoundingBox = BoundingBoxGeometryHelper.CalculateClampedBox(
            _normalizedBoundingBoxAnchor,
            rectSize,
            boundsWidth,
            boundsHeight);

        TemporaryCanvasView.InvalidateSurface();
    }

    private (float Width, float Height) getEffectiveBoundingBoxCanvasBounds()
    {
        var viewWidth = (float)TemporaryCanvasView.Width;
        var viewHeight = (float)TemporaryCanvasView.Height;

        if (Bitmap == null || BoundingBoxScale <= 0d)
        {
            return (viewWidth, viewHeight);
        }

        var scaledWidth = (float)(Bitmap.Width / BoundingBoxScale);
        var scaledHeight = (float)(Bitmap.Height / BoundingBoxScale);

        return (
            viewWidth > 0f ? MathF.Min(viewWidth, scaledWidth) : scaledWidth,
            viewHeight > 0f ? MathF.Min(viewHeight, scaledHeight) : scaledHeight);
    }

    private void updateBoundingBoxAnchorFromCurrentBox(float viewWidth, float viewHeight)
    {
        _normalizedBoundingBoxAnchor = BoundingBoxGeometryHelper.GetNormalizedAnchor(
            BoundingBox,
            viewWidth,
            viewHeight);
    }

    private void UpdateCanvasSizes()
    {
        if (Bitmap == null || MaskGrid.Width <= 0 || MaskGrid.Height <= 0)
        {
            return;
        }

        var scale = Math.Min((float)MaskGrid.Width / Bitmap.Width, (float)MaskGrid.Height / Bitmap.Height);
        var width = scale * Bitmap.Width;
        var height = scale * Bitmap.Height;

        if (width <= 0 || height <= 0)
        {
            return;
        }

        SourceImageCanvasView.WidthRequest = width;
        SourceImageCanvasView.HeightRequest = height;

        TextCanvasView.WidthRequest = width;
        TextCanvasView.HeightRequest = height;

        MaskCanvasView.WidthRequest = width;
        MaskCanvasView.HeightRequest = height;

        SegmentationMaskCanvasView.WidthRequest = width;
        SegmentationMaskCanvasView.HeightRequest = height;

        TemporaryCanvasView.WidthRequest = width;
        TemporaryCanvasView.HeightRequest = height;

        // Force a measure on both canvas views because setting width/height request doesn't seem to be enough.
        SourceImageCanvasView.Measure(width, height);
        SourceImageCanvasView.InvalidateSurface();
        TextCanvasView.Measure(width, height);
        TextCanvasView.InvalidateSurface();
        MaskCanvasView.Measure(width, height);
        MaskCanvasView.InvalidateSurface();
        SegmentationMaskCanvasView.Measure(width, height);
        SegmentationMaskCanvasView.InvalidateSurface();
        TemporaryCanvasView.Measure(width, height);
        TemporaryCanvasView.InvalidateSurface();

        var newScale = Bitmap.Width / width;
        if (Math.Abs(newScale - BoundingBoxScale) > 1e-6)
        {
            BoundingBoxScale = newScale;
        }
        else
        {
            UpdateBoundingBox(true, false);
        }
    }

    private void MaskGrid_SizeChanged(object? sender, EventArgs e)
    {
        UpdateCanvasSizes();
    }

}

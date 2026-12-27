using Mogri.Enums;
using Mogri.Interfaces.ViewModels.Pages;

namespace Mogri.Views;

/// <summary>
/// Canvas page partial that manages slider chrome, action-tray animation, haptics, timers, and tool-context button visibility.
/// </summary>
public partial class CanvasPage
{
    // Auto-hide UI chrome.
    private enum ContextSliderType
    {
        None,
        BrushSize,
        MaskPadding,
        Alpha,
        Noise,
        EdgeBlend
    }

    private const string SliderFadeAnimationName = "FadeInOutActiveSlider";
    private const uint SliderFadeDurationMs = 120;

    private ContextSliderType _activeSliderType = ContextSliderType.None;
    private bool _isConfiguringSlider;
    private bool _isSliderShown;
    private Timer? _sliderTimer;

    // Page-level chrome state.
    private bool _hapticsEnabled = false;

    private void ActionsContainer_SizeChanged(object? sender, EventArgs e)
    {
        if (ActionsContainer.Height < 0)
        {
            return;
        }

        AnimateActionsContainer(ShowActions, false);
    }

    private async void AnimateActionsContainer(bool show, bool animate = true)
    {
        try
        {
            if (show)
            {
                if (animate)
                {
                    await ActionsContainer.TranslateToAsync(0, 0, 200, Easing.CubicInOut);
                }
                else
                {
                    ActionsContainer.TranslationY = 0;
                }
            }
            else
            {
                // Calculate height dynamically
                var translation = (ActionsContainer.Height / 4);
                if (translation <= 0) translation = 200; // fallback if not measured

                if (animate)
                {
                    await ActionsContainer.TranslateToAsync(0, translation, 200, Easing.CubicInOut);
                }
                else
                {
                    ActionsContainer.TranslationY = translation;
                }
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error animating actions container: {ex}");
        }
    }

    private void Brush_Size_Button_Clicked(object? sender, EventArgs e)
    {
        ToggleSlider(ContextSliderType.BrushSize, BrushSizeButton);
    }

    private void Mask_Padding_Button_Clicked(object? sender, EventArgs e)
    {
        ToggleSlider(ContextSliderType.MaskPadding, MaskPaddingButton);
    }

    private void Alpha_Button_Clicked(object? sender, EventArgs e)
    {
        ToggleSlider(ContextSliderType.Alpha, AlphaButton);
    }

    private void Noise_Button_Clicked(object? sender, EventArgs e)
    {
        ToggleSlider(ContextSliderType.Noise, NoiseButton);
    }

    private void Edge_Blend_Button_Clicked(object? sender, EventArgs e)
    {
        ToggleSlider(ContextSliderType.EdgeBlend, BoundingBoxEdgeBlendButton);
    }

    private async void ToggleSlider(ContextSliderType type, VisualElement anchorButton)
    {
        try
        {
            vibrate(HapticFeedbackType.Click);

            if (_activeSliderType == type && _isSliderShown)
            {
                ShowHideActiveSlider(false);
                return;
            }

            (BindingContext as ICanvasPageViewModel)?.ResetSelectedTextStyleUndoCapture();
            _activeSliderType = type;
            ConfigureActiveSlider(type);

            var sliderWidth = ActiveSliderContainer.Width > 0 ? ActiveSliderContainer.Width : 230;
            var targetX = calculateSliderTargetX(anchorButton, sliderWidth);

            if (!_isSliderShown)
            {
                ActiveSliderContainer.TranslationX = targetX;
                ShowHideActiveSlider(true);
            }
            else
            {
                ResetSliderTimer();
                ActiveSliderContainer.AbortAnimation("SlideToX");
                await ActiveSliderContainer.TranslateToAsync(targetX, 0, 180, Easing.CubicOut);
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error toggling slider: {ex}");
        }
    }

    private double calculateSliderTargetX(VisualElement button, double sliderWidth)
    {
        var buttonCenter = ContextButtonsScrollView.X + ContextButtonsLayout.X + button.X + (button.Width / 2) - ContextButtonsScrollView.ScrollX;
        var targetX = buttonCenter - (sliderWidth / 2);
        var minX = 10 - getTotalHierarchicalSidePadding(ContextButtonsLayout, true);
        var totalRightPadding = getTotalHierarchicalSidePadding(ContextButtonsLayout, false);
        var maxX = Math.Max(minX, Width - sliderWidth - 10 - totalRightPadding);

        return Math.Clamp(targetX, minX, maxX);
    }

    private double getTotalHierarchicalSidePadding(Element? element, bool left, double currentTotal = 0, int iteration = 0)
    {
        if (element == null || iteration > 10)
        {
            return currentTotal;
        }

        if (element is Layout layout)
        {
            currentTotal += left ? layout.Padding.Left : layout.Padding.Right;
        }

        return getTotalHierarchicalSidePadding(element.Parent, left, currentTotal, iteration + 1);
    }

    private void ConfigureActiveSlider(ContextSliderType type)
    {
        _isConfiguringSlider = true;
        try
        {
            switch (type)
            {
                case ContextSliderType.BrushSize:
                    ActiveSlider.Minimum = 1;
                    ActiveSlider.Maximum = 50;
                    ActiveSlider.Value = CurrentBrushSize;
                    ActiveSliderLabel.Text = $"Size: {CurrentBrushSize:F0}";
                    break;

                case ContextSliderType.MaskPadding:
                    ActiveSlider.Minimum = -5;
                    ActiveSlider.Maximum = 15;
                    ActiveSlider.Value = SegmentationPadding;
                    ActiveSliderLabel.Text = $"Padding: {SegmentationPadding:+#;-#;0} px";
                    break;

                case ContextSliderType.Alpha:
                    ActiveSlider.Minimum = 0.01;
                    ActiveSlider.Maximum = 1.0;
                    ActiveSlider.Value = CurrentAlpha;
                    ActiveSliderLabel.Text = $"Alpha: {CurrentAlpha:F2}";
                    break;

                case ContextSliderType.Noise:
                    ActiveSlider.Minimum = 0;
                    ActiveSlider.Maximum = 1;
                    ActiveSlider.Value = CurrentNoise;
                    ActiveSliderLabel.Text = $"Noise: {CurrentNoise:P0}";
                    break;

                case ContextSliderType.EdgeBlend:
                    ActiveSlider.Minimum = 0;
                    ActiveSlider.Maximum = 100;
                    ActiveSlider.Value = BoundingBoxEdgeBlend;
                    ActiveSliderLabel.Text = $"Edge Blend: {BoundingBoxEdgeBlend:F0}%";
                    break;
            }
        }
        finally
        {
            _isConfiguringSlider = false;
        }
    }

    private void ActiveSlider_ValueChanged(object? sender, ValueChangedEventArgs e)
    {
        if (_isConfiguringSlider)
        {
            return;
        }

        switch (_activeSliderType)
        {
            case ContextSliderType.BrushSize:
                CurrentBrushSize = e.NewValue;
                ActiveSliderLabel.Text = $"Size: {e.NewValue:F0}";
                break;

            case ContextSliderType.MaskPadding:
                var intVal = (int)Math.Round(e.NewValue);
                SegmentationPadding = intVal;
                ActiveSliderLabel.Text = $"Padding: {intVal:+#;-#;0} px";
                break;

            case ContextSliderType.Alpha:
                CurrentAlpha = e.NewValue;
                ActiveSliderLabel.Text = $"Alpha: {e.NewValue:F2}";
                break;

            case ContextSliderType.Noise:
                CurrentNoise = e.NewValue;
                ActiveSliderLabel.Text = $"Noise: {e.NewValue:P0}";
                break;

            case ContextSliderType.EdgeBlend:
                var blendVal = Math.Round(e.NewValue);
                BoundingBoxEdgeBlend = blendVal;
                ActiveSliderLabel.Text = $"Edge Blend: {blendVal:F0}%";
                break;
        }

        ResetSliderTimer();
    }

    private void ShowHideActiveSlider(bool show, bool animate = true)
    {
        ActiveSliderContainer.AbortAnimation(SliderFadeAnimationName);

        if (show)
        {
            _isSliderShown = true;

            if (!ActiveSliderContainer.IsVisible)
            {
                ActiveSliderContainer.Opacity = 0;
                ActiveSliderContainer.IsVisible = true;
            }

            ActiveSliderContainer.InputTransparent = false;
            ResetSliderTimer();

            if (!animate)
            {
                ActiveSliderContainer.Opacity = 1;
                return;
            }

            ActiveSliderContainer.Animate(
                SliderFadeAnimationName,
                value => ActiveSliderContainer.Opacity = value,
                ActiveSliderContainer.Opacity,
                1,
                length: SliderFadeDurationMs,
                easing: Easing.CubicOut);
        }
        else
        {
            _isSliderShown = false;
            _activeSliderType = ContextSliderType.None;
            _sliderTimer?.Change(Timeout.Infinite, Timeout.Infinite);
            ActiveSliderContainer.InputTransparent = true;
            (BindingContext as ICanvasPageViewModel)?.ResetSelectedTextStyleUndoCapture();

            if (!animate || !ActiveSliderContainer.IsVisible)
            {
                ActiveSliderContainer.Opacity = 0;
                ActiveSliderContainer.IsVisible = false;
                return;
            }

            ActiveSliderContainer.Animate(
                SliderFadeAnimationName,
                value => ActiveSliderContainer.Opacity = value,
                ActiveSliderContainer.Opacity,
                0,
                length: SliderFadeDurationMs,
                easing: Easing.CubicIn,
                finished: (_, cancelled) =>
                {
                    if (!cancelled && !_isSliderShown)
                    {
                        ActiveSliderContainer.IsVisible = false;
                    }
                });
        }
    }

    public void ResetSliderTimer()
    {
        if (_sliderTimer == null)
        {
            _sliderTimer = new Timer(delegate
            {
                Dispatcher.Dispatch(() =>
                {
                    ShowHideActiveSlider(false);
                });
            }, null, 5000, -1);
        }
        else
        {
            _sliderTimer.Change(5000, -1);
        }
    }

    public void AutoHideBrushSizeSlider() => ResetSliderTimer();
    public void AutoHideAlphaSlider() => ResetSliderTimer();
    public void AutoHideNoiseSlider() => ResetSliderTimer();
    public void AutoHideMaskPaddingSlider() => ResetSliderTimer();
    public void AutoHideEdgeBlendSlider() => ResetSliderTimer();

    private void HideSliders(bool animate = true)
    {
        ShowHideActiveSlider(false, animate);
    }

    private void UpdateMaskLayer()
    {
        MaskCanvasView.AbortAnimation("FadeInOutMaskCanvasView");
        MaskCanvasView.Animate("FadeInOutMaskCanvasView", value => MaskCanvasView.Opacity = value, MaskCanvasView.Opacity, ShowMaskLayer ? 1 : 0, easing: Easing.CubicInOut);
    }

    private void ToolCollectionView_SelectedItemChanged(object? sender, SelectionChangedEventArgs e)
    {
        vibrate(HapticFeedbackType.Click);
    }

    private void vibrate(HapticFeedbackType type)
    {
        if (_hapticsEnabled &&
            HapticFeedback.Default.IsSupported)
        {
            HapticFeedback.Default.Perform(type);
        }
    }

    private void Vibrate_Button_Tapped(object? sender, TappedEventArgs e)
    {
        vibrate(HapticFeedbackType.Click);
    }

    private void OnCurrentToolChanged()
    {
        if (_currentLine != null)
        {
            _currentLine.Dispose();
            _currentLine = null;
            MaskCanvasView.InvalidateSurface();
        }

        if (_segmentationLine != null)
        {
            _segmentationLine.Dispose();
            _segmentationLine = null;
        }

        resetCanvasMultiTouchState();

        if (CurrentTool?.ContextButtons == null)
        {
            resetTextInteractionState(clearSelection: true, clearTapState: true);
            ShowBoundingBox = false;
            updateTextFlipButtonsVisibility();
            return;
        }

        if (CurrentTool.Type != ToolType.Text)
        {
            resetTextInteractionState(clearSelection: true, clearTapState: true);
        }

        ShowBoundingBox = CurrentTool.Type == ToolType.BoundingBox;

        HideSliders();

        BrushSizeButton.IsVisible = false;
        AlphaButton.IsVisible = false;
        ColorPaletteButton.IsVisible = false;
        BoundingBoxSizeButton.IsVisible = false;
        BoundingBoxEdgeBlendButton.IsVisible = false;
        AddRemoveButton.IsVisible = false;
        NoiseButton.IsVisible = false;
        MaskPaddingButton.IsVisible = false;

        foreach (var contextButton in CurrentTool.ContextButtons)
        {
            switch (contextButton)
            {
                case ContextButtonType.BrushSize:
                    BrushSizeButton.IsVisible = true;
                    break;
                case ContextButtonType.Alpha:
                    AlphaButton.IsVisible = true;
                    break;
                case ContextButtonType.ColorPicker:
                    ColorPaletteButton.IsVisible = true;
                    break;
                case ContextButtonType.BoundingBoxSize:
                    BoundingBoxSizeButton.IsVisible = true;
                    break;
                case ContextButtonType.EdgeBlend:
                    BoundingBoxEdgeBlendButton.IsVisible = true;
                    break;
                case ContextButtonType.AddRemove:
                    AddRemoveButton.IsVisible = true;
                    break;
                case ContextButtonType.Noise:
                    NoiseButton.IsVisible = true;
                    break;
                case ContextButtonType.MaskPadding:
                    MaskPaddingButton.IsVisible = true;
                    break;
                default:
                    break;
            }
        }

        updateTextFlipButtonsVisibility();
    }

    private void disposeTimers()
    {
        _sliderTimer?.Dispose();
        _sliderTimer = null;
    }
}
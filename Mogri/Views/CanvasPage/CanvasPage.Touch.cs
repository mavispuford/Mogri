using Mogri.Enums;
using Mogri.Helpers;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui;

namespace Mogri.Views;

/// <summary>
/// Canvas page partial that handles non-text touch routing for drawing, segmentation, eyedropper,
/// bounding-box interactions, and two-finger pinch-zoom/pan across all tools.
/// </summary>
public partial class CanvasPage
{
    // Active canvas drawing state.
    private MaskLineViewModel? _currentLine;
    private MaskLineViewModel? _segmentationLine;

    // Multi-touch pinch-zoom/pan state.
    private readonly Dictionary<long, SKPoint> _activeViewportTouches = new();
    private bool _isCanvasPinchPanActive;
    private bool _pinchTransformUpdatePending;
    private bool _suppressSingleTouchUntilAllReleased;
    private long? _activePrimaryTouchId;
    private SKPoint _pinchStartMidpoint;
    private float _pinchStartDistance;
    private double _pinchStartScale = 1.0;
    private double _pinchStartTranslationX;
    private double _pinchStartTranslationY;
    private bool _hasPreTouchBoundingBox;
    private SKRect _preTouchBoundingBox;
    private SKPoint _preTouchBoundingBoxAnchor;
    private Color? _preTouchColor;

    private void OnTouchTemporarySurface(object? sender, SKTouchEventArgs e)
    {
        HideSliders();

        if (CurrentTool == null)
        {
            e.Handled = true;
            return;
        }

        var location = e.Location;

        var viewportLocation = toViewportPoint(location);
        var isTouchEnding = e.ActionType is SKTouchAction.Released or SKTouchAction.Cancelled ||
                            (e.ActionType == SKTouchAction.Exited && !e.InContact);

        if (e.ActionType == SKTouchAction.Pressed)
        {
            _activeViewportTouches[e.Id] = viewportLocation;
        }
        else if (e.ActionType == SKTouchAction.Moved && _activeViewportTouches.ContainsKey(e.Id))
        {
            _activeViewportTouches[e.Id] = viewportLocation;
        }

        float scale = 1f;
        var viewWidth = TemporaryCanvasView.CanvasSize.Width > 0 ? TemporaryCanvasView.CanvasSize.Width : MaskCanvasView.CanvasSize.Width;

        if (Bitmap != null && viewWidth > 0)
        {
            scale = (float)Bitmap.Width / viewWidth;
        }

        var imageLocation = new SKPoint(location.X * scale, location.Y * scale);

        // Preserve two-finger pinch/rotate for selected text elements.
        if (CurrentTool.Type == ToolType.Text && _textInteraction.SelectedTextElement != null)
        {
            if (isTouchEnding)
            {
                _activeViewportTouches.Remove(e.Id);
            }

            if (!handleTextToolTouch(e, location, imageLocation))
            {
                TemporaryCanvasView.InvalidateSurface();
            }

            e.Handled = true;
            return;
        }

        if (_activeViewportTouches.Count >= 2 && !isTouchEnding)
        {
            if (!_isCanvasPinchPanActive)
            {
                cancelActiveSingleTouchForPinch();
                beginCanvasPinchPan();
            }

            scheduleCanvasPinchPanUpdate();
            e.Handled = true;
            return;
        }

        if (isTouchEnding)
        {
            _activeViewportTouches.Remove(e.Id);

            if (_isCanvasPinchPanActive && _activeViewportTouches.Count >= 2)
            {
                // Re-anchor remaining fingers if 3+ fingers were down.
                beginCanvasPinchPan();
                e.Handled = true;
                return;
            }

            if (_isCanvasPinchPanActive)
            {
                _isCanvasPinchPanActive = false;
                _pinchTransformUpdatePending = false;
                if (_activeViewportTouches.Count == 0)
                {
                    _suppressSingleTouchUntilAllReleased = false;
                    _activePrimaryTouchId = null;
                }

                e.Handled = true;
                return;
            }

            if (_suppressSingleTouchUntilAllReleased)
            {
                if (_activeViewportTouches.Count == 0)
                {
                    _suppressSingleTouchUntilAllReleased = false;
                    _activePrimaryTouchId = null;
                }

                e.Handled = true;
                return;
            }
        }
        else if (_isCanvasPinchPanActive || _suppressSingleTouchUntilAllReleased)
        {
            e.Handled = true;
            return;
        }

        if (CurrentTool.Type == ToolType.Text)
        {
            if (!handleTextToolTouch(e, location, imageLocation))
            {
                TemporaryCanvasView.InvalidateSurface();
            }

            e.Handled = true;
            return;
        }

        if (e.ActionType == SKTouchAction.Pressed)
        {
            _activePrimaryTouchId = e.Id;
            capturePreTouchState();
        }

        if (!_activePrimaryTouchId.HasValue || _activePrimaryTouchId.Value != e.Id)
        {
            e.Handled = true;
            return;
        }

        // InContact == Finger currently touching down
        if (e.InContact && !isTouchEnding)
        {
            switch (CurrentTool.Type)
            {
                case ToolType.BoundingBox:
                    if (ShowBoundingBox &&
                        BoundingBox.Width > 0 &&
                        BoundingBox.Height > 0 &&
                        BoundingBox.Contains(location))
                    {
                        var (dragViewWidth, dragViewHeight) = getEffectiveBoundingBoxCanvasBounds();
                        var clampedBox = BoundingBoxGeometryHelper.ClampDraggedBox(BoundingBox, location, dragViewWidth, dragViewHeight);
                        if (!clampedBox.IsEmpty)
                        {
                            BoundingBox = clampedBox;
                            updateBoundingBoxAnchorFromCurrentBox(dragViewWidth, dragViewHeight);
                        }
                    }

                    break;
                case ToolType.Eyedropper:
                    if (Bitmap != null && TemporaryCanvasView.Width > 0 && TemporaryCanvasView.Height > 0)
                    {
                        var x = (int)((location.X / TemporaryCanvasView.Width) * Bitmap.Width);
                        var y = (int)((location.Y / TemporaryCanvasView.Height) * Bitmap.Height);

                        if (x >= 0 && x < Bitmap.Width && y >= 0 && y < Bitmap.Height)
                        {
                            var pixelColor = Bitmap.GetPixel(x, y);
                            CurrentColor = pixelColor.ToMauiColor();
                        }
                    }

                    break;
                case ToolType.PaintBrush:
                case ToolType.Eraser:
                    ShowMaskLayer = true;

                    if (_currentLine == null)
                    {
                        _currentLine = new()
                        {
                            CanvasActionType = CanvasActionType.Mask,
                            Alpha = (float)CurrentAlpha,
                            BrushSize = (float)CurrentBrushSize * scale,
                            TouchScale = scale,
                            Color = CurrentColor,
                            Noise = CurrentNoise,
                            MaskEffect = CurrentTool?.Effect ?? MaskEffect.Paint
                        };
                    }

                    _currentLine.Path.Add(imageLocation);

                    if (_currentLine.MaskEffect == MaskEffect.Erase)
                    {
                        MaskCanvasView.InvalidateSurface();
                    }

                    break;
                case ToolType.MagicWand:
                    ShowMaskLayer = true;

                    _segmentationLine ??= new()
                    {
                        CanvasActionType = CanvasActionType.Mask,
                        Alpha = .75f,
                        BrushSize = 10f * scale,
                        TouchScale = scale,
                        Color = Colors.White,
                        Noise = CurrentNoise,
                        MaskEffect = MaskEffect.Paint
                    };

                    _segmentationLine.Path.Add(imageLocation);

                    break;
            }
        }
        else if (isTouchEnding)
        {
            var isPrimaryTouch = _activePrimaryTouchId.HasValue && _activePrimaryTouchId.Value == e.Id;
            var shouldCommit = e.ActionType == SKTouchAction.Released && isPrimaryTouch;

            if (_currentLine != null && isPrimaryTouch)
            {
                if (shouldCommit && CanvasActions != null)
                {
                    _currentLine.FinalizePath();
                    _currentLine.Order = GetNextCanvasOrder();
                    CanvasActions.Add(_currentLine);
                }
                else
                {
                    _currentLine.Dispose();
                }

                _currentLine = null;
                MaskCanvasView.InvalidateSurface();
            }

            if (CurrentTool.Type == ToolType.MagicWand && isPrimaryTouch)
            {
                if (shouldCommit && _segmentationLine != null)
                {
                    if (_segmentationLine.Path.Count > 1)
                    {
                        var left = _segmentationLine.Path.Min(p => p.X);
                        var right = _segmentationLine.Path.Max(p => p.X);
                        var top = _segmentationLine.Path.Min(p => p.Y);
                        var bottom = _segmentationLine.Path.Max(p => p.Y);

                        var bounds = new SKRect(left, top, right, bottom);

                        var zoomScale = Math.Max(1f, (float)MaskGrid.Scale);
                        var tapThreshold = (10f * scale) / zoomScale;

                        if (bounds.Size.Width < tapThreshold &&
                            bounds.Size.Height < tapThreshold)
                        {
                            DoSegmentationCommand?.Execute([imageLocation]);
                        }
                        else
                        {
                            var topLeft = new SKPoint(left, top);
                            var bottomRight = new SKPoint(right, bottom);

                            DoSegmentationCommand?.Execute([topLeft, bottomRight]);
                        }
                    }
                    else
                    {
                        DoSegmentationCommand?.Execute([imageLocation]);
                    }
                }

                _segmentationLine?.Dispose();
                _segmentationLine = null;
            }

            if (_activeViewportTouches.Count == 0)
            {
                _activePrimaryTouchId = null;
                clearPreTouchState();
            }
        }

        TemporaryCanvasView.InvalidateSurface();
        e.Handled = true;
    }

    private SKPoint toViewportPoint(SKPoint canvasLocation)
    {
        var localInGrid = new SKPoint(
            canvasLocation.X + (float)TemporaryCanvasView.X,
            canvasLocation.Y + (float)TemporaryCanvasView.Y);

        return CanvasZoomHelper.LocalToViewport(
            localInGrid,
            MaskGrid.Width,
            MaskGrid.Height,
            MaskGrid.Scale,
            MaskGrid.TranslationX,
            MaskGrid.TranslationY);
    }

    private void capturePreTouchState()
    {
        _hasPreTouchBoundingBox = CurrentTool?.Type == ToolType.BoundingBox;
        _preTouchBoundingBox = BoundingBox;
        _preTouchBoundingBoxAnchor = _normalizedBoundingBoxAnchor;
        _preTouchColor = CurrentTool?.Type == ToolType.Eyedropper ? CurrentColor : null;
    }

    private void clearPreTouchState()
    {
        _hasPreTouchBoundingBox = false;
        _preTouchColor = null;
    }

    private void cancelActiveSingleTouchForPinch()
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

        if (_hasPreTouchBoundingBox)
        {
            BoundingBox = _preTouchBoundingBox;
            _normalizedBoundingBoxAnchor = _preTouchBoundingBoxAnchor;
        }

        if (_preTouchColor != null)
        {
            CurrentColor = _preTouchColor;
        }

        clearPreTouchState();

        if (CurrentTool?.Type == ToolType.Text)
        {
            resetTextInteractionState(clearSelection: false, clearTapState: false);
        }

        TemporaryCanvasView.InvalidateSurface();
    }

    private void beginCanvasPinchPan()
    {
        if (!tryGetTwoViewportPoints(out var first, out var second))
        {
            return;
        }

        ZoomContainer.CancelAnimations();

        _pinchStartMidpoint = new SKPoint((first.X + second.X) / 2f, (first.Y + second.Y) / 2f);
        _pinchStartDistance = getPointDistance(first, second);
        _pinchStartScale = Math.Max(CanvasZoomHelper.MinScale, MaskGrid.Scale);
        _pinchStartTranslationX = MaskGrid.TranslationX;
        _pinchStartTranslationY = MaskGrid.TranslationY;
        _isCanvasPinchPanActive = true;
        _pinchTransformUpdatePending = false;
        _suppressSingleTouchUntilAllReleased = true;
        _activePrimaryTouchId = null;
    }

    private void scheduleCanvasPinchPanUpdate()
    {
        // Defer transform application until after synchronous multi-pointer events from the same
        // MotionEvent are converted into viewport coordinates using a single consistent transform snapshot.
        if (_pinchTransformUpdatePending)
        {
            return;
        }

        _pinchTransformUpdatePending = true;
        Dispatcher.Dispatch(() =>
        {
            _pinchTransformUpdatePending = false;
            if (_isCanvasPinchPanActive)
            {
                updateCanvasPinchPan();
            }
        });
    }

    private void updateCanvasPinchPan()
    {
        if (!tryGetTwoViewportPoints(out var first, out var second))
        {
            return;
        }

        var currentMidpoint = new SKPoint((first.X + second.X) / 2f, (first.Y + second.Y) / 2f);
        var currentDistance = getPointDistance(first, second);

        var (newScale, newTx, newTy) = CanvasZoomHelper.CalculatePinchTransform(
            _pinchStartMidpoint,
            _pinchStartDistance,
            _pinchStartScale,
            _pinchStartTranslationX,
            _pinchStartTranslationY,
            currentMidpoint,
            currentDistance,
            MaskGrid.Width,
            MaskGrid.Height);

        ZoomContainer.ApplyTransform(newScale, newTx, newTy);
    }

    private bool tryGetTwoViewportPoints(out SKPoint first, out SKPoint second)
    {
        first = default;
        second = default;

        if (_activeViewportTouches.Count < 2)
        {
            return false;
        }

        using var enumerator = _activeViewportTouches.Values.GetEnumerator();
        if (!enumerator.MoveNext())
        {
            return false;
        }

        first = enumerator.Current;
        if (!enumerator.MoveNext())
        {
            return false;
        }

        second = enumerator.Current;
        return true;
    }

    private void resetCanvasMultiTouchState()
    {
        _activeViewportTouches.Clear();
        _isCanvasPinchPanActive = false;
        _pinchTransformUpdatePending = false;
        _suppressSingleTouchUntilAllReleased = false;
        _activePrimaryTouchId = null;
        clearPreTouchState();
    }

    private int GetNextCanvasOrder()
    {
        var nextCanvasActionOrder = CanvasActions?.Count > 0
            ? CanvasActions.Max(canvasAction => canvasAction.Order) + 1
            : 0;
        var nextTextOrder = TextElements?.Count > 0
            ? checked((int)(TextElements.Max(textElement => textElement.Order) + 1))
            : 0;

        return Math.Max(nextCanvasActionOrder, nextTextOrder);
    }
}

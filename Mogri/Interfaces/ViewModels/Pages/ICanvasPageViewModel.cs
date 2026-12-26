using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.ViewModels;
using SkiaSharp;
using System.Collections.ObjectModel;
using Mogri.Models;

namespace Mogri.Interfaces.ViewModels.Pages;

public interface ICanvasPageViewModel : IPageViewModel
{
    List<IPaintingToolViewModel> AvailableTools { get; set; }

    IPaintingToolViewModel CurrentTool { get; set; }

    double CurrentAlpha { get; set; }

    double CurrentBrushSize { get; set; }

    double CurrentNoise { get; set; }

    Color CurrentColor { get; set; }

    SKRect BoundingBox { get; set; }

    double BoundingBoxScale { get; set; }

    float BoundingBoxSize { get; set; }

    double BoundingBoxEdgeBlend { get; set; }

    bool IsBusy { get; set; }

    ObservableCollection<CanvasActionViewModel> CanvasActions { get; set; }

    ObservableCollection<TextElementViewModel> TextElements { get; set; }

    Color PaletteIconColor { get; set; }


    bool ShowMaskLayer { get; set; }

    bool HasMaskActions { get; set; }

    SKBitmap? SourceBitmap { get; set; }

    bool SegmentationAdd { get; }

    string SegmentationModeLabel { get; }

    string AlphaLabel { get; }

    bool IsNoiseActive { get; }

    string NoiseLabel { get; }

    bool HasCommittedMagicWandFill { get; set; }

    bool ShowMagicWandHint { get; }

    string MagicWandHintText { get; }

    SKBitmap? SegmentationBitmap { get; set; }

    int SegmentationPadding { get; set; }

    bool SettingSegmentationImage { get; set; }

    bool HasSegmentationImage { get; set; }

    TextElementViewModel? SelectedTextElement { get; set; }

    bool HasSelectedText { get; }

    bool CanUndo { get; }

    bool CanRedo { get; }

    IAsyncRelayCommand UndoCommand { get; }

    IAsyncRelayCommand RedoCommand { get; }

    IAsyncRelayCommand ClearCommand { get; }

    bool ShowContextMenu { get; set; }

    bool GettingColorPalette { get; set; }

    bool ShowActions { get; set; }

    IAsyncRelayCommand BeginCropImageRectCommand { get; }

    IAsyncRelayCommand BeginCropImageRectWithOptionsCommand { get; }

    IRelayCommand ChangeBoundingBoxSizeCommand { get; }

    IAsyncRelayCommand PrepareForSavingCommand { get; set; }

    IAsyncRelayCommand<CanvasCaptureResult> FinishSavingCommand { get; }

    IAsyncRelayCommand<CanvasCaptureResult> FinishSendingToImageToImageCommand { get; }

    IAsyncRelayCommand<CanvasCaptureResult> FinishCroppingWithBoundingBoxCommand { get; }

    IAsyncRelayCommand ShowColorPickerCommand { get; }

    IAsyncRelayCommand ShowMediaPickerCommand { get; }

    IAsyncRelayCommand SaveCommand { get; }

    IAsyncRelayCommand SendToImageToImageCommand { get; }

    IAsyncRelayCommand SendToImageToImageWithOptionsCommand { get; }

    IRelayCommand ToggleMaskLayerVisibilityCommand { get; }

    IRelayCommand<IPaintingToolViewModel> SelectToolCommand { get; }

    IAsyncRelayCommand<SKPoint[]> DoSegmentationCommand { get; }

    IAsyncRelayCommand ApplySegmentationMaskCommand { get; }

    IAsyncRelayCommand InvertSegmentationMaskCommand { get; }

    IRelayCommand ClearSegmentationMaskCommand { get; }

    IRelayCommand ToggleSegmentationAddCommand { get; }

    IRelayCommand ToggleActionsVisibilityCommand { get; }

    IRelayCommand? ResetZoomCommand { get; set; }

    IRelayCommand? FlipSelectedTextHorizontallyCommand { get; set; }

    IRelayCommand? FlipSelectedTextVerticallyCommand { get; set; }

    double ZoomScale { get; set; }

    bool IsZoomed { get; }

    string ZoomLabel { get; }

    IAsyncRelayCommand SetResolutionCommand { get; }

    IAsyncRelayCommand ShowHistoryCommand { get; }

    IAsyncRelayCommand ApplyPaintAndMasksCommand { get; }

    IAsyncRelayCommand<SKPoint> AddTextCommand { get; }

    IRelayCommand<TextElementViewModel> DeleteTextCommand { get; }

    IAsyncRelayCommand<TextElementViewModel> EditTextCommand { get; }

    IAsyncRelayCommand EditSelectedTextCommand { get; }

    IRelayCommand DeleteSelectedTextCommand { get; }

    IAsyncRelayCommand PatchCommand { get; }

    bool PreserveZoomOnNextBitmapChange { get; set; }

    void ResetSelectedTextStyleUndoCapture();
}

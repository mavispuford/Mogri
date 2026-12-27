using CommunityToolkit.Mvvm.Input;

namespace Mogri.Interfaces.ViewModels.Pages;

/// <summary>
/// ViewModel contract for configuring image-to-image strength, source/mask images, mask blur, and upload resizing.
/// </summary>
public interface IImageToImageSettingsPageViewModel : IPageViewModel
{
    bool FitImageClientSide { get; set; }

    bool IsLoadingInitImage { get; set; }

    bool IsLoadingMaskImage { get; set; }

    double Strength { get; set; }

    string StrengthText { get; set; }

    bool IsOriginalStrength { get; set; }

    bool CanDecrementStrength { get; set; }

    bool CanIncrementStrength { get; set; }

    string? MaskBlur { get; set; }

    string? MaskBlurPlaceholder { get; set; }

    bool HasInitImage { get; set; }

    bool HasMaskImage { get; set; }

    bool IsMaskSectionVisible { get; set; }

    bool IsAdvancedExpanded { get; set; }

    string AdvancedSummaryText { get; set; }

    ImageSource? InitImageSource { get; set; }

    ImageSource? MaskImageSource { get; set; }

    IAsyncRelayCommand ResetValuesCommand { get; }

    IAsyncRelayCommand CancelCommand { get; }

    IAsyncRelayCommand ConfirmSettingsCommand { get; }

    IAsyncRelayCommand<bool> ShowMediaPickerCommand { get; }

    IRelayCommand ClearInitImageCommand { get; }

    IRelayCommand ClearMaskImageCommand { get; }

    IAsyncRelayCommand EditOnCanvasCommand { get; }

    IRelayCommand ToggleAdvancedCommand { get; }

    IRelayCommand DecrementStrengthCommand { get; }

    IRelayCommand IncrementStrengthCommand { get; }

    IRelayCommand CommitStrengthTextCommand { get; }
}

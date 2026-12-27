using CommunityToolkit.Mvvm.Input;
using Mogri.Enums;
using Mogri.Models;

namespace Mogri.Interfaces.ViewModels.Pages;

/// <summary>
/// Defines the bindable contract for the Generation Settings page.
/// </summary>
public interface IGenerationSettingsPageViewModel : IPageViewModel
{
    ModelType SelectedModelType { get; set; }

    List<ModelTypeOption> AvailableModelTypeOptions { get; }

    ModelTypeOption? SelectedModelTypeOption { get; set; }

    string SelectedModelTypeDisplayText { get; }

    bool IsModelTypeUnverified { get; }

    IRelayCommand ExpandAdvancedCommand { get; }

    bool IsAdvancedExpanded { get; set; }

    IRelayCommand ToggleAdvancedCommand { get; }

    string AdvancedSummaryText { get; }

    List<string> AvailableSchedulers { get; set; }

    string? Scheduler { get; set; }

    List<IModelViewModel> AvailableModelValues { get; set; }

    List<string> AvailableSamplerValues { get; set; }

    List<string> AvailableUpscaleLevelValues { get; set; }

    List<string> AvailableUpscalerValues { get; set; }

    double ImagesCount { get; set; }

    string ImagesSummaryText { get; }

    string AdvancedBatchSummary { get; }

    bool IsImagesControlVisible { get; }

    bool IsBatchCountVisible { get; }

    bool IsBatchSizeVisible { get; }

    string? BatchCount { get; set; }

    string? BatchSize { get; set; }

    double BatchCountSliderValue { get; set; }

    double BatchSizeSliderValue { get; set; }

    string? Steps { get; set; }

    string? StepsPlaceholder { get; set; }

    string? CfgScale { get; set; }

    string? CfgScalePlaceholder { get; set; }

    string? DistilledCfgScale { get; set; }

    string? DistilledCfgScalePlaceholder { get; set; }

    string DistilledCfgScaleLabel { get; }

    bool IsDistilledCfgScaleVisible { get; set; }

    bool IsVaeVisible { get; set; }

    bool IsTextEncoderVisible { get; set; }

    IModelViewModel? Model { get; set; }

    string SelectedModelDisplayText { get; }

    string? SelectedModelFolderText { get; }

    bool HasSelectedModelFolder { get; }

    bool HasSelectedModel { get; }

    IAsyncRelayCommand SelectModelCommand { get; }

    string? Sampler { get; set; }

    string? Width { get; set; }

    string? Height { get; set; }

    string? Seed { get; set; }

    bool IsSeedLocked { get; }

    string LockedSeedDisplayText { get; }

    IRelayCommand RandomizeSeedCommand { get; }

    bool EnableUpscaling { get; set; }

    string UpscalingSubtitle { get; }

    bool IsUpscalerVisible { get; }

    bool IsUpscaleLevelVisible { get; }

    string? Upscaler { get; set; }

    string? UpscaleLevel { get; set; }

    string? UpscaleSteps { get; set; }

    string? UpscaleStepsPlaceholder { get; set; }

    bool IsHiresFixStepsVisible { get; set; }

    bool EnableTiling { get; set; }

    bool IsSeamlessVisible { get; set; }

    IAsyncRelayCommand ResetValuesCommand { get; }

    IAsyncRelayCommand CancelCommand { get; }

    IAsyncRelayCommand ConfirmSettingsCommand { get; }

    IAsyncRelayCommand ShowResolutionSelectCommand { get; }

    IAsyncRelayCommand SavePresetCommand { get; }

    IAsyncRelayCommand LoadPresetCommand { get; }

    IAsyncRelayCommand DeletePresetCommand { get; }

    bool HasPresets { get; }

    List<string> AvailablePresets { get; set; }

    BackendCapabilities CurrentCapabilities { get; }

    List<string> AvailableVaes { get; set; }

    string? Vae { get; set; }

    string SelectedVaeDisplayText { get; }

    string? SelectedVaeFolderText { get; }

    bool HasSelectedVaeFolder { get; }

    IAsyncRelayCommand SelectVaeCommand { get; }

    List<string> AvailableTextEncoders { get; set; }

    string? TextEncoder { get; set; }

    string SelectedTextEncoderDisplayText { get; }

    string? SelectedTextEncoderFolderText { get; }

    bool HasSelectedTextEncoderFolder { get; }

    IAsyncRelayCommand SelectTextEncoderCommand { get; }
}

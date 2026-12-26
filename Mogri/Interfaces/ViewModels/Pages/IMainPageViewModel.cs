using CommunityToolkit.Mvvm.Input;
using Mogri.Models;
using System.Collections.ObjectModel;

namespace Mogri.Interfaces.ViewModels.Pages;

public interface IMainPageViewModel : IPageViewModel
{
    bool HasInitImage { get; set; }
    string? Prompt { get; set; }
    string? NegativePrompt { get; set; }
    float Progress { get; set; }
    bool ServerConnected { get; set; }
    bool IsGenerating { get; }
    bool ShowCancelButton { get; }
    string ActiveBackendName { get; }
    string ModelChipText { get; }
    bool HasModelChip { get; }
    string SizeChipText { get; }
    bool HasSizeChip { get; }
    string SourceChipText { get; }
    bool HasSourceChip { get; }
    string StylesChipText { get; }
    bool HasStylesChip { get; }
    string LorasChipText { get; }
    bool HasLorasChip { get; }
    string SeedChipText { get; }
    bool HasSeedChip { get; }
    string UpscaleChipText { get; }
    bool HasUpscaleChip { get; }
    bool ShowDisconnectedBanner { get; }
    string DisconnectedBannerMessage { get; }
    BackendCapabilities CurrentCapabilities { get; }
    ObservableCollection<IResultItemViewModel> Results { get; set; }
    IAsyncRelayCommand CreateCommand { get; }
    IAsyncRelayCommand CancelCommand { get; }
    IAsyncRelayCommand RetryConnectionCommand { get; }
    IRelayCommand ClearSourceImageCommand { get; }
    IRelayCommand ClearSeedCommand { get; }
    IAsyncRelayCommand ShowImageToImageSettingsCommand { get; }
    IAsyncRelayCommand ShowPromptSettingsCommand { get; }
    IAsyncRelayCommand ShowAppSettingsCommand { get; }
    IAsyncRelayCommand ShowPromptPageCommand { get; }
    IAsyncRelayCommand ShowHistoryCommand { get; }
    IAsyncRelayCommand ShowConnectivityStatusCommand { get; }
    IAsyncRelayCommand NavigateToAboutPageCommand { get; }
}

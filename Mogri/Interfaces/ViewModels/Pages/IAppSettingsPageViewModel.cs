using CommunityToolkit.Mvvm.Input;

namespace Mogri.Interfaces.ViewModels.Pages;

/// <summary>
/// Contract for the application settings page ViewModel managing per-backend connection settings.
/// </summary>
public interface IAppSettingsPageViewModel : IPageViewModel
{
    string ServerUrl { get; set; }

    IReadOnlyList<string> AvailableBackends { get; }

    string SelectedBackend { get; set; }

    bool IsComfyCloudSelected { get; }
    
    bool IsServerUrlVisible { get; }

    string ComfyCloudApiKey { get; set; }
    
    string CustomAuthHeaderName { get; set; }
    
    string CustomAuthHeaderValue { get; set; }

    bool IsTestingConnection { get; }

    string? ConnectionTestMessage { get; }

    bool HasConnectionTestResult { get; }

    bool IsConnectionTestSuccess { get; }

    IAsyncRelayCommand TestConnectionCommand { get; }

    IAsyncRelayCommand ResetValuesCommand { get; }

    IAsyncRelayCommand CancelCommand { get; }

    IAsyncRelayCommand ConfirmSettingsCommand { get; }
}

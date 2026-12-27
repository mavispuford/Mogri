using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Helpers;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.Models;

namespace Mogri.ViewModels;

/// <summary>
/// ViewModel for configuring per-backend connection URLs and credentials.
/// </summary>
public partial class AppSettingsPageViewModel : PageViewModel, IAppSettingsPageViewModel
{
    private readonly IBackendRegistry _backendRegistry;
    private readonly IBackendConnectionSettingsService _connectionSettingsService;
    private readonly IPopupService _popupService;
    private readonly Dictionary<string, BackendConnectionSettings> _initialSettingsByBackend = new(StringComparer.Ordinal);
    private readonly Dictionary<string, BackendConnectionSettings> _draftSettingsByBackend = new(StringComparer.Ordinal);
    private CancellationTokenSource? _testConnectionCts;
    private bool _isLoaded;

    [ObservableProperty]
    public partial string ServerUrl { get; set; } = string.Empty;

    [ObservableProperty]
    public partial IReadOnlyList<string> AvailableBackends { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsComfyCloudSelected))]
    [NotifyPropertyChangedFor(nameof(IsServerUrlVisible))]
    public partial string SelectedBackend { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ComfyCloudApiKey { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CustomAuthHeaderName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string CustomAuthHeaderValue { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool IsTestingConnection { get; set; }

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(HasConnectionTestResult))]
    public partial string? ConnectionTestMessage { get; set; }

    [ObservableProperty]
    public partial bool IsConnectionTestSuccess { get; set; }

    public bool HasConnectionTestResult => !string.IsNullOrWhiteSpace(ConnectionTestMessage);

    public bool IsComfyCloudSelected => BackendConnectionHelper.IsComfyCloudBackend(SelectedBackend);
    public bool IsServerUrlVisible => !IsComfyCloudSelected;

    public AppSettingsPageViewModel(
        ILoadingCoordinator loadingCoordinator,
        IBackendRegistry backendRegistry,
        IBackendConnectionSettingsService connectionSettingsService,
        IPopupService popupService,
        INavigationService navigationService) : base(loadingCoordinator, navigationService)
    {
        _backendRegistry = backendRegistry ?? throw new ArgumentNullException(nameof(backendRegistry));
        _connectionSettingsService = connectionSettingsService ?? throw new ArgumentNullException(nameof(connectionSettingsService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));

        AvailableBackends = _backendRegistry.GetAllBackends().Select(b => b.Name).ToList();
        SelectedBackend = _connectionSettingsService.GetSelectedBackend(
            AvailableBackends.FirstOrDefault() ?? Constants.BackendNames.SdForgeNeo);
    }

    public override async Task OnNavigatedToAsync()
    {
        await base.OnNavigatedToAsync();

        if (_isLoaded)
        {
            return;
        }

        await loadAllSettingsAsync();
    }

    public override async Task OnNavigatedFromAsync()
    {
        cancelConnectionTest();
        await base.OnNavigatedFromAsync();
    }

    partial void OnSelectedBackendChanged(string oldValue, string newValue)
    {
        clearConnectionTestResult();

        if (!_isLoaded)
        {
            return;
        }

        if (!string.IsNullOrEmpty(oldValue))
        {
            saveFieldsToDraft(oldValue);
        }

        loadFieldsFromDraft(newValue);
    }

    partial void OnServerUrlChanged(string value)
    {
        clearConnectionTestResult();
    }

    partial void OnComfyCloudApiKeyChanged(string value)
    {
        clearConnectionTestResult();
    }

    partial void OnCustomAuthHeaderNameChanged(string value)
    {
        clearConnectionTestResult();
    }

    partial void OnCustomAuthHeaderValueChanged(string value)
    {
        clearConnectionTestResult();
    }

    [RelayCommand]
    private async Task Cancel()
    {
        cancelConnectionTest();
        await NavigationService.GoBackAsync();
    }

    public override bool OnBackButtonPressed()
    {
        CancelCommand.Execute(null);
        return true;
    }

    [RelayCommand]
    private async Task TestConnection()
    {
        cancelConnectionTest();

        var draft = new BackendConnectionSettings
        {
            ServerUrl = ServerUrl,
            AuthHeaderName = CustomAuthHeaderName,
            AuthHeaderValue = CustomAuthHeaderValue,
            ComfyCloudApiKey = ComfyCloudApiKey
        };

        string? validationError;
        if (BackendConnectionHelper.IsComfyCloudBackend(SelectedBackend))
        {
            if (string.IsNullOrWhiteSpace(draft.ComfyCloudApiKey))
            {
                setConnectionTestResult(false, "Comfy Cloud API key is required.");
                return;
            }

            if (!BackendConnectionHelper.TryValidateApiKey(draft.ComfyCloudApiKey, out validationError))
            {
                setConnectionTestResult(false, validationError ?? "Invalid Comfy Cloud API key.");
                return;
            }
        }
        else
        {
            if (!BackendConnectionHelper.TryValidateServerUrl(draft.ServerUrl, out _, out validationError))
            {
                setConnectionTestResult(false, validationError ?? "Invalid server URL.");
                return;
            }

            if (!BackendConnectionHelper.TryValidateCustomAuthHeader(draft.AuthHeaderName, draft.AuthHeaderValue, out validationError))
            {
                setConnectionTestResult(false, validationError ?? "Invalid auth header settings.");
                return;
            }
        }

        var backend = _backendRegistry.GetBackend(SelectedBackend);
        if (backend == null)
        {
            setConnectionTestResult(false, "Selected backend is not available.");
            return;
        }

        using var cts = new CancellationTokenSource();
        var token = cts.Token;
        var previousCts = Interlocked.Exchange(ref _testConnectionCts, cts);
        previousCts?.Cancel();

        IsTestingConnection = true;
        ConnectionTestMessage = null;
        IsConnectionTestSuccess = false;

        try
        {
            var result = await backend.TestConnectionAsync(draft, token);
            if (!token.IsCancellationRequested)
            {
                setConnectionTestResult(result.IsSuccess, result.Message);
            }
        }
        catch (OperationCanceledException)
        {
            // Superseded by another test, input edit, or navigation.
        }
        catch (Exception ex)
        {
            if (!token.IsCancellationRequested)
            {
                setConnectionTestResult(false, UserErrorMessageHelper.FromException(ex, "Connection test failed.").Message);
            }
        }
        finally
        {
            if (ReferenceEquals(Interlocked.CompareExchange(ref _testConnectionCts, null, cts), cts))
            {
                IsTestingConnection = false;
            }
        }
    }

    [RelayCommand]
    private async Task ConfirmSettings()
    {
        cancelConnectionTest();

        if (!_isLoaded && !await loadAllSettingsAsync())
        {
            return;
        }

        if (!string.IsNullOrEmpty(SelectedBackend))
        {
            saveFieldsToDraft(SelectedBackend);
        }

        var backendsToValidate = new List<string>();
        if (!string.IsNullOrEmpty(SelectedBackend))
        {
            backendsToValidate.Add(SelectedBackend);
        }

        foreach (var (backendName, draft) in _draftSettingsByBackend)
        {
            if (string.Equals(backendName, SelectedBackend, StringComparison.Ordinal))
            {
                continue;
            }

            var initial = _initialSettingsByBackend.GetValueOrDefault(backendName) ?? new BackendConnectionSettings();
            if (!draft.IsEquivalentTo(initial))
            {
                backendsToValidate.Add(backendName);
            }
        }

        foreach (var backendName in backendsToValidate)
        {
            var draft = getOrCreateDraft(backendName);
            if (!BackendConnectionHelper.TryValidateConnectionSettings(backendName, draft, out var errorMessage))
            {
                var displayMessage = string.Equals(backendName, SelectedBackend, StringComparison.Ordinal)
                    ? errorMessage ?? "Please check your connection settings."
                    : $"{backendName}: {errorMessage ?? "Please check your connection settings."}";

                await _popupService.DisplayAlertAsync("Invalid Settings", displayMessage, "OK");
                return;
            }
        }

        try
        {
            foreach (var (backendName, draft) in _draftSettingsByBackend)
            {
                var initial = _initialSettingsByBackend.GetValueOrDefault(backendName) ?? new BackendConnectionSettings();
                if (!draft.IsEquivalentTo(initial))
                {
                    await _connectionSettingsService.SaveSettingsAsync(backendName, draft.Clone());
                    _initialSettingsByBackend[backendName] = draft.Clone();
                }
            }

            if (!string.IsNullOrEmpty(SelectedBackend))
            {
                _connectionSettingsService.SetSelectedBackend(SelectedBackend);
            }
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to save connection settings. Please try again.", "Save Error");
            return;
        }

        var parameters = new Dictionary<string, object> { { NavigationParams.ForceReinitialize, true } };
        await NavigationService.GoBackAsync(parameters);
    }

    [RelayCommand]
    private async Task ResetValues()
    {
        var backendLabel = string.IsNullOrWhiteSpace(SelectedBackend) ? "this backend" : SelectedBackend;
        var result = await _popupService.DisplayAlertAsync(
            "Confirm Reset",
            $"Are you sure you would like to reset settings for {backendLabel}?",
            "RESET",
            "Cancel");

        if (!result)
        {
            return;
        }

        ServerUrl = string.Empty;
        ComfyCloudApiKey = string.Empty;
        CustomAuthHeaderName = string.Empty;
        CustomAuthHeaderValue = string.Empty;
        clearConnectionTestResult();

        if (!string.IsNullOrEmpty(SelectedBackend))
        {
            _draftSettingsByBackend[SelectedBackend] = new BackendConnectionSettings();
        }
    }

    private async Task<bool> loadAllSettingsAsync()
    {
        try
        {
            var backendsToLoad = new List<string>(AvailableBackends);
            if (!string.IsNullOrEmpty(SelectedBackend)
                && !backendsToLoad.Contains(SelectedBackend, StringComparer.Ordinal))
            {
                backendsToLoad.Add(SelectedBackend);
            }

            foreach (var backendName in backendsToLoad)
            {
                var settings = await _connectionSettingsService.GetSettingsAsync(backendName);
                _initialSettingsByBackend[backendName] = settings.Clone();
                _draftSettingsByBackend[backendName] = settings.Clone();
            }

            _isLoaded = true;
            loadFieldsFromDraft(SelectedBackend);
            return true;
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load connection settings. Please try again.", "Load Error");
            return false;
        }
    }

    private void saveFieldsToDraft(string backendName)
    {
        var draft = getOrCreateDraft(backendName);
        if (BackendConnectionHelper.IsComfyCloudBackend(backendName))
        {
            draft.ComfyCloudApiKey = ComfyCloudApiKey;
        }
        else
        {
            draft.ServerUrl = ServerUrl;
            draft.AuthHeaderName = CustomAuthHeaderName;
            draft.AuthHeaderValue = CustomAuthHeaderValue;
        }
    }

    private void loadFieldsFromDraft(string backendName)
    {
        if (string.IsNullOrEmpty(backendName))
        {
            ServerUrl = string.Empty;
            CustomAuthHeaderName = string.Empty;
            CustomAuthHeaderValue = string.Empty;
            ComfyCloudApiKey = string.Empty;
            return;
        }

        var draft = getOrCreateDraft(backendName);
        ServerUrl = draft.ServerUrl;
        CustomAuthHeaderName = draft.AuthHeaderName;
        CustomAuthHeaderValue = draft.AuthHeaderValue;
        ComfyCloudApiKey = draft.ComfyCloudApiKey;
    }

    private BackendConnectionSettings getOrCreateDraft(string backendName)
    {
        if (!_draftSettingsByBackend.TryGetValue(backendName, out var draft))
        {
            draft = new BackendConnectionSettings();
            _draftSettingsByBackend[backendName] = draft;
        }

        return draft;
    }

    private void setConnectionTestResult(bool isSuccess, string message)
    {
        IsConnectionTestSuccess = isSuccess;
        ConnectionTestMessage = message;
    }

    private void clearConnectionTestResult()
    {
        cancelConnectionTest();
        IsConnectionTestSuccess = false;
        ConnectionTestMessage = null;
    }

    private void cancelConnectionTest()
    {
        // Disposal is owned by TestConnection's `using` block so in-flight linked CTS calls never hit ObjectDisposedException.
        var cts = Interlocked.Exchange(ref _testConnectionCts, null);
        IsTestingConnection = false;
        if (cts == null)
        {
            return;
        }

        try
        {
            cts.Cancel();
        }
        catch (ObjectDisposedException)
        {
            // Already disposed by TestConnection's using block.
        }
    }
}

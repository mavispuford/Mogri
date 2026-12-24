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
using System.Collections.ObjectModel;

namespace Mogri.ViewModels;

public partial class LoraSelectionPageViewModel : PageViewModel, ILoraSelectionPageViewModel, IRecipient<LoraMetadataUpdatedMessage>
{
    private readonly IImageGenerationCoordinator _stableDiffusionService;
    private readonly IPopupService _popupService;
    private readonly IMainThreadService _mainThreadService;

    private List<ILoraViewModel> _allLoras = new();
    private PromptSettings? _settings;

    [ObservableProperty]
    public partial List<ILoraViewModel> AvailableLoras { get; set; } = new();

    [ObservableProperty]
    public partial ObservableCollection<ILoraViewModel> SelectedLoras { get; set; } = new();

    [ObservableProperty]
    public partial ILoraViewModel? LoraToAdd { get; set; }

    [ObservableProperty]
    public partial bool ShowAllLoras { get; set; }

    partial void OnShowAllLorasChanged(bool value)
    {
        LoraToAdd = null;
        updateAvailableLoras();
    }

    public LoraSelectionPageViewModel(
        IImageGenerationCoordinator stableDiffusionService,
        IPopupService popupService,
        IMainThreadService mainThreadService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator) : base(loadingCoordinator, navigationService)
    {
        _stableDiffusionService = stableDiffusionService ?? throw new ArgumentNullException(nameof(stableDiffusionService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        if (query.TryGetValue(NavigationParams.PromptSettings, out var promptSettingsParam) &&
            promptSettingsParam is PromptSettings promptSettings)
        {
            _settings = promptSettings;
        }
        else
        {
            throw new ArgumentException(nameof(NavigationParams.PromptSettings));
        }

        query.Clear();
    }

    public override async Task OnNavigatedToAsync()
    {
        await base.OnNavigatedToAsync();

        WeakReferenceMessenger.Default.Unregister<LoraMetadataUpdatedMessage>(this);
        WeakReferenceMessenger.Default.Register<LoraMetadataUpdatedMessage>(this);

        try
        {
            _allLoras = await _stableDiffusionService.GetLorasAsync();
            updateAvailableLoras();

            if (_settings?.Loras?.Any() == true)
            {
                var matchingLoras = _allLoras.Where(a => _settings.Loras.Any(p => p.Name.Equals(a.Name, StringComparison.Ordinal))).ToList();

                foreach (var lora in matchingLoras)
                {
                    var savedLora = _settings.Loras.First(p => p.Name.Equals(lora.Name, StringComparison.Ordinal));
                    lora.Strength = savedLora.Strength;
                }

                SelectedLoras = new ObservableCollection<ILoraViewModel>(matchingLoras);
            }
        }
        catch (Exception ex)
        {
            await _popupService.DisplayAlertAsync("Error", $"Failed to load Loras: {ex.Message}", "OK");
        }
    }

    public override async Task OnNavigatedFromAsync()
    {
        WeakReferenceMessenger.Default.Unregister<LoraMetadataUpdatedMessage>(this);
        await base.OnNavigatedFromAsync();
    }

    public void Receive(LoraMetadataUpdatedMessage message)
    {
        _ = refreshAvailableLorasAsync();
    }

    private async Task refreshAvailableLorasAsync()
    {
        try
        {
            var latestLoras = await _stableDiffusionService.GetLorasAsync();
            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                _allLoras = latestLoras;
                updateAvailableLoras();

                if (LoraToAdd != null)
                {
                    LoraToAdd = AvailableLoras.FirstOrDefault(l =>
                        l.Name.Equals(LoraToAdd.Name, StringComparison.Ordinal));
                }
            });
        }
        catch
        {
            // Keep the current picker list if a background refresh fails.
        }
    }

    private void updateAvailableLoras()
    {
        if (ShowAllLoras || _settings == null)
        {
            AvailableLoras = _allLoras.ToList();
            return;
        }

        AvailableLoras = _allLoras
            .Where(l => LoraBaseModelHelper.IsCompatible(l.BaseModel, _settings.ModelType))
            .OrderBy(l => l.BaseModel == LoraBaseModel.Unknown ? 1 : 0)
            .ToList();
    }

    [RelayCommand]
    private async Task Cancel()
    {
        // Not modifying the settings, so just send the same ones back
        var parameters = new Dictionary<string, object?>
            {
                { NavigationParams.PromptSettings, _settings }
            };

        await NavigationService.GoBackAsync(parameters!);
    }

    [RelayCommand]
    private async Task Confirm()
    {
        if (SelectedLoras != null && _settings != null)
        {
            var newSettings = _settings.Clone();
            newSettings.Loras = SelectedLoras
                .Distinct()
                .ToList();

            var parameters = new Dictionary<string, object>
            {
                { NavigationParams.PromptSettings, newSettings }
            };

            await NavigationService.GoBackAsync(parameters);
        }
        else
        {
            await Cancel();
        }
    }

    [RelayCommand]
    private void Remove(ILoraViewModel loraViewModel)
    {
        if (loraViewModel == null)
        {
            return;
        }

        SelectedLoras.Remove(loraViewModel);
    }


    [RelayCommand]
    private void Reset()
    {
        SelectedLoras.Clear();
    }

    [RelayCommand]
    private void CommitLora(ILoraViewModel? loraViewModel)
    {
        if (loraViewModel == null ||
            SelectedLoras.Any(l => l.Name.Equals(loraViewModel.Name, StringComparison.Ordinal)))
        {
            return;
        }

        SelectedLoras.Add(loraViewModel);

        LoraToAdd = null;
    }

    public override bool OnBackButtonPressed()
    {
        ConfirmCommand.Execute(null);

        return true;
    }

}
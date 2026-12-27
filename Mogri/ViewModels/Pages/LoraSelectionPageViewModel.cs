using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using CommunityToolkit.Mvvm.Messaging;
using Microsoft.Extensions.DependencyInjection;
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

/// <summary>
/// Coordinates searchable LoRA browsing, compatibility filtering, selection state, and per-LoRA strength editing.
/// </summary>
public partial class LoraSelectionPageViewModel : PageViewModel, ILoraSelectionPageViewModel, IRecipient<LoraMetadataUpdatedMessage>
{
    private readonly IImageGenerationCoordinator _stableDiffusionService;
    private readonly IPopupService _popupService;
    private readonly IMainThreadService _mainThreadService;
    private readonly IServiceProvider _serviceProvider;

    private List<ILoraViewModel> _allLoras = [];
    private List<ILoraCatalogItemViewModel> _cachedBaseCatalog = [];
    private bool _cachedSupportsMetadata;
    private bool _cachedShowAllLoras;
    private bool _isBaseCatalogDirty = true;
    private CancellationTokenSource? _refreshCts;
    private PromptSettings? _settings;
    private bool _hasLoadedLoras;

    [ObservableProperty]
    public partial List<ILoraCatalogItemViewModel> AvailableLoras { get; set; } = [];

    [ObservableProperty]
    public partial ObservableCollection<ISelectedLoraItemViewModel> SelectedLoras { get; set; } = [];

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSearchText { get; set; }

    [ObservableProperty]
    public partial bool ShowAllLoras { get; set; }

    [ObservableProperty]
    public partial bool IsShowAllLorasVisible { get; set; }

    [ObservableProperty]
    public partial string FilterSubtitle { get; set; } = "All LoRAs";

    [ObservableProperty]
    public partial string BrowseCountSummary { get; set; } = string.Empty;

    [ObservableProperty]
    [NotifyPropertyChangedFor(nameof(IsSelectedTabSelected))]
    public partial bool IsBrowseTabSelected { get; set; } = true;

    public bool IsSelectedTabSelected => !IsBrowseTabSelected;

    [ObservableProperty]
    public partial bool HasSelectedLoras { get; set; }

    [ObservableProperty]
    public partial string SelectedTabLabel { get; set; } = "Selected (0)";

    [ObservableProperty]
    public partial string BrowseTabLabel { get; set; } = "Browse (0)";

    [ObservableProperty]
    public partial string EmptyBrowseMessage { get; set; } = "No LoRAs available.";

    [ObservableProperty]
    public partial bool CanOfferShowAllInEmptyState { get; set; }

    partial void OnShowAllLorasChanged(bool value)
    {
        _isBaseCatalogDirty = true;
        updateAvailableLoras();
    }

    partial void OnSearchTextChanged(string value)
    {
        HasSearchText = !string.IsNullOrWhiteSpace(value);
        updateAvailableLoras();
    }

    public LoraSelectionPageViewModel(
        IImageGenerationCoordinator stableDiffusionService,
        IPopupService popupService,
        IMainThreadService mainThreadService,
        INavigationService navigationService,
        ILoadingCoordinator loadingCoordinator,
        IServiceProvider serviceProvider) : base(loadingCoordinator, navigationService)
    {
        _stableDiffusionService = stableDiffusionService ?? throw new ArgumentNullException(nameof(stableDiffusionService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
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

        try
        {
            var capabilities = _stableDiffusionService.Capabilities ?? BackendCapabilities.None;
            IsShowAllLorasVisible = capabilities.SupportsLoraMetadata;

            var fetchedLoras = await _stableDiffusionService.GetLorasAsync();
            if (fetchedLoras == null)
            {
                throw new InvalidOperationException("Failed to load LoRAs.");
            }

            _allLoras = fetchedLoras;
            _isBaseCatalogDirty = true;

            var selectedItems = new List<ISelectedLoraItemViewModel>();
            if (_settings?.Loras?.Any() == true)
            {
                // Preserve the user's configured LoRA order because application order can affect output.
                var availableByName = _allLoras
                    .GroupBy(available => available.Name, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                var seenNames = new HashSet<string>(StringComparer.Ordinal);

                foreach (var savedLora in _settings.Loras)
                {
                    if (!seenNames.Add(savedLora.Name) ||
                        !availableByName.TryGetValue(savedLora.Name, out var lora))
                    {
                        continue;
                    }

                    selectedItems.Add(createSelectedLoraItem(cloneLora(lora, savedLora.Strength)));
                }
            }

            SelectedLoras = new ObservableCollection<ISelectedLoraItemViewModel>(selectedItems);
            IsBrowseTabSelected = SelectedLoras.Count == 0;
            _hasLoadedLoras = true;

            updateSelectedState();
            updateAvailableLoras();

            WeakReferenceMessenger.Default.Register<LoraMetadataUpdatedMessage>(this);
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load LoRAs. Please try again.");
        }
    }

    public override async Task OnNavigatedFromAsync()
    {
        WeakReferenceMessenger.Default.Unregister<LoraMetadataUpdatedMessage>(this);
        cancelAndDisposeRefreshCts();
        await base.OnNavigatedFromAsync();
    }

    public void Receive(LoraMetadataUpdatedMessage message)
    {
        if (!_hasLoadedLoras)
        {
            return;
        }

        _ = refreshAvailableLorasAsync();
    }

    private async Task refreshAvailableLorasAsync()
    {
        cancelAndDisposeRefreshCts();
        var cts = new CancellationTokenSource();
        _refreshCts = cts;
        var token = cts.Token;

        try
        {
            var latestLoras = await _stableDiffusionService.GetLorasAsync(token);
            if (latestLoras == null || token.IsCancellationRequested)
            {
                return;
            }

            await _mainThreadService.InvokeOnMainThreadAsync(() =>
            {
                if (token.IsCancellationRequested)
                {
                    return;
                }

                _allLoras = latestLoras;
                var latestByName = latestLoras
                    .GroupBy(lora => lora.Name, StringComparer.Ordinal)
                    .ToDictionary(group => group.Key, group => group.First(), StringComparer.Ordinal);
                foreach (var selectedItem in SelectedLoras)
                {
                    if (latestByName.TryGetValue(selectedItem.Name, out var updated))
                    {
                        selectedItem.Lora.BaseModel = updated.BaseModel;
                    }
                }

                _isBaseCatalogDirty = true;
                updateAvailableLoras();
            });
        }
        catch (OperationCanceledException)
        {
            // Superseded by another metadata update or navigation away.
        }
        catch
        {
            // Keep the current catalog list if a background refresh fails.
        }
        finally
        {
            if (ReferenceEquals(Interlocked.CompareExchange(ref _refreshCts, null, cts), cts))
            {
                cts.Dispose();
            }
        }
    }

    private void cancelAndDisposeRefreshCts()
    {
        var cts = Interlocked.Exchange(ref _refreshCts, null);
        if (cts == null)
        {
            return;
        }

        cts.Cancel();
        cts.Dispose();
    }

    private void rebuildBaseCatalog(bool supportsMetadata, IReadOnlySet<string> selectedNames)
    {
        IEnumerable<ILoraViewModel> baseFiltered;
        if (!supportsMetadata || ShowAllLoras || _settings == null)
        {
            FilterSubtitle = "All LoRAs";
            baseFiltered = _allLoras;
        }
        else
        {
            FilterSubtitle = $"Compatible with {ModelTypeHelper.GetDisplayName(_settings.ModelType)}";
            baseFiltered = _allLoras
                .Where(l => LoraBaseModelHelper.IsCompatible(l.BaseModel, _settings.ModelType))
                .OrderBy(l => l.BaseModel == LoraBaseModel.Unknown ? 1 : 0);
        }

        _cachedBaseCatalog = baseFiltered
            .Select(lora => createCatalogLoraItem(
                lora,
                supportsLoraMetadata: supportsMetadata,
                showAllLoras: ShowAllLoras,
                isSelected: selectedNames.Contains(lora.Name)))
            .ToList();
        _cachedSupportsMetadata = supportsMetadata;
        _cachedShowAllLoras = ShowAllLoras;
        _isBaseCatalogDirty = false;
    }

    private void updateAvailableLoras()
    {
        var supportsMetadata = IsShowAllLorasVisible;
        var hasSearch = !string.IsNullOrWhiteSpace(SearchText);
        HasSearchText = hasSearch;

        var selectedNames = SelectedLoras
            .Select(item => item.Name)
            .ToHashSet(StringComparer.Ordinal);

        if (_isBaseCatalogDirty ||
            _cachedSupportsMetadata != supportsMetadata ||
            _cachedShowAllLoras != ShowAllLoras)
        {
            rebuildBaseCatalog(supportsMetadata, selectedNames);
        }
        else
        {
            foreach (var catalogItem in _cachedBaseCatalog)
            {
                catalogItem.IsSelected = selectedNames.Contains(catalogItem.Name);
            }
        }

        var tokens = hasSearch ? SearchableOptionHelper.SplitQueryTokens(SearchText) : Array.Empty<string>();
        var filteredList = tokens.Length > 0
            ? _cachedBaseCatalog
                .Where(item => SearchableOptionHelper.MatchesTokens(
                    tokens,
                    item.Alias,
                    item.Name,
                    item.Title,
                    item.FolderSubtitle))
                .ToList()
            : _cachedBaseCatalog.ToList();

        AvailableLoras = filteredList;

        var baseCount = _cachedBaseCatalog.Count;
        BrowseTabLabel = $"Browse ({baseCount})";

        if (hasSearch)
        {
            BrowseCountSummary = $"{filteredList.Count} of {baseCount}";
            EmptyBrowseMessage = "No matching LoRAs found.";
        }
        else
        {
            BrowseCountSummary = baseCount == 1 ? "1 LoRA" : $"{baseCount} LoRAs";
            EmptyBrowseMessage = supportsMetadata && !ShowAllLoras && _allLoras.Count > 0
                ? "No compatible LoRAs found for this model type."
                : "No LoRAs available.";
        }

        CanOfferShowAllInEmptyState = supportsMetadata &&
            !ShowAllLoras &&
            filteredList.Count == 0 &&
            _allLoras.Count > baseCount;
    }

    private void updateSelectedState()
    {
        HasSelectedLoras = SelectedLoras.Count > 0;
        SelectedTabLabel = $"Selected ({SelectedLoras.Count})";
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
        if (!_hasLoadedLoras)
        {
            await Cancel();
            return;
        }

        if (SelectedLoras != null && _settings != null)
        {
            var newSettings = _settings.Clone();
            newSettings.Loras = SelectedLoras
                .Select(item => item.Lora)
                .DistinctBy(l => l.Name, StringComparer.Ordinal)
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
    private void ToggleLora(ILoraCatalogItemViewModel? item)
    {
        if (item == null)
        {
            return;
        }

        var existing = SelectedLoras.FirstOrDefault(s => s.Name.Equals(item.Name, StringComparison.Ordinal));
        if (existing != null)
        {
            SelectedLoras.Remove(existing);
            item.IsSelected = false;
        }
        else
        {
            SelectedLoras.Add(createSelectedLoraItem(cloneLora(item.Lora, 1.0)));
            item.IsSelected = true;
        }

        updateSelectedState();
    }

    [RelayCommand]
    private void Remove(ISelectedLoraItemViewModel? item)
    {
        if (item == null)
        {
            return;
        }

        SelectedLoras.Remove(item);

        var matchingCatalogItem = AvailableLoras.FirstOrDefault(a => a.Name.Equals(item.Name, StringComparison.Ordinal));
        if (matchingCatalogItem != null)
        {
            matchingCatalogItem.IsSelected = false;
        }

        updateSelectedState();
    }

    [RelayCommand]
    private void Reset()
    {
        SelectedLoras.Clear();

        foreach (var catalogItem in AvailableLoras)
        {
            catalogItem.IsSelected = false;
        }

        updateSelectedState();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    [RelayCommand]
    private void ShowSelectedTab()
    {
        IsBrowseTabSelected = false;
    }

    [RelayCommand]
    private void ShowBrowseTab()
    {
        IsBrowseTabSelected = true;
    }

    [RelayCommand]
    private void EnableShowAllLoras()
    {
        ShowAllLoras = true;
    }

    private static ILoraViewModel cloneLora(ILoraViewModel source, double strength)
    {
        return new LoraViewModel
        {
            Name = source.Name,
            Alias = source.Alias,
            BaseModel = source.BaseModel,
            Strength = strength
        };
    }

    private ISelectedLoraItemViewModel createSelectedLoraItem(ILoraViewModel lora)
    {
        var item = _serviceProvider.GetRequiredService<ISelectedLoraItemViewModel>();
        item.InitWith(lora);
        return item;
    }

    private ILoraCatalogItemViewModel createCatalogLoraItem(
        ILoraViewModel lora,
        bool supportsLoraMetadata,
        bool showAllLoras,
        bool isSelected)
    {
        var item = _serviceProvider.GetRequiredService<ILoraCatalogItemViewModel>();
        item.InitWith(lora, supportsLoraMetadata, showAllLoras, isSelected);
        return item;
    }

    public override bool OnBackButtonPressed()
    {
        CancelCommand.Execute(null);

        return true;
    }
}

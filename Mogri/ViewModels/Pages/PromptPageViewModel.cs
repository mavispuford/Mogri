using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Microsoft.Extensions.DependencyInjection;
using Mogri.Interfaces.Coordinators;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Interfaces.ViewModels.Pages;
using Mogri.Models;
using System.Collections.ObjectModel;
using System.Collections.Specialized;
using Mogri.Helpers;

namespace Mogri.ViewModels;

public partial class PromptPageViewModel : PageViewModel, IPromptPageViewModel
{
    private readonly IImageGenerationCoordinator _stableDiffusionService;
    private readonly IPromptStyleService _promptStyleService;
    private readonly IPopupService _popupService;
    private readonly IServiceProvider _serviceProvider;
    private readonly IMainThreadService _mainThreadService;

    private PromptSettings? _settings;
    private int _loadVersion;

    [ObservableProperty]
    public partial string? Prompt { get; set; }

    [ObservableProperty]
    public partial string? PromptPlaceholder { get; set; }

    [ObservableProperty]
    public partial string? NegativePrompt { get; set; }

    [ObservableProperty]
    public partial List<IPromptStyleViewModel> AvailablePromptStyles { get; set; } = new();

    [ObservableProperty]
    public partial List<ILoraViewModel> AvailableLoras { get; set; } = new();

    [ObservableProperty]
    public partial ObservableCollection<ILoraViewModel> SelectedLoras { get; set; } = new();

    [ObservableProperty]
    public partial ObservableCollection<IPromptStyleViewModel> SelectedPromptStyles { get; set; } = new();

    public bool HasSelectedPromptStyles => SelectedPromptStyles.Count > 0;

    public PromptPageViewModel(
        IImageGenerationCoordinator stableDiffusionService,
        ILoadingCoordinator loadingCoordinator,
        IPopupService popupService,
        IPromptStyleService promptStyleService,
        IServiceProvider serviceProvider,
        IMainThreadService mainThreadService,
        INavigationService navigationService) : base(loadingCoordinator, navigationService)
    {
        _stableDiffusionService = stableDiffusionService ?? throw new ArgumentNullException(nameof(stableDiffusionService));
        _popupService = popupService ?? throw new ArgumentNullException(nameof(popupService));
        _promptStyleService = promptStyleService ?? throw new ArgumentNullException(nameof(promptStyleService));
        _serviceProvider = serviceProvider ?? throw new ArgumentNullException(nameof(serviceProvider));
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));

        SelectedPromptStyles.CollectionChanged += onSelectedPromptStylesCollectionChanged;
    }

    partial void OnSelectedPromptStylesChanged(
        ObservableCollection<IPromptStyleViewModel> oldValue,
        ObservableCollection<IPromptStyleViewModel> newValue)
    {
        if (oldValue != null)
        {
            oldValue.CollectionChanged -= onSelectedPromptStylesCollectionChanged;
        }

        if (newValue != null)
        {
            newValue.CollectionChanged += onSelectedPromptStylesCollectionChanged;
        }

        OnPropertyChanged(nameof(HasSelectedPromptStyles));
    }

    private void onSelectedPromptStylesCollectionChanged(object? sender, NotifyCollectionChangedEventArgs e)
    {
        OnPropertyChanged(nameof(HasSelectedPromptStyles));
    }

    [RelayCommand]
    private void ResetPage()
    {
        Interlocked.Increment(ref _loadVersion);
        Prompt = string.Empty;
        NegativePrompt = string.Empty;
        SelectedPromptStyles.Clear();
        SelectedLoras.Clear();

        if (_settings != null)
        {
            _settings.PromptStyles = new List<IPromptStyleViewModel>();
            _settings.Loras = new List<ILoraViewModel>();
        }
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        Interlocked.Increment(ref _loadVersion);
        if (query.TryGetValue(NavigationParams.PromptSettings, out var promptSettings) &&
            promptSettings is PromptSettings settings)
        {
            _settings = settings.Clone();
        }
        else
        {
            throw new ArgumentException(nameof(NavigationParams.PromptSettings));
        }

        if (query.TryGetValue(NavigationParams.PromptPlaceholder, out var promptPlaceholder))
        {
            PromptPlaceholder = promptPlaceholder.ToString();
        }

        mapSettingsToProperties();

        // Workaround for https://github.com/dotnet/maui/issues/10294
        query.Clear();
    }

    public override async Task OnNavigatedToAsync()
    {
        await base.OnNavigatedToAsync();

        if (_settings == null)
        {
            return;
        }

        var loadVersion = Volatile.Read(ref _loadVersion);
        var configuredStyles = _settings.PromptStyles?.ToList();
        var configuredLoras = _settings.Loras?.ToList();

        try
        {
            await Task.WhenAll(
                Task.Run(async () =>
                {
                    var promptStyleEntities = await _promptStyleService.GetAllAsync();
                    var availablePromptStyles = promptStyleEntities.Select(entity =>
                    {
                        var promptStyle = _serviceProvider.GetRequiredService<IPromptStyleViewModel>();
                        promptStyle.EntityId = entity.Id;
                        promptStyle.Name = entity.Name;
                        promptStyle.Prompt = entity.Prompt;
                        promptStyle.NegativePrompt = entity.NegativePrompt;
                        return promptStyle;
                    }).ToList();

                    var matchingStyles = configuredStyles is { Count: > 0 }
                        ? availablePromptStyles
                            .Where(a => configuredStyles.Any(p => p.Name.Equals(a.Name, StringComparison.Ordinal)))
                            .ToList()
                        : new List<IPromptStyleViewModel>();

                    await _mainThreadService.InvokeOnMainThreadAsync(() =>
                    {
                        if (loadVersion != Volatile.Read(ref _loadVersion))
                        {
                            return;
                        }

                        AvailablePromptStyles = availablePromptStyles;
                        reconcileCollection(SelectedPromptStyles, matchingStyles, style => style.Name);
                        if (_settings != null)
                        {
                            _settings.PromptStyles = SelectedPromptStyles.Distinct().ToList();
                        }
                    });
                }),
                Task.Run(async () =>
                {
                    var availableLoras = await _stableDiffusionService.GetLorasAsync() ?? new List<ILoraViewModel>();

                    var matchingLoras = configuredLoras is { Count: > 0 }
                        ? availableLoras
                            .SelectMany(a => configuredLoras.Where(p => p.Name.Equals(a.Name, StringComparison.Ordinal)))
                            .ToList()
                        : new List<ILoraViewModel>();

                    await _mainThreadService.InvokeOnMainThreadAsync(() =>
                    {
                        if (loadVersion != Volatile.Read(ref _loadVersion))
                        {
                            return;
                        }

                        AvailableLoras = availableLoras;
                        reconcileCollection(SelectedLoras, matchingLoras, lora => lora.Name);
                        if (_settings != null)
                        {
                            _settings.Loras = SelectedLoras.Distinct().ToList();
                        }
                    });
                }));
        }
        catch (Exception ex)
        {
            await _popupService.DisplayErrorAsync(ex, "Failed to load prompt settings. Please try again.");
        }
    }

    [RelayCommand]
    private void RemovePromptStyle(IPromptStyleViewModel promptStyleViewModel)
    {
        Interlocked.Increment(ref _loadVersion);
        SelectedPromptStyles.Remove(promptStyleViewModel);

        if (_settings != null)
        {
            _settings.PromptStyles = SelectedPromptStyles.Distinct().ToList();
        }
    }

    [RelayCommand]
    private void RemoveLora(ILoraViewModel loraViewModel)
    {
        Interlocked.Increment(ref _loadVersion);
        SelectedLoras.Remove(loraViewModel);

        if (_settings != null)
        {
            _settings.Loras = SelectedLoras.Distinct().ToList();
        }
    }


    [RelayCommand]
    private async Task ShowPromptStyleExtractionPrompt()
    {
        if (!SelectedPromptStyles.Any())
        {
            return;
        }

        var accepted = await _popupService.DisplayAlertAsync(
            "Bake Styles into Prompt?",
            "Combine the selected styles into your prompt text and clear the style pills?",
            "Bake",
            "Cancel");

        if (accepted && SelectedPromptStyles.Any())
        {
            if (string.IsNullOrEmpty(Prompt))
            {
                Prompt = PromptPlaceholder;
            }

            var combinedPromptAndStyles = SettingsHelper.GetCombinedPromptAndPromptStyles(Prompt ?? string.Empty, NegativePrompt ?? string.Empty, SelectedPromptStyles.Distinct().ToList());

            Prompt = combinedPromptAndStyles.Prompt;
            NegativePrompt = combinedPromptAndStyles.NegativePrompt;

            // Calling ToList() to create a copy so we can remove from SelectedPromptStyles while we iterate
            foreach (var style in SelectedPromptStyles.ToList())
            {
                RemovePromptStyle(style);
            }
        }
    }

    [RelayCommand]
    private async Task ShowLoraSelectionPage()
    {
        SetPromptsOnSettings();

        if (_settings == null) return;

        var parameters = new Dictionary<string, object>()
        {
            {NavigationParams.PromptSettings, _settings.Clone() }
        };

        await NavigationService.GoToAsync("LoraSelectionPage", parameters);
    }

    [RelayCommand]
    private async Task ShowPromptStyleSelectionPage()
    {
        SetPromptsOnSettings();

        if (_settings == null) return;

        var parameters = new Dictionary<string, object>()
        {
            {NavigationParams.PromptSettings, _settings.Clone() }
        };

        await NavigationService.GoToAsync("PromptStyleSelectionPage", parameters);
    }

    [RelayCommand]
    private async Task Confirm()
    {
        SetPromptsOnSettings();

        if (_settings == null) return;

        var parameters = new Dictionary<string, object>()
        {
            { NavigationParams.PromptSettings, _settings }
        };

        await NavigationService.GoBackAsync(parameters);
    }

    private void SetPromptsOnSettings()
    {
        if (_settings == null) return;
        _settings.Prompt = Prompt ?? string.Empty;
        _settings.NegativePrompt = NegativePrompt ?? string.Empty;
    }

    public override bool OnBackButtonPressed()
    {
        ConfirmCommand.Execute(null);

        return true;
    }

    private void mapSettingsToProperties()
    {
        if (_settings == null) return;

        Prompt = _settings.Prompt != PromptPlaceholder ? _settings.Prompt : string.Empty;
        NegativePrompt = _settings.NegativePrompt;
    }

    private static void reconcileCollection<T>(
        ObservableCollection<T> target,
        IReadOnlyList<T> desired,
        Func<T, string> keySelector)
    {
        var desiredKeys = desired
            .Select(keySelector)
            .ToHashSet(StringComparer.Ordinal);

        for (var i = target.Count - 1; i >= 0; i--)
        {
            if (!desiredKeys.Contains(keySelector(target[i])))
            {
                target.RemoveAt(i);
            }
        }

        foreach (var item in desired)
        {
            var key = keySelector(item);
            var existingIndex = -1;
            for (var i = 0; i < target.Count; i++)
            {
                if (string.Equals(keySelector(target[i]), key, StringComparison.Ordinal))
                {
                    existingIndex = i;
                    break;
                }
            }

            if (existingIndex >= 0)
            {
                if (!ReferenceEquals(target[existingIndex], item))
                {
                    target[existingIndex] = item;
                }
            }
            else
            {
                target.Add(item);
            }
        }
    }

}
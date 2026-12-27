using CommunityToolkit.Mvvm.ComponentModel;
using CommunityToolkit.Mvvm.Input;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.Models;

namespace Mogri.ViewModels;

/// <summary>
/// ViewModel for <c>SearchableOptionPopup</c>, providing multi-token instant filtering over option lists.
/// </summary>
public partial class SearchableOptionPopupViewModel : PopupBaseViewModel, ISearchableOptionPopupViewModel
{
    private List<SearchableOptionItem> _allOptions = [];
    private string _defaultEmptyMessage = "No options available.";

    [ObservableProperty]
    public partial string Title { get; set; } = "Select Option";

    [ObservableProperty]
    public partial string SearchPlaceholder { get; set; } = "Search...";

    [ObservableProperty]
    public partial string SearchText { get; set; } = string.Empty;

    [ObservableProperty]
    public partial bool HasSearchText { get; set; }

    [ObservableProperty]
    public partial string ResultSummary { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string EmptyMessage { get; set; } = "No options available.";

    [ObservableProperty]
    public partial List<SearchableOptionItem> FilteredOptions { get; set; } = [];

    public SearchableOptionPopupViewModel(IPopupService popupService)
        : base(popupService)
    {
    }

    public override void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        base.ApplyQueryAttributes(query);

        Title = query.TryGetValue(NavigationParams.OptionTitle, out var titleParam) &&
                titleParam is string title &&
                !string.IsNullOrWhiteSpace(title)
            ? title
            : "Select Option";

        SearchPlaceholder = query.TryGetValue(NavigationParams.OptionPlaceholder, out var placeholderParam) &&
                            placeholderParam is string placeholder &&
                            !string.IsNullOrWhiteSpace(placeholder)
            ? placeholder
            : "Search...";

        _defaultEmptyMessage = query.TryGetValue(NavigationParams.OptionEmptyMessage, out var emptyParam) &&
                               emptyParam is string emptyMessage &&
                               !string.IsNullOrWhiteSpace(emptyMessage)
            ? emptyMessage
            : "No options available.";

        string? selectedKey = null;
        if (query.TryGetValue(NavigationParams.SelectedOptionKey, out var selectedParam) &&
            selectedParam is string key)
        {
            selectedKey = key;
        }

        if (query.TryGetValue(NavigationParams.OptionItems, out var itemsParam) &&
            itemsParam is IReadOnlyList<SearchableOptionItem> items)
        {
            var hasCallerSelection = items.Any(item => item.IsSelected);
            _allOptions = items
                .Select(item => selectedKey != null && !hasCallerSelection
                    ? item with { IsSelected = string.Equals(item.Key, selectedKey, StringComparison.Ordinal) }
                    : item)
                .ToList();
        }
        else
        {
            _allOptions = [];
        }

        SearchText = string.Empty;
        applyFilter();
    }

    partial void OnSearchTextChanged(string value)
    {
        applyFilter();
    }

    [RelayCommand]
    private void ClearSearch()
    {
        SearchText = string.Empty;
    }

    [RelayCommand]
    private async Task SelectOption(SearchableOptionItem? item)
    {
        if (item == null)
        {
            return;
        }

        await ClosePopupAsync(item.Key);
    }

    [RelayCommand]
    private async Task Cancel()
    {
        await ClosePopupAsync(null);
    }

    private void applyFilter()
    {
        HasSearchText = !string.IsNullOrWhiteSpace(SearchText);

        var tokens = HasSearchText ? SearchableOptionHelper.SplitQueryTokens(SearchText) : Array.Empty<string>();
        var filtered = tokens.Length > 0
            ? _allOptions
                .Where(item => SearchableOptionHelper.MatchesTokens(
                    tokens,
                    item.Title,
                    item.Subtitle,
                    item.Key,
                    item.SearchText))
                .ToList()
            : _allOptions.ToList();

        FilteredOptions = filtered;

        ResultSummary = HasSearchText
            ? $"{filtered.Count} of {_allOptions.Count}"
            : (_allOptions.Count == 1 ? "1 option" : $"{_allOptions.Count} options");

        EmptyMessage = HasSearchText ? "No matches found." : _defaultEmptyMessage;
    }
}

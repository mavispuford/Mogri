using CommunityToolkit.Mvvm.Input;
using Mogri.Models;

namespace Mogri.Interfaces.ViewModels.Popups;

/// <summary>
/// Defines the bindable contract for a reusable searchable option picker popup.
/// </summary>
public interface ISearchableOptionPopupViewModel : IPopupBaseViewModel
{
    string Title { get; }

    string SearchPlaceholder { get; }

    string SearchText { get; set; }

    bool HasSearchText { get; }

    string ResultSummary { get; }

    string EmptyMessage { get; }

    List<SearchableOptionItem> FilteredOptions { get; }

    IRelayCommand ClearSearchCommand { get; }

    IAsyncRelayCommand<SearchableOptionItem?> SelectOptionCommand { get; }

    IAsyncRelayCommand CancelCommand { get; }
}

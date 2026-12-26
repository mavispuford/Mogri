using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace Mogri.Interfaces.ViewModels.Pages;

/// <summary>
/// Defines the bindable contract for the searchable LoRA selection and strength configuration page.
/// </summary>
public interface ILoraSelectionPageViewModel : IPageViewModel
{
    List<ILoraCatalogItemViewModel> AvailableLoras { get; set; }

    ObservableCollection<ISelectedLoraItemViewModel> SelectedLoras { get; set; }

    string SearchText { get; set; }

    bool HasSearchText { get; }

    bool ShowAllLoras { get; set; }

    bool IsShowAllLorasVisible { get; }

    string FilterSubtitle { get; }

    string BrowseCountSummary { get; }

    bool IsBrowseTabSelected { get; set; }

    bool IsSelectedTabSelected { get; }

    bool HasSelectedLoras { get; }

    string SelectedTabLabel { get; }

    string BrowseTabLabel { get; }

    string EmptyBrowseMessage { get; }

    bool CanOfferShowAllInEmptyState { get; }

    IAsyncRelayCommand CancelCommand { get; }

    IAsyncRelayCommand ConfirmCommand { get; }

    IRelayCommand<ILoraCatalogItemViewModel?> ToggleLoraCommand { get; }

    IRelayCommand<ISelectedLoraItemViewModel?> RemoveCommand { get; }

    IRelayCommand ResetCommand { get; }

    IRelayCommand ClearSearchCommand { get; }

    IRelayCommand ShowSelectedTabCommand { get; }

    IRelayCommand ShowBrowseTabCommand { get; }

    IRelayCommand EnableShowAllLorasCommand { get; }
}

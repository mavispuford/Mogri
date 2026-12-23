using CommunityToolkit.Mvvm.Input;
using System.Collections.ObjectModel;

namespace Mogri.Interfaces.ViewModels.Pages;

public interface ILoraSelectionPageViewModel : IPageViewModel
{
    List<ILoraViewModel> AvailableLoras { get; set; }

    ObservableCollection<ILoraViewModel> SelectedLoras { get; set; }

    ILoraViewModel? LoraToAdd { get; set; }

    bool ShowAllLoras { get; set; }

    IAsyncRelayCommand CancelCommand { get; }

    IAsyncRelayCommand ConfirmCommand { get; }

    IRelayCommand<ILoraViewModel?> CommitLoraCommand { get; }

    IRelayCommand<ILoraViewModel> RemoveCommand { get; }

    IRelayCommand ResetCommand { get; }
}

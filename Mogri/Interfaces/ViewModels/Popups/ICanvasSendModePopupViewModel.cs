using CommunityToolkit.Mvvm.Input;
using Mogri.Models;

namespace Mogri.Interfaces.ViewModels.Popups;

/// <summary>
/// Defines the bindable contract for the popup that explains and selects a canvas send mode.
/// </summary>
public interface ICanvasSendModePopupViewModel : IPopupBaseViewModel
{
    string Title { get; }

    string Subtitle { get; }

    IReadOnlyList<CanvasSendModeOption> Options { get; }

    IAsyncRelayCommand<CanvasSendModeOption?> SelectModeCommand { get; }

    IAsyncRelayCommand CancelCommand { get; }
}

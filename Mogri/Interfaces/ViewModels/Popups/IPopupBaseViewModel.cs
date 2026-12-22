namespace Mogri.Interfaces.ViewModels.Popups;

public interface IPopupBaseViewModel : IPopupQueryAttributable, IBaseViewModel
{
    Task OnAppearingAsync();

    Task OnDisappearingAsync();

    void OnBackButtonPressed();

    double ContentOpacity { get; }

    Color PopupBackgroundColor { get; }
}

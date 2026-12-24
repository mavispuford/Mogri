namespace Mogri.Interfaces.ViewModels.Popups;

/// <summary>
/// Receives popup navigation parameters explicitly from <see cref="Mogri.Interfaces.Services.IPopupService"/>.
/// Intentionally distinct from <see cref="IQueryAttributable"/> so MAUI Shell does not
/// invoke <see cref="ApplyQueryAttributes"/> with an empty query when presenting or dismissing
/// a CommunityToolkit.Maui modal popup page.
/// </summary>
public interface IPopupQueryAttributable
{
    void ApplyQueryAttributes(IDictionary<string, object> query);
}

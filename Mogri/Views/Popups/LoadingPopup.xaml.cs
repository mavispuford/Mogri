
using Mogri.Interfaces.ViewModels.Popups;

namespace Mogri.Views.Popups;

public partial class LoadingPopup : BasePopup, IPopupQueryAttributable
{
    public LoadingPopup() : base()
    {
        InitializeComponent();

#if DEBUG
        MemoryToolkit.Maui.LeakMonitorBehavior.SetCascade(this, false);
#endif
        MemoryToolkit.Maui.TearDownBehavior.SetCascade(this, false); // Seems to prevent the LoadingPopup from showing when enabled
    }

    public void ApplyQueryAttributes(IDictionary<string, object> query)
    {
        MessageLabel.Text = null;

        if (query == null)
        {
            return;
        }

        if (query.TryGetValue(NavigationParams.LoadingMessage, out var message))
        {
            SetLoadingMessage((string)message);
        }

        query.Clear();
    }

    public override bool HandleBackButtonPressed()
    {
        // Don't allow back button for loading popup
        return true;
    }

    public void SetLoadingMessage(string message)
    {
        MessageLabel.Text = message;
    }
}

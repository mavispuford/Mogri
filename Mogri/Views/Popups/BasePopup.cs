using CommunityToolkit.Maui.Views;
using Mogri.Interfaces.ViewModels.Popups;

namespace Mogri.Views.Popups;

public class BasePopup : Popup<object?>
{
    public static readonly BindableProperty OverlayColorProperty =
        BindableProperty.Create(
            nameof(OverlayColor),
            typeof(Color),
            typeof(BasePopup),
            Color.FromArgb("BB000000"));

    private bool _isOverlayColorBound;

    public Color OverlayColor
    {
        get => (Color)GetValue(OverlayColorProperty);
        set => SetValue(OverlayColorProperty, value);
    }

    public BasePopup() : base()
    {
        // Keep the Toolkit wrapper transparent and chrome-free so each popup's
        // inner Border (or full-screen Grid) controls its own layout and styling.
        BackgroundColor = Colors.Transparent;
        Margin = Thickness.Zero;
        Padding = Thickness.Zero;
        HorizontalOptions = LayoutOptions.Fill;
        VerticalOptions = LayoutOptions.Fill;
        CanBeDismissedByTappingOutsideOfPopup = false;

        if (Application.Current != null &&
            Application.Current.Resources.TryGetValue("BlackSeventyThreePercent", out var foundColor))
        {
            OverlayColor = (Color)foundColor;
        }

#if DEBUG
        MemoryToolkit.Maui.LeakMonitorBehavior.SetCascade(this, true);
#endif
        MemoryToolkit.Maui.TearDownBehavior.SetCascade(this, true);

        Opened += onPopupOpened;
        Closed += onPopupClosed;
    }

    protected override void OnBindingContextChanged()
    {
        base.OnBindingContextChanged();

        if (BindingContext is IPopupBaseViewModel)
        {
            if (!_isOverlayColorBound)
            {
                this.SetBinding(OverlayColorProperty, nameof(IPopupBaseViewModel.PopupBackgroundColor));
                _isOverlayColorBound = true;
            }
        }
        else if (_isOverlayColorBound)
        {
            RemoveBinding(OverlayColorProperty);
            _isOverlayColorBound = false;
        }
    }

    private async void onPopupOpened(object? sender, EventArgs e)
    {
        try
        {
            if (BindingContext is IPopupBaseViewModel viewModel)
            {
                await viewModel.OnAppearingAsync();
            }
        }
        catch
        {
            // Specific exceptions should be handled in the VM, catching here to prevent app crashes in an async void handler.
        }
    }

    private async void onPopupClosed(object? sender, EventArgs e)
    {
        try
        {
            if (BindingContext is IPopupBaseViewModel viewModel)
            {
                await viewModel.OnDisappearingAsync();
            }
        }
        catch
        {
            // Specific exceptions should be handled in the VM, catching here to prevent app crashes in an async void handler.
        }
    }

    public virtual bool HandleBackButtonPressed()
    {
        if (BindingContext is IPopupBaseViewModel viewModel)
        {
            viewModel.OnBackButtonPressed();

            return true;
        }

        return false;
    }
}

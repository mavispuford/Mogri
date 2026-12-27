namespace Mogri.Views;

public partial class ImageToImageSettingsPage : BasePage
{
    public ImageToImageSettingsPage()
    {
        InitializeComponent();
    }

    private void StrengthSlider_ValueChanged(object? sender, ValueChangedEventArgs e)
    {
        if (sender is Slider slider)
        {
            var snapped = Math.Round(e.NewValue, 2);
            if (Math.Abs(slider.Value - snapped) > 0.0005)
            {
                slider.Value = snapped;
            }
        }
    }
}

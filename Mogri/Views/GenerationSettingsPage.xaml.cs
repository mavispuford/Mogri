namespace Mogri.Views;

public partial class GenerationSettingsPage : BasePage
{
    public GenerationSettingsPage()
    {
        InitializeComponent();
    }

    private void Slider_ValueChanged(object? sender, ValueChangedEventArgs e)
    {
        if (sender is Slider slider)
        {
            var rounded = Math.Round(e.NewValue);
            if (Math.Abs(slider.Value - rounded) > 0.001)
            {
                slider.Value = rounded;
            }
        }
    }
}

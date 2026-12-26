namespace Mogri.Controls;

public partial class ImageResultControl : ContentView
{
    public static BindableProperty ImageProperty = BindableProperty.Create(nameof(Image),
        typeof(Image), typeof(ImageResultControl), default(Image));

    public static BindableProperty IsLoadingProperty = BindableProperty.Create(nameof(IsLoading),
        typeof(bool), typeof(ImageResultControl), true, propertyChanged: (bindable, oldValue, newValue) =>
        {
            ((ImageResultControl)bindable).OnIsLoadingChanged();
        });

    public static BindableProperty SourceProperty = BindableProperty.Create(nameof(Source),
        typeof(ImageSource), typeof(ImageResultControl), default(ImageSource), propertyChanged: (bindable, oldValue, newValue) =>
        {
            ((ImageResultControl)bindable).OnImageSourceChanged();
        });

    public ImageSource Source
    {
        get => (ImageSource)GetValue(SourceProperty);
        set => SetValue(SourceProperty, value);
    }

    public Image Image
    {
        get => (Image)GetValue(ImageProperty);
        set => SetValue(ImageProperty, value);
    }

    public bool IsLoading
    {
        get => (bool)GetValue(IsLoadingProperty);
        set => SetValue(IsLoadingProperty, value);
    }

    private bool _isAnimatingIn;

    public ImageResultControl()
    {
        InitializeComponent();

        Image = ImageControl;
    }

    private async void OnIsLoadingChanged()
    {
        try
        {
            if (!IsLoading)
            {
                await animateImageInAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error animating image on loading change: {ex}");
        }
    }

    private async void OnImageSourceChanged()
    {
        try
        {
            var oldSource = ImageControl.Source;
            ImageControl.Source = null;
            (oldSource as IDisposable)?.Dispose();

            if (Source != null)
            {
                ImageControl.Source = Source;

                await animateImageInAsync();
            }
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error updating image source: {ex}");
        }
    }

    private async Task animateImageInAsync()
    {
        if (_isAnimatingIn || Source == null || ImageControl.Scale != 0)
        {
            return;
        }

        _isAnimatingIn = true;
        try
        {
            // Avoid possible animation hitches caused by image loading
            await Task.Delay(300);

            if (Handler != null)
            {
                await ImageControl.ScaleToAsync(1, 250u, Easing.CubicInOut);
            }
        }
        finally
        {
            _isAnimatingIn = false;
            if (ImageControl.Scale < 1)
            {
                ImageControl.Scale = 1;
            }
        }
    }
}

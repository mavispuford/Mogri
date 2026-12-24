using System.ComponentModel;
using Mogri.Controls;
using Mogri.Helpers;
using Mogri.Interfaces.ViewModels;
using SkiaSharp.Views.Maui.Controls;

namespace Mogri.Views;

public partial class MainPage : BasePage
{
    public MainPage()
    {
        InitializeComponent();

        ImageLayout.ChildAdded += ImageLayout_ChildAdded;
        ImageLayout.ChildRemoved += ImageLayout_ChildRemoved;
        MainGrid.SizeChanged += MainGrid_SizeChanged;
    }

    private async void ImageLayout_ChildAdded(object? sender, ElementEventArgs e)
    {
        if (e.Element is ImageResultControl imageResult)
        {
            imageResult.PropertyChanged += onImageResultPropertyChanged;
        }

        updateResultTileSizes();

        if (e.Element is VisualElement visualElement)
        {
            try
            {
                if (visualElement.Handler != null)
                {
                    await visualElement.ScaleToAsync(1, 250u, Easing.CubicInOut);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Error animating result tile: {ex}");
            }
        }
    }

    private void ImageLayout_ChildRemoved(object? sender, ElementEventArgs e)
    {
        if (e.Element is ImageResultControl imageResult)
        {
            imageResult.PropertyChanged -= onImageResultPropertyChanged;
        }

        updateResultTileSizes();
    }

    private void onImageResultPropertyChanged(object? sender, PropertyChangedEventArgs e)
    {
        if (e.PropertyName == ImageResultControl.SourceProperty.PropertyName)
        {
            updateResultTileSizes();
        }
    }

    private void MainGrid_SizeChanged(object? sender, EventArgs e)
    {
        updateResultTileSizes();
    }

    private void updateResultTileSizes()
    {
        var imageLayoutWidth = MainGrid.Width - MainGrid.Padding.HorizontalThickness;
        if (double.IsNaN(imageLayoutWidth) || double.IsInfinity(imageLayoutWidth) || imageLayoutWidth <= 0)
        {
            return;
        }

        var tiles = ImageLayout.Children.OfType<ImageResultControl>().ToList();
        if (tiles.Count == 0)
        {
            return;
        }

        foreach (var imageResult in tiles)
        {
            var aspectRatio = getTileAspectRatio(imageResult);
            var (imageWidth, imageHeight) = ResultTileLayoutHelper.CalculateTileSize(
                imageLayoutWidth,
                tiles.Count,
                aspectRatio);

            if (imageResult.Image != null)
            {
                // Attempt to work around this bug: https://github.com/dotnet/maui/issues/9712
                imageResult.Image.WidthRequest = imageWidth;
                imageResult.Image.HeightRequest = imageHeight;
            }

            imageResult.WidthRequest = imageWidth;
            imageResult.HeightRequest = imageHeight;
        }
    }

    private static double getTileAspectRatio(ImageResultControl imageResult)
    {
        if (imageResult.Source is SKBitmapImageSource { Bitmap: { Width: > 0, Height: > 0 } bitmap })
        {
            return ResultTileLayoutHelper.GetAspectRatio(bitmap.Width, bitmap.Height);
        }

        if (imageResult.BindingContext is IResultItemViewModel { Settings: { Width: > 0, Height: > 0 } settings })
        {
            return ResultTileLayoutHelper.GetAspectRatio(settings.Width, settings.Height);
        }

        return 1.0;
    }
}

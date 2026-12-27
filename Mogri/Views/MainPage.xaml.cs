using System.ComponentModel;
using Microsoft.Maui.Layouts;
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
        ResultsScrollView.SizeChanged += ResultsScrollView_SizeChanged;
    }

    private void ImageLayout_ChildAdded(object? sender, ElementEventArgs e)
    {
        if (e.Element is ImageResultControl imageResult)
        {
            imageResult.PropertyChanged += onImageResultPropertyChanged;
        }

        updateResultTileSizes();

        if (e.Element is VisualElement visualElement)
        {
            if (visualElement.Handler != null)
            {
                _ = animateResultTileInAsync(visualElement);
            }
            else
            {
                visualElement.HandlerChanged += onResultTileHandlerChanged;
            }
        }
    }

    private void onResultTileHandlerChanged(object? sender, EventArgs e)
    {
        if (sender is VisualElement visualElement && visualElement.Handler != null)
        {
            visualElement.HandlerChanged -= onResultTileHandlerChanged;
            updateResultTileSizes();
            _ = animateResultTileInAsync(visualElement);
        }
    }

    private async Task animateResultTileInAsync(VisualElement visualElement)
    {
        try
        {
            await visualElement.ScaleToAsync(1, 250u, Easing.CubicInOut);
        }
        catch (Exception ex)
        {
            System.Diagnostics.Debug.WriteLine($"Error animating result tile: {ex}");
        }
        finally
        {
            if (visualElement.Parent == ImageLayout && visualElement.Scale < 1)
            {
                visualElement.Scale = 1;
            }
        }
    }

    private void ImageLayout_ChildRemoved(object? sender, ElementEventArgs e)
    {
        if (e.Element is VisualElement visualElement)
        {
            visualElement.HandlerChanged -= onResultTileHandlerChanged;
        }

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

    private void ResultsScrollView_SizeChanged(object? sender, EventArgs e)
    {
        updateResultTileSizes();
    }

    private void updateResultTileSizes()
    {
        var imageLayoutWidth = ResultsScrollView.Width;
        if (double.IsNaN(imageLayoutWidth) || double.IsInfinity(imageLayoutWidth) || imageLayoutWidth <= 0)
        {
            imageLayoutWidth = MainGrid.Width - MainGrid.Padding.HorizontalThickness;
        }

        if (double.IsNaN(imageLayoutWidth) || double.IsInfinity(imageLayoutWidth) || imageLayoutWidth <= 0)
        {
            return;
        }

        var imageLayoutHeight = ResultsScrollView.Height;
        if (double.IsNaN(imageLayoutHeight) || double.IsInfinity(imageLayoutHeight) || imageLayoutHeight <= 0)
        {
            imageLayoutHeight = 0;
        }

        var tiles = ImageLayout.Children.OfType<ImageResultControl>().ToList();
        if (tiles.Count == 0)
        {
            return;
        }

        var isSingleTile = tiles.Count == 1;
        ImageLayout.VerticalOptions = isSingleTile ? LayoutOptions.Center : LayoutOptions.Start;
        ImageLayout.AlignContent = isSingleTile ? FlexAlignContent.Center : FlexAlignContent.Start;

        foreach (var imageResult in tiles)
        {
            var aspectRatio = getTileAspectRatio(imageResult);
            var (imageWidth, imageHeight) = ResultTileLayoutHelper.CalculateTileSize(
                imageLayoutWidth,
                tiles.Count,
                aspectRatio,
                containerHeight: imageLayoutHeight);

            imageResult.Margin = isSingleTile
                ? new Thickness(0)
                : new Thickness(0, 0, 0, ResultTileLayoutHelper.DefaultColumnSpacing);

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

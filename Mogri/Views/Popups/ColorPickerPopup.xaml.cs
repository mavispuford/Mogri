using Mogri.Helpers;

namespace Mogri.Views.Popups;

public partial class ColorPickerPopup : BasePopup
{
    private const double MinSwatchSize = 44.0;
    private const double SwatchSpacing = 8.0;
    private const double MinScrollHeight = 120.0;

    public ColorPickerPopup()
    {
        InitializeComponent();

        SizeChanged += onLayoutMetricsChanged;
        HeaderSection.SizeChanged += onLayoutMetricsChanged;
        FooterSection.SizeChanged += onLayoutMetricsChanged;
        SwatchesContainer.SizeChanged += onSwatchesContainerSizeChanged;

        SwatchesGrid.ChildAdded += onSwatchesGridChildrenChanged;
        SwatchesGrid.ChildRemoved += onSwatchesGridChildrenChanged;
        ImageSwatchesGrid.ChildAdded += onImageSwatchesGridChildrenChanged;
        ImageSwatchesGrid.ChildRemoved += onImageSwatchesGridChildrenChanged;
    }

    private void onLayoutMetricsChanged(object? sender, EventArgs e)
    {
        updateMaxScrollHeight();
    }

    private void onSwatchesContainerSizeChanged(object? sender, EventArgs e)
    {
        layoutSwatchGrid(SwatchesGrid);
        layoutSwatchGrid(ImageSwatchesGrid);
    }

    private bool _swatchLayoutPending;

    private void onSwatchesGridChildrenChanged(object? sender, ElementEventArgs e)
    {
        scheduleSwatchGridLayout();
    }

    private void onImageSwatchesGridChildrenChanged(object? sender, ElementEventArgs e)
    {
        scheduleSwatchGridLayout();
    }

    private void scheduleSwatchGridLayout()
    {
        if (_swatchLayoutPending)
        {
            return;
        }

        _swatchLayoutPending = true;
        Dispatcher.Dispatch(() =>
        {
            _swatchLayoutPending = false;
            layoutSwatchGrid(SwatchesGrid);
            layoutSwatchGrid(ImageSwatchesGrid);
        });
    }

    private void layoutSwatchGrid(Grid grid)
    {
        var count = grid.Children.Count;
        if (count == 0)
        {
            if (grid.ColumnDefinitions.Count > 0)
            {
                grid.ColumnDefinitions.Clear();
            }

            if (grid.RowDefinitions.Count > 0)
            {
                grid.RowDefinitions.Clear();
            }

            return;
        }

        var containerWidth = SwatchesContainer.Width > 0
            ? SwatchesContainer.Width
            : grid.Width > 0
                ? grid.Width
                : 0;

        var (columns, rows, swatchSize) = SwatchGridLayoutHelper.CalculateLayout(
            containerWidth,
            count,
            MinSwatchSize,
            SwatchSpacing);

        if (grid.ColumnDefinitions.Count != columns)
        {
            grid.ColumnDefinitions.Clear();
            for (var c = 0; c < columns; c++)
            {
                grid.ColumnDefinitions.Add(new ColumnDefinition(GridLength.Star));
            }
        }

        var needsRowUpdate = grid.RowDefinitions.Count != rows ||
                             (rows > 0 && Math.Abs(grid.RowDefinitions[0].Height.Value - swatchSize) > 0.5);

        if (needsRowUpdate)
        {
            grid.RowDefinitions.Clear();
            for (var r = 0; r < rows; r++)
            {
                grid.RowDefinitions.Add(new RowDefinition(new GridLength(swatchSize, GridUnitType.Absolute)));
            }
        }

        for (var i = 0; i < count; i++)
        {
            if (grid.Children[i] is not BindableObject child)
            {
                continue;
            }

            var targetRow = i / columns;
            var targetColumn = i % columns;

            if (Grid.GetRow(child) != targetRow)
            {
                Grid.SetRow(child, targetRow);
            }

            if (Grid.GetColumn(child) != targetColumn)
            {
                Grid.SetColumn(child, targetColumn);
            }
        }
    }

    private void updateMaxScrollHeight()
    {
        if (Height <= 0)
        {
            return;
        }

        var headerHeight = HeaderSection.Height > 0 ? HeaderSection.Height : 90.0;
        var footerHeight = FooterSection.Height > 0 ? FooterSection.Height : 48.0;
        var verticalChrome = PopupBorder.Margin.VerticalThickness +
                             PopupBorder.Padding.VerticalThickness +
                             MainGrid.RowSpacing * 2;
        var maxScrollHeight = Math.Max(MinScrollHeight, Height - verticalChrome - headerHeight - footerHeight);

        if (Math.Abs(SwatchesScrollView.MaximumHeightRequest - maxScrollHeight) > 1.0)
        {
            SwatchesScrollView.MaximumHeightRequest = maxScrollHeight;
        }
    }
}

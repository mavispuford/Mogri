using System.Collections.ObjectModel;
using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class CanvasHistoryPopupViewModelTests
{
    [Fact]
    public async Task ApplyQueryAttributes_WithLayersAndCheckpoints_SeparatesSectionsAndMarksOnlyTopSnapshotRevertable()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var serviceProvider = new Mock<IServiceProvider>();
        serviceProvider
            .Setup(provider => provider.GetService(typeof(ICanvasHistoryItemViewModel)))
            .Returns(() => new CanvasHistoryItemViewModel(popupService.Object));

        using var maskLine = new MaskLineViewModel
        {
            Order = 3,
            MaskEffect = MaskEffect.Paint,
            Color = Colors.Red,
            Alpha = 0.5f,
            BrushSize = 10f
        };
        var olderSnapshot = new SnapshotCanvasActionViewModel
        {
            Order = 1,
            SnapshotId = "snap-1",
            Description = "Flatten"
        };
        var newerSnapshot = new SnapshotCanvasActionViewModel
        {
            Order = 2,
            SnapshotId = "snap-2",
            Description = "Smart Remove"
        };

        var viewModel = new CanvasHistoryPopupViewModel(
            popupService.Object,
            serviceProvider.Object,
            new Mock<ICanvasHistoryService>().Object);

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { "Actions", new ObservableCollection<CanvasActionViewModel> { olderSnapshot, newerSnapshot, maskLine } }
        });

        try
        {
            // Assert
            Assert.Equal(3, viewModel.Items.Count);
            Assert.True(viewModel.HasLayers);
            Assert.True(viewModel.HasCheckpoints);
            Assert.False(viewModel.IsEmpty);
            Assert.Single(viewModel.LayerItems);
            Assert.Equal(2, viewModel.CheckpointItems.Count);
            Assert.True(viewModel.CheckpointItems[0].IsDeletable);
            Assert.Equal("Smart Remove", viewModel.CheckpointItems[0].Description);
            Assert.False(viewModel.CheckpointItems[1].IsDeletable);
            Assert.Equal("Flatten", viewModel.CheckpointItems[1].Description);
        }
        finally
        {
            await viewModel.OnDisappearingAsync();
        }
    }

    [Fact]
    public async Task ApplyQueryAttributes_WithNoItems_SetsEmptyStateFlags()
    {
        // Arrange
        var viewModel = new CanvasHistoryPopupViewModel(
            new Mock<IPopupService>().Object,
            new Mock<IServiceProvider>().Object,
            new Mock<ICanvasHistoryService>().Object);

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { "Actions", new ObservableCollection<CanvasActionViewModel>() },
            { "TextElements", new ObservableCollection<TextElementViewModel>() }
        });

        try
        {
            // Assert
            Assert.Empty(viewModel.Items);
            Assert.Empty(viewModel.LayerItems);
            Assert.Empty(viewModel.CheckpointItems);
            Assert.False(viewModel.HasLayers);
            Assert.False(viewModel.HasCheckpoints);
            Assert.True(viewModel.IsEmpty);
        }
        finally
        {
            await viewModel.OnDisappearingAsync();
        }
    }
}

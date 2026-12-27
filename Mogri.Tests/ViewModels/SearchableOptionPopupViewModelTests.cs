using Moq;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class SearchableOptionPopupViewModelTests
{
    [Fact]
    public void ApplyQueryAttributes_PopulatesOptionsMarksSelectedAndComputesSummary()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var items = new List<SearchableOptionItem>
        {
            new("a.safetensors", "a.safetensors", "SDXL"),
            new("b.safetensors", "b.safetensors", "Flux")
        };

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            [NavigationParams.OptionTitle] = "Select Model",
            [NavigationParams.OptionPlaceholder] = "Search models...",
            [NavigationParams.OptionItems] = items,
            [NavigationParams.SelectedOptionKey] = "b.safetensors"
        });

        // Assert
        Assert.Equal("Select Model", viewModel.Title);
        Assert.Equal("Search models...", viewModel.SearchPlaceholder);
        Assert.Equal(2, viewModel.FilteredOptions.Count);
        Assert.False(viewModel.FilteredOptions[0].IsSelected);
        Assert.True(viewModel.FilteredOptions[1].IsSelected);
        Assert.Equal("2 options", viewModel.ResultSummary);
        Assert.False(viewModel.HasSearchText);
    }

    [Fact]
    public void SearchText_MultiTokenAcrossSubtitleAndTitle_FiltersAndUpdatesSummaryAndEmptyMessage()
    {
        // Arrange
        var viewModel = CreateViewModel();
        var items = new List<SearchableOptionItem>
        {
            new("sdxl/juggernaut.safetensors", "juggernaut.safetensors", "sdxl", "sdxl juggernaut.safetensors"),
            new("flux/dev.safetensors", "dev.safetensors", "flux", "flux dev.safetensors"),
            new("sdxl/pony.safetensors", "pony.safetensors", "sdxl", "sdxl pony.safetensors")
        };
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            [NavigationParams.OptionItems] = items,
            [NavigationParams.OptionEmptyMessage] = "No models available."
        });

        // Act 1: matching multi-token query
        viewModel.SearchText = "sdxl jug";

        // Assert 1
        Assert.True(viewModel.HasSearchText);
        Assert.Single(viewModel.FilteredOptions);
        Assert.Equal("sdxl/juggernaut.safetensors", viewModel.FilteredOptions[0].Key);
        Assert.Equal("1 of 3", viewModel.ResultSummary);

        // Act 2: non-matching query
        viewModel.SearchText = "krea";

        // Assert 2
        Assert.Empty(viewModel.FilteredOptions);
        Assert.Equal("0 of 3", viewModel.ResultSummary);
        Assert.Equal("No matches found.", viewModel.EmptyMessage);

        // Act 3: clear search
        viewModel.ClearSearchCommand.Execute(null);

        // Assert 3
        Assert.Equal(string.Empty, viewModel.SearchText);
        Assert.False(viewModel.HasSearchText);
        Assert.Equal(3, viewModel.FilteredOptions.Count);
        Assert.Equal("3 options", viewModel.ResultSummary);
        Assert.Equal("No models available.", viewModel.EmptyMessage);
    }

    [Fact]
    public async Task SelectOptionCommand_ClosesPopupWithSelectedKey()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = CreateViewModel(popupService);
        var option = new SearchableOptionItem("model_a.safetensors", "model_a.safetensors");

        // Act
        await viewModel.SelectOptionCommand.ExecuteAsync(option);

        // Assert
        popupService.Verify(service => service.ClosePopupAsync(viewModel, "model_a.safetensors"), Times.Once);
    }

    [Fact]
    public async Task CancelCommand_ClosesPopupWithNullResult()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = CreateViewModel(popupService);

        // Act
        await viewModel.CancelCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(service => service.ClosePopupAsync(viewModel, null), Times.Once);
    }

    private static SearchableOptionPopupViewModel CreateViewModel(Mock<IPopupService>? popupService = null)
    {
        return new SearchableOptionPopupViewModel((popupService ?? new Mock<IPopupService>()).Object);
    }
}

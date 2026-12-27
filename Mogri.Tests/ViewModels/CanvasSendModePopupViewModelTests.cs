using Moq;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels.Popups;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class CanvasSendModePopupViewModelTests
{
    [Fact]
    public void Options_ContainsAllFourCanvasUseModesWithInpaintAsDefault()
    {
        // Arrange
        var viewModel = new CanvasSendModePopupViewModel(new Mock<IPopupService>().Object);

        // Act
        var options = viewModel.Options;

        // Assert
        Assert.Equal(4, options.Count);
        Assert.Equal(
            [CanvasUseMode.Inpaint, CanvasUseMode.PaintOnly, CanvasUseMode.MaskOnly, CanvasUseMode.ImageOnly],
            options.Select(option => option.Mode).ToArray());
        Assert.Single(options, option => option.IsDefault);
        Assert.True(options.First(option => option.Mode == CanvasUseMode.Inpaint).IsDefault);
        Assert.All(options, option => Assert.False(string.IsNullOrWhiteSpace(option.Description)));
        Assert.All(options, option => Assert.False(string.IsNullOrWhiteSpace(option.PayloadSummary)));
        Assert.All(options, option => Assert.False(option.HasPreviewImage));
    }

    [Fact]
    public void ApplyQueryAttributes_ForFullCanvas_SetsTitleAndCanvasSubtitle()
    {
        // Arrange
        var viewModel = new CanvasSendModePopupViewModel(new Mock<IPopupService>().Object);

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, "Send Canvas As" },
            { NavigationParams.IsBoundingBoxSnip, false }
        });

        // Assert
        Assert.Equal("Send Canvas As", viewModel.Title);
        Assert.Equal("Choose how your canvas layers are sent to Img2Img.", viewModel.Subtitle);
    }

    [Fact]
    public void ApplyQueryAttributes_ForSnip_SetsTitleAndSnipSubtitle()
    {
        // Arrange
        var viewModel = new CanvasSendModePopupViewModel(new Mock<IPopupService>().Object);

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.OptionTitle, "Snip Selection As" },
            { NavigationParams.IsBoundingBoxSnip, true }
        });

        // Assert
        Assert.Equal("Snip Selection As", viewModel.Title);
        Assert.Equal("Choose how your snipped selection is sent to Img2Img.", viewModel.Subtitle);
    }

    [Fact]
    public async Task SelectModeCommand_WithOption_ClosesPopupWithSelectedMode()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = new CanvasSendModePopupViewModel(popupService.Object);
        var maskOnly = viewModel.Options.First(option => option.Mode == CanvasUseMode.MaskOnly);

        // Act
        await viewModel.SelectModeCommand.ExecuteAsync(maskOnly);

        // Assert
        popupService.Verify(
            p => p.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), CanvasUseMode.MaskOnly),
            Times.Once);
    }

    [Fact]
    public async Task CancelCommand_ClosesPopupWithNullResult()
    {
        // Arrange
        var popupService = new Mock<IPopupService>();
        var viewModel = new CanvasSendModePopupViewModel(popupService.Object);

        // Act
        await viewModel.CancelCommand.ExecuteAsync(null);

        // Assert
        popupService.Verify(
            p => p.ClosePopupAsync(It.IsAny<IPopupBaseViewModel>(), null),
            Times.Once);
    }
}

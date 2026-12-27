using Moq;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.ViewModels;
using SkiaSharp;
using SkiaSharp.Views.Maui.Controls;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class ResolutionSelectPopupViewModelTests
{
    [Theory]
    [InlineData(1024, 1024, 720, 720, 720)]
    [InlineData(1368, 768, 1000, 1000, 560)]
    [InlineData(1184, 888, 900, 896, 672)]
    [InlineData(768, 1368, 512, 512, 912)]
    [InlineData(888, 1184, 600, 600, 800)]
    [InlineData(1170, 2532, 600, 600, 1296)]
    [InlineData(1000, 777, 1200, 1200, 936)]
    public void WidthSliderValue_WithPreserveAspectRatio_SnapsSmoothlyWithoutFreezing(
        double initialWidth,
        double initialHeight,
        double requestedWidth,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, initialWidth },
            { NavigationParams.Height, initialHeight }
        });
        var originalRatio = viewModel.AspectRatioDouble;
        var originalRatioString = viewModel.AspectRatioString;

        // Act
        viewModel.WidthSliderValue = requestedWidth;

        // Assert
        Assert.Equal(expectedWidth, viewModel.Width);
        Assert.Equal(expectedHeight, viewModel.Height);
        Assert.Equal(0, viewModel.Width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, viewModel.Height % Constants.ResolutionValueDivisor);
        Assert.Equal(originalRatio, viewModel.AspectRatioDouble, 6);
        Assert.Equal(originalRatioString, viewModel.AspectRatioString);
    }

    [Theory]
    [InlineData(1024, 1024, 720, 720, 720)]
    [InlineData(1368, 768, 600, 1072, 600)]
    [InlineData(1184, 888, 600, 800, 600)]
    [InlineData(768, 1368, 1000, 560, 1000)]
    [InlineData(888, 1184, 800, 600, 800)]
    [InlineData(1170, 2532, 1000, 464, 1000)]
    [InlineData(1000, 777, 900, 1152, 896)]
    public void HeightSliderValue_WithPreserveAspectRatio_SnapsSmoothlyWithoutFreezing(
        double initialWidth,
        double initialHeight,
        double requestedHeight,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, initialWidth },
            { NavigationParams.Height, initialHeight }
        });
        var originalRatio = viewModel.AspectRatioDouble;
        var originalRatioString = viewModel.AspectRatioString;

        // Act
        viewModel.HeightSliderValue = requestedHeight;

        // Assert
        Assert.Equal(expectedWidth, viewModel.Width);
        Assert.Equal(expectedHeight, viewModel.Height);
        Assert.Equal(0, viewModel.Width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, viewModel.Height % Constants.ResolutionValueDivisor);
        Assert.Equal(originalRatio, viewModel.AspectRatioDouble, 6);
        Assert.Equal(originalRatioString, viewModel.AspectRatioString);
    }

    [Theory]
    [InlineData(ModelType.SDXL, "1:1", 1024, 1024)]
    [InlineData(ModelType.SDXL, "3:4", 888, 1184)]
    [InlineData(ModelType.SDXL, "4:3", 1184, 888)]
    [InlineData(ModelType.SDXL, "9:16", 768, 1368)]
    [InlineData(ModelType.SDXL, "16:9", 1368, 768)]
    [InlineData(ModelType.SD15, "1:1", 512, 512)]
    [InlineData(ModelType.SD15, "3:4", 440, 584)]
    [InlineData(ModelType.SD15, "4:3", 584, 440)]
    [InlineData(ModelType.SD15, "9:16", 384, 680)]
    [InlineData(ModelType.SD15, "16:9", 680, 384)]
    public void SelectAspectRatioPresetCommand_ScalesToModelPixelBudget(
        ModelType modelType,
        string preset,
        double expectedWidth,
        double expectedHeight)
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.ModelType, modelType }
        });

        // Act
        viewModel.SelectAspectRatioPresetCommand.Execute(preset);

        // Assert
        Assert.Equal(expectedWidth, viewModel.Width);
        Assert.Equal(expectedHeight, viewModel.Height);
        Assert.Equal(preset, viewModel.SelectedPresetRatio);
        Assert.Equal(preset, viewModel.AspectRatioString);
    }

    [Fact]
    public void SelectAspectRatioPresetCommand_WithoutModelType_UsesInitialCanvasPixelBudget()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 512d },
            { NavigationParams.Height, 512d }
        });

        // Act
        viewModel.SelectAspectRatioPresetCommand.Execute("16:9");

        // Assert
        Assert.Equal(680, viewModel.Width);
        Assert.Equal(384, viewModel.Height);
        Assert.Equal("16:9", viewModel.SelectedPresetRatio);
    }

    [Theory]
    [InlineData(1170, 2532, "195:422", 2048, 944, "422:195", null)]
    [InlineData(1368, 768, "57:32", 768, 1368, "32:57", "9:16")]
    public void SwapOrientationCommand_SwapsDimensionsAndInvertsAspectRatio(
        double initialWidth,
        double initialHeight,
        string initialRatioString,
        double expectedWidth,
        double expectedHeight,
        string expectedRatioString,
        string? expectedPreset)
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, initialWidth },
            { NavigationParams.Height, initialHeight }
        });
        Assert.Equal(initialRatioString, viewModel.AspectRatioString);
        var originalRatio = viewModel.AspectRatioDouble;

        // Act
        viewModel.SwapOrientationCommand.Execute(null);

        // Assert
        Assert.Equal(expectedWidth, viewModel.Width);
        Assert.Equal(expectedHeight, viewModel.Height);
        Assert.Equal(expectedRatioString, viewModel.AspectRatioString);
        Assert.Equal(1d / originalRatio, viewModel.AspectRatioDouble, 6);
        Assert.Equal(expectedPreset, viewModel.SelectedPresetRatio);
    }

    [Fact]
    public void SwapOrientationCommand_AfterPresetSelection_PreservesExactPresetStrings()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.ModelType, ModelType.SDXL }
        });
        viewModel.SelectAspectRatioPresetCommand.Execute("16:9");
        Assert.Equal("16:9", viewModel.AspectRatioString);

        // Act
        viewModel.SwapOrientationCommand.Execute(null);

        // Assert
        Assert.Equal(768, viewModel.Width);
        Assert.Equal(1368, viewModel.Height);
        Assert.Equal("9:16", viewModel.AspectRatioString);
        Assert.Equal("9:16", viewModel.SelectedPresetRatio);
    }

    [Theory]
    [InlineData("3:2", 1.5, "3:2")]
    [InlineData("2.39:1", 2.39, "2.39:1")]
    [InlineData("1.85:1", 1.85, "1.85:1")]
    public void AspectRatioEntryValue_ArbitraryOrDecimalRatio_AppliesRatioAndClearsPresetSelection(
        string ratioInput,
        double expectedRatioDouble,
        string expectedRatioString)
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.ModelType, ModelType.SDXL }
        });
        Assert.Equal("1:1", viewModel.SelectedPresetRatio);

        // Act
        viewModel.AspectRatioEntryValue = ratioInput;

        // Assert
        Assert.Equal(expectedRatioDouble, viewModel.AspectRatioDouble, 6);
        Assert.Equal(expectedRatioString, viewModel.AspectRatioString);
        Assert.Null(viewModel.SelectedPresetRatio);
        Assert.Equal(0, viewModel.Width % Constants.ResolutionValueDivisor);
        Assert.Equal(0, viewModel.Height % Constants.ResolutionValueDivisor);
    }

    [Fact]
    public void SwapOrientationCommand_AfterDecimalRatio_InvertsFormattedRatio()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.ModelType, ModelType.SDXL }
        });
        viewModel.AspectRatioEntryValue = "2.39:1";
        var originalWidth = viewModel.Width;
        var originalHeight = viewModel.Height;

        // Act
        viewModel.SwapOrientationCommand.Execute(null);

        // Assert
        Assert.Equal(originalHeight, viewModel.Width);
        Assert.Equal(originalWidth, viewModel.Height);
        Assert.Equal("1:2.39", viewModel.AspectRatioString);
        Assert.Equal(1d / 2.39, viewModel.AspectRatioDouble, 6);
    }

    [Fact]
    public void WidthEntryValue_UnderCommaDecimalCulture_DoesNotTreatDotAsThousandsSeparator()
    {
        // Arrange
        var originalCulture = System.Globalization.CultureInfo.CurrentCulture;
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 512d },
            { NavigationParams.Height, 512d },
            { NavigationParams.ModelType, ModelType.SD15 }
        });

        try
        {
            System.Globalization.CultureInfo.CurrentCulture = new System.Globalization.CultureInfo("de-DE");

            // Act
            viewModel.WidthEntryValue = "512.5";

            // Assert
            Assert.Equal(512, viewModel.Width);
        }
        finally
        {
            System.Globalization.CultureInfo.CurrentCulture = originalCulture;
        }
    }

    [Fact]
    public async Task MatchSourceImageAspectRatioCommand_RestoresSourceImageRatio_AndOnDisappearingDisposesBitmap()
    {
        // Arrange
        var bitmap = new SKBitmap(1170, 2532);
        var imageService = new Mock<IImageService>();
        imageService
            .Setup(service => service.GetImageSourceFromContentTypeStringAsync("source-img", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = bitmap });

        var viewModel = CreateViewModel(imageService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.InitImgString, "source-img" },
            { NavigationParams.ModelType, ModelType.SDXL }
        });

        try
        {
            await viewModel.OnAppearingAsync();
            Assert.True(viewModel.HasSourceImageAspectRatio);

            viewModel.SelectAspectRatioPresetCommand.Execute("16:9");
            Assert.Equal("16:9", viewModel.SelectedPresetRatio);

            // Act
            viewModel.MatchSourceImageAspectRatioCommand.Execute(null);

            // Assert
            Assert.Equal("195:422", viewModel.AspectRatioString);
            Assert.Equal(1170d / 2532d, viewModel.AspectRatioDouble, 6);
            Assert.Null(viewModel.SelectedPresetRatio);
            Assert.Equal(0, viewModel.Width % Constants.ResolutionValueDivisor);
            Assert.Equal(0, viewModel.Height % Constants.ResolutionValueDivisor);
        }
        finally
        {
            await viewModel.OnDisappearingAsync();
        }

        Assert.Null(viewModel.InitImageSource);
        Assert.Equal(IntPtr.Zero, bitmap.Handle);
    }

    [Fact]
    public void WidthSliderValue_WhenPreserveAspectRatioDisabled_RecalculatesAspectRatio()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d }
        });
        viewModel.PreserveAspectRatio = false;

        // Act
        viewModel.WidthSliderValue = 1536;

        // Assert
        Assert.Equal(1536, viewModel.Width);
        Assert.Equal(1024, viewModel.Height);
        Assert.Equal(1.5, viewModel.AspectRatioDouble, 6);
        Assert.Equal("3:2", viewModel.AspectRatioString);
        Assert.Null(viewModel.SelectedPresetRatio);
    }

    [Fact]
    public void ApplyQueryAttributes_OversizedArbitraryDimensions_PreservesExactAspectRatio()
    {
        // Arrange
        var viewModel = CreateViewModel();

        // Act
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 3000d },
            { NavigationParams.Height, 1000d }
        });

        // Assert
        Assert.Equal(3.0, viewModel.AspectRatioDouble, 6);
        Assert.Equal("3:1", viewModel.AspectRatioString);
        Assert.Equal(Constants.MaximumWidthHeight, viewModel.Width);
        Assert.Equal(680, viewModel.Height);
    }

    [Fact]
    public async Task MatchSourceImageAspectRatioCommand_WithSourceImgString_UsesFullResolutionDimensionsOverThumbnail()
    {
        // Arrange
        var thumbBitmap = new SKBitmap(256, 170);
        var imageService = new Mock<IImageService>();
        imageService
            .Setup(s => s.GetImageSourceFromContentTypeStringAsync("thumb-img", It.IsAny<CancellationToken>()))
            .ReturnsAsync(new SKBitmapImageSource { Bitmap = thumbBitmap });
        imageService
            .Setup(s => s.GetStreamFromContentTypeStringAsync("full-img", It.IsAny<CancellationToken>()))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3]));
        imageService
            .Setup(s => s.GetImageDimensionsFromStream(It.IsAny<Stream>()))
            .Returns((1500, 1000));

        var viewModel = CreateViewModel(imageService.Object);
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d },
            { NavigationParams.InitImgString, "thumb-img" },
            { NavigationParams.SourceImgString, "full-img" },
            { NavigationParams.ModelType, ModelType.SDXL }
        });

        try
        {
            await viewModel.OnAppearingAsync();

            // Act
            viewModel.MatchSourceImageAspectRatioCommand.Execute(null);

            // Assert
            Assert.Equal("3:2", viewModel.AspectRatioString);
            Assert.Equal(1.5, viewModel.AspectRatioDouble, 6);
        }
        finally
        {
            await viewModel.OnDisappearingAsync();
        }
    }

    [Fact]
    public void WidthEntryValue_WhenNaN_DoesNotCorruptWidth()
    {
        // Arrange
        var viewModel = CreateViewModel();
        viewModel.ApplyQueryAttributes(new Dictionary<string, object>
        {
            { NavigationParams.Width, 1024d },
            { NavigationParams.Height, 1024d }
        });
        viewModel.PreserveAspectRatio = false;

        // Act
        viewModel.WidthEntryValue = "NaN";

        // Assert
        Assert.Equal(1024d, viewModel.Width);
        Assert.True(double.IsFinite(viewModel.Width));
    }

    private static ResolutionSelectPopupViewModel CreateViewModel(IImageService? imageService = null)
    {
        return new ResolutionSelectPopupViewModel(
            new Mock<IPopupService>().Object,
            imageService ?? new Mock<IImageService>().Object);
    }
}

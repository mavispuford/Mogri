using Moq;
using Mogri.Coordinators;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Models;
using SkiaSharp;
using Xunit;

namespace Mogri.Tests.Coordinators;

public class CanvasWorkflowCoordinatorTests
{
    [Fact]
    public async Task SaveImageAsync_WithBitmap_WritesPngToExternalStorage()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.CadetBlue);
        using var capturedStream = new MemoryStream();

        fileService
            .Setup(service => service.WriteImageFileToExternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>(), false))
            .Returns<string, Stream, bool>(async (name, stream, _) =>
            {
                await stream.CopyToAsync(capturedStream);
                return name;
            });

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        // Act
        var fileName = await coordinator.SaveImageAsync(sourceBitmap);

        // Assert
        Assert.StartsWith("CanvasImage-", fileName, StringComparison.Ordinal);
        Assert.EndsWith(".png", fileName, StringComparison.Ordinal);
        Assert.True(capturedStream.Length > 0);
        fileService.Verify(
            service => service.WriteImageFileToExternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>(), false),
            Times.Once);
    }

    [Fact]
    public async Task CreateImageToImageNavigationAsync_InpaintWithVisibleMask_IncludesMaskPayload()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.CreateMaskedBitmap(sourceBitmap, It.IsAny<SKBitmap>()))
            .Returns(CreateBitmap(SKColors.Black));
        bitmapService
            .Setup(service => service.CreateBlackAndWhiteMask(It.IsAny<SKBitmap>()))
            .Returns(CreateMaskBitmap());

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.Inpaint,
            HasMaskActions = true
        };

        // Act
        var result = await coordinator.CreateImageToImageNavigationAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.NotEqual(string.Empty, Assert.IsType<string>(result!.Parameters[NavigationParams.MaskImgString]));
        Assert.NotEqual(string.Empty, Assert.IsType<string>(result.Parameters[NavigationParams.InitImgString]));
    }

    [Fact]
    public async Task CreateImageToImageNavigationAsync_ImageOnly_LeavesMaskPayloadEmpty()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.ImageOnly,
            HasMaskActions = false
        };

        // Act
        var result = await coordinator.CreateImageToImageNavigationAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(string.Empty, Assert.IsType<string>(result!.Parameters[NavigationParams.MaskImgString]));
        bitmapService.Verify(service => service.CreateBlackAndWhiteMask(It.IsAny<SKBitmap>()), Times.Never);
    }

    [Fact]
    public async Task CreateCropNavigationAsync_WithCropRequest_UsesFixedBoundingBoxSize()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.CreateMaskedBitmap(sourceBitmap, It.IsAny<SKBitmap>()))
            .Returns(CreateBitmap(SKColors.Orange));
        bitmapService
            .Setup(service => service.GetCroppedBitmap(It.IsAny<SKBitmap>(), It.IsAny<SKRect>(), 2d, 512f))
            .Returns(CreateBitmap(SKColors.Green));
        bitmapService
            .Setup(service => service.CreateBlackAndWhiteMask(It.IsAny<SKBitmap>()))
            .Returns(CreateMaskBitmap());

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasCropWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.Inpaint,
            HasMaskActions = true,
            BoundingBox = new SKRect(0, 0, 2, 2),
            BoundingBoxScale = 2d,
            BoundingBoxSize = 512f
        };

        // Act
        var result = await coordinator.CreateCropNavigationAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(512d, Assert.IsType<double>(result!.Parameters[NavigationParams.ImageWidth]));
        Assert.Equal(512d, Assert.IsType<double>(result.Parameters[NavigationParams.ImageHeight]));
        Assert.NotEqual(string.Empty, Assert.IsType<string>(result.Parameters[NavigationParams.MaskImgString]));
    }

    [Fact]
    public async Task CreateCropNavigationAsync_WithLargeBoundingBoxSize_CapsPayloadAndBitmapTo2048()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.CreateMaskedBitmap(sourceBitmap, It.IsAny<SKBitmap>()))
            .Returns(CreateBitmap(SKColors.Orange));
        bitmapService
            .Setup(service => service.GetCroppedBitmap(It.IsAny<SKBitmap>(), It.IsAny<SKRect>(), 1d, 4096f))
            .Returns(() =>
            {
                var largeBitmap = new SKBitmap(4096, 4096);
                largeBitmap.Erase(SKColors.Green);
                return largeBitmap;
            });
        bitmapService
            .Setup(service => service.CreateBlackAndWhiteMask(It.IsAny<SKBitmap>()))
            .Returns(() =>
            {
                var mask = new SKBitmap(4096, 4096);
                mask.Erase(SKColors.Transparent);
                mask.SetPixel(2048, 2048, SKColors.Black);
                return mask;
            });

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasCropWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.Inpaint,
            HasMaskActions = true,
            BoundingBox = new SKRect(0, 0, 4096, 4096),
            BoundingBoxScale = 1d,
            BoundingBoxSize = 4096f
        };

        // Act
        var result = await coordinator.CreateCropNavigationAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(2048d, Assert.IsType<double>(result!.Parameters[NavigationParams.ImageWidth]));
        Assert.Equal(2048d, Assert.IsType<double>(result.Parameters[NavigationParams.ImageHeight]));

        using var decodedInit = DecodeDataUri(Assert.IsType<string>(result.Parameters[NavigationParams.InitImgString]));
        using var decodedMask = DecodeDataUri(Assert.IsType<string>(result.Parameters[NavigationParams.MaskImgString]));
        Assert.Equal(2048, decodedInit.Width);
        Assert.Equal(2048, decodedInit.Height);
        Assert.Equal(2048, decodedMask.Width);
        Assert.Equal(2048, decodedMask.Height);
    }

    [Fact]
    public async Task CreateCropNavigationAsync_WithSubMinimumBoundingBoxSize_FloorsProposedDimensionsTo64()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.GetCroppedBitmap(It.IsAny<SKBitmap>(), It.IsAny<SKRect>(), 1d, 32f))
            .Returns(() =>
            {
                var smallBitmap = new SKBitmap(32, 32);
                smallBitmap.Erase(SKColors.Green);
                return smallBitmap;
            });

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasCropWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.ImageOnly,
            HasMaskActions = false,
            BoundingBox = new SKRect(0, 0, 32, 32),
            BoundingBoxScale = 1d,
            BoundingBoxSize = 32f
        };

        // Act
        var result = await coordinator.CreateCropNavigationAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Equal(64d, Assert.IsType<double>(result!.Parameters[NavigationParams.ImageWidth]));
        Assert.Equal(64d, Assert.IsType<double>(result.Parameters[NavigationParams.ImageHeight]));
    }

    [Fact]
    public async Task ApplyPaintAndMasksAsync_WithoutMaskActions_ReturnsPreparedBitmapOwnership()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);
        using var preparedSourceBitmap = CreateBitmap(SKColors.Blue);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasFlattenWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            PreparedSourceBitmap = preparedSourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            HasMaskActions = false
        };

        // Act
        var result = await coordinator.ApplyPaintAndMasksAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Same(preparedSourceBitmap, result!.MergedBitmap);
        Assert.True(result.TransfersPreparedSourceBitmapOwnership);
        bitmapService.Verify(service => service.CreateMaskedBitmap(It.IsAny<SKBitmap>(), It.IsAny<SKBitmap>()), Times.Never);
    }

    [Fact]
    public async Task PatchAsync_UseLastOnly_PatchesImageAndUnloadsServices()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);
        using var patchedBitmap = CreateBitmap(SKColors.Red);

        actionBitmapService
            .Setup(service => service.CreatePatchMask(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2, true))
            .Returns(CreateMaskBitmap());
        patchService
            .Setup(service => service.PatchImageAsync(sourceBitmap, It.IsAny<SKBitmap>()))
            .ReturnsAsync(patchedBitmap);

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        var request = new CanvasPatchWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            UseLastOnly = true
        };

        // Act
        var result = await coordinator.PatchAsync(request);

        // Assert
        Assert.NotNull(result);
        Assert.Same(patchedBitmap, result!.PatchedBitmap);
        segmentationService.Verify(service => service.UnloadModel(), Times.Once);
        patchService.Verify(service => service.UnloadModel(), Times.Once);
        actionBitmapService.Verify(service => service.CreatePatchMask(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2, true), Times.Once);
    }

    [Fact]
    public async Task SaveImageAsync_WithIncludePaintAndMasksTrue_CompositesMaskOntoSavedBitmap()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);
        using var compositedBitmap = CreateBitmap(SKColors.Purple);
        using var capturedStream = new MemoryStream();
        var actions = new ICanvasRenderAction[] { Mock.Of<ICanvasRenderAction>() };

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(actions, 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.CreateMaskedBitmap(sourceBitmap, It.IsAny<SKBitmap>()))
            .Returns(compositedBitmap.Copy());
        fileService
            .Setup(service => service.WriteImageFileToExternalStorageAsync(It.IsAny<string>(), It.IsAny<Stream>(), false))
            .Returns<string, Stream, bool>(async (name, stream, _) =>
            {
                await stream.CopyToAsync(capturedStream);
                return name;
            });

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        // Act
        await coordinator.SaveImageAsync(sourceBitmap, actions, includePaintAndMasks: true);

        // Assert
        capturedStream.Position = 0;
        using var savedBitmap = SKBitmap.Decode(capturedStream);
        Assert.Equal(SKColors.Purple, savedBitmap.GetPixel(0, 0));
        bitmapService.Verify(service => service.CreateMaskedBitmap(sourceBitmap, It.IsAny<SKBitmap>()), Times.Once);
    }

    [Fact]
    public async Task CreateCropNavigationAsync_SetsIsBoundingBoxSnipTrue()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());
        bitmapService
            .Setup(service => service.GetCroppedBitmap(It.IsAny<SKBitmap>(), It.IsAny<SKRect>(), 1d, 512f))
            .Returns(CreateBitmap(SKColors.Green));

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        // Act
        var result = await coordinator.CreateCropNavigationAsync(new CanvasCropWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.ImageOnly,
            HasMaskActions = false,
            BoundingBox = new SKRect(0, 0, 2, 2),
            BoundingBoxScale = 1d,
            BoundingBoxSize = 512f
        });

        // Assert
        Assert.NotNull(result);
        Assert.True(Assert.IsType<bool>(result!.Parameters[NavigationParams.IsBoundingBoxSnip]));
    }

    [Fact]
    public async Task CreateImageToImageNavigationAsync_SetsIsBoundingBoxSnipFalse()
    {
        // Arrange
        var actionBitmapService = new Mock<ICanvasActionBitmapService>();
        var bitmapService = new Mock<ICanvasBitmapService>();
        var fileService = new Mock<IFileService>();
        var patchService = new Mock<IPatchService>();
        var segmentationService = new Mock<ISegmentationService>();
        using var sourceBitmap = CreateBitmap(SKColors.White);

        actionBitmapService
            .Setup(service => service.CreateRenderedLayer(It.IsAny<IEnumerable<ICanvasRenderAction>>(), 2, 2))
            .Returns(CreateMaskBitmap());

        var coordinator = CreateCoordinator(actionBitmapService, bitmapService, fileService, patchService, segmentationService);

        // Act
        var result = await coordinator.CreateImageToImageNavigationAsync(new CanvasWorkflowRequest
        {
            SourceBitmap = sourceBitmap,
            CanvasActions = Array.Empty<ICanvasRenderAction>(),
            CanvasUseMode = CanvasUseMode.ImageOnly,
            HasMaskActions = false
        });

        // Assert
        Assert.NotNull(result);
        Assert.False(Assert.IsType<bool>(result!.Parameters[NavigationParams.IsBoundingBoxSnip]));
    }

    private static CanvasWorkflowCoordinator CreateCoordinator(
        Mock<ICanvasActionBitmapService> actionBitmapService,
        Mock<ICanvasBitmapService> bitmapService,
        Mock<IFileService> fileService,
        Mock<IPatchService> patchService,
        Mock<ISegmentationService> segmentationService)
    {
        return new CanvasWorkflowCoordinator(
            actionBitmapService.Object,
            bitmapService.Object,
            fileService.Object,
            patchService.Object,
            segmentationService.Object);
    }

    private static SKBitmap CreateBitmap(SKColor color)
    {
        var bitmap = new SKBitmap(2, 2);
        using var canvas = new SKCanvas(bitmap);
        canvas.Clear(color);
        return bitmap;
    }

    private static SKBitmap CreateMaskBitmap()
    {
        var bitmap = new SKBitmap(2, 2);
        bitmap.Erase(SKColors.Transparent);
        bitmap.SetPixel(0, 0, SKColors.White);
        return bitmap;
    }

    private static SKBitmap DecodeDataUri(string dataUri)
    {
        var base64 = dataUri[(dataUri.IndexOf(",", StringComparison.Ordinal) + 1)..];
        var bytes = Convert.FromBase64String(base64);
        return SKBitmap.Decode(bytes);
    }
}
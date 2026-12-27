using Moq;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.ViewModels;
using Xunit;

namespace Mogri.Tests.ViewModels;

public class HistoryItemViewModelTests
{
    [Fact]
    public async Task InitWith_WhenThumbnailMissing_GeneratesAndWritesJpegThumbnail()
    {
        // Arrange
        var mainThreadService = CreateMainThreadService();
        var fileService = new Mock<IFileService>();
        var imageService = new Mock<IImageService>();
        var jpegBytes = new byte[] { 0xFF, 0xD8, 0xFF, 0xD9 };
        var expectedThumbName = HistoryThumbnailHelper.GetJpegThumbnailFileName("photo.png");
        var expectedThumbPath = $"/cache/{expectedThumbName}";

        fileService
            .Setup(f => f.TryGetExistingInternalFilePathAsync(It.IsAny<string>()))
            .ReturnsAsync((string?)null);
        fileService
            .Setup(f => f.GetFileStreamFromInternalStorageAsync("photo.png"))
            .ReturnsAsync(() => new MemoryStream([1, 2, 3]));
        fileService
            .Setup(f => f.WriteFileToInternalStorageAsync(expectedThumbName, jpegBytes))
            .ReturnsAsync(expectedThumbPath);
        imageService
            .Setup(s => s.CreateJpegThumbnailBytes(It.IsAny<Stream>(), HistoryThumbnailHelper.DefaultThumbnailSize, HistoryThumbnailHelper.DefaultThumbnailSize, HistoryThumbnailHelper.DefaultJpegQuality))
            .Returns(jpegBytes);

        var entity = new HistoryEntity { ImageFileName = "photo.png", ThumbnailFileName = expectedThumbName };
        var viewModel = new HistoryItemViewModel(mainThreadService.Object);

        // Act
        await viewModel.InitWith(entity, fileService.Object, imageService.Object, CancellationToken.None);

        // Assert
        Assert.Same(entity, viewModel.Entity);
        Assert.Equal("photo.png", viewModel.FileName);
        Assert.Equal(expectedThumbPath, viewModel.ThumbnailFileName);
        fileService.Verify(f => f.WriteFileToInternalStorageAsync(expectedThumbName, jpegBytes), Times.Once);
    }

    [Fact]
    public async Task InitWith_WhenCancelled_ThrowsOperationCanceledExceptionWithoutEncoding()
    {
        // Arrange
        var mainThreadService = CreateMainThreadService();
        var fileService = new Mock<IFileService>();
        var imageService = new Mock<IImageService>();
        using var cts = new CancellationTokenSource();
        cts.Cancel();

        var entity = new HistoryEntity { ImageFileName = "photo.png", ThumbnailFileName = "t.photo.jpg" };
        var viewModel = new HistoryItemViewModel(mainThreadService.Object);

        // Act & Assert
        await Assert.ThrowsAsync<OperationCanceledException>(
            () => viewModel.InitWith(entity, fileService.Object, imageService.Object, cts.Token));
        imageService.Verify(
            s => s.CreateJpegThumbnailBytes(It.IsAny<Stream>(), It.IsAny<int>(), It.IsAny<int>(), It.IsAny<int>()),
            Times.Never);
    }

    private static Mock<IMainThreadService> CreateMainThreadService()
    {
        var mock = new Mock<IMainThreadService>();
        mock.Setup(m => m.InvokeOnMainThreadAsync(It.IsAny<Action>()))
            .Returns<Action>(action =>
            {
                action();
                return Task.CompletedTask;
            });
        return mock;
    }
}

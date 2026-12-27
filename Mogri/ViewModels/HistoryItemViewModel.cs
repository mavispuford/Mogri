using CommunityToolkit.Mvvm.ComponentModel;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;

namespace Mogri.ViewModels;

public partial class HistoryItemViewModel : BaseViewModel, IHistoryItemViewModel
{
    [ObservableProperty]
    public partial string FileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial string ThumbnailFileName { get; set; } = string.Empty;

    [ObservableProperty]
    public partial ImageSource ThumbnailImageSource { get; set; } = null!;

    [ObservableProperty]
    public partial PromptSettings? Settings { get; set; }

    [ObservableProperty]
    public partial HistoryEntity Entity { get; set; } = null!;

    [ObservableProperty]
    public partial bool IsSelected { get; set; }

    private readonly IMainThreadService _mainThreadService;

    public HistoryItemViewModel(IMainThreadService mainThreadService)
    {
        _mainThreadService = mainThreadService ?? throw new ArgumentNullException(nameof(mainThreadService));
    }

    public void InitWithCachedThumbnail(HistoryEntity entity, string thumbnailFilePath)
    {
        Entity = entity;
        FileName = entity.ImageFileName;
        ThumbnailFileName = thumbnailFilePath;
        ThumbnailImageSource = ImageSource.FromFile(thumbnailFilePath);
    }

    public async Task InitWith(HistoryEntity entity, IFileService fileService, IImageService imageService, CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();

        var fileName = entity.ImageFileName;
        var filenameNoPath = Path.GetFileName(fileName);
        var jpegThumbnailFileName = HistoryThumbnailHelper.GetJpegThumbnailFileName(filenameNoPath);
        var legacyPngThumbnailFileName = HistoryThumbnailHelper.GetLegacyPngThumbnailFileName(filenameNoPath);

        var thumbnailFilePath = await fileService.TryGetExistingInternalFilePathAsync(jpegThumbnailFileName);
        cancellationToken.ThrowIfCancellationRequested();

        if (string.IsNullOrEmpty(thumbnailFilePath) && !string.IsNullOrEmpty(legacyPngThumbnailFileName))
        {
            thumbnailFilePath = await fileService.TryGetExistingInternalFilePathAsync(legacyPngThumbnailFileName);
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (string.IsNullOrEmpty(thumbnailFilePath) && !string.IsNullOrEmpty(jpegThumbnailFileName))
        {
            using var fileStream = await fileService.GetFileStreamFromInternalStorageAsync(filenameNoPath);
            cancellationToken.ThrowIfCancellationRequested();

            if (fileStream != null)
            {
                var thumbnailBytes = imageService.CreateJpegThumbnailBytes(fileStream);
                cancellationToken.ThrowIfCancellationRequested();

                if (thumbnailBytes is { Length: > 0 })
                {
                    thumbnailFilePath = await fileService.WriteFileToInternalStorageAsync(jpegThumbnailFileName, thumbnailBytes);
                }
            }
        }

        cancellationToken.ThrowIfCancellationRequested();

        await _mainThreadService.InvokeOnMainThreadAsync(() =>
        {
            if (cancellationToken.IsCancellationRequested)
            {
                return;
            }

            Entity = entity;
            FileName = fileName;

            if (!string.IsNullOrEmpty(thumbnailFilePath))
            {
                ThumbnailFileName = thumbnailFilePath;
                ThumbnailImageSource = ImageSource.FromFile(thumbnailFilePath);
            }
        });
    }
}

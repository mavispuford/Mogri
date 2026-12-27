using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Interfaces.ViewModels;

public interface IHistoryItemViewModel : IBaseViewModel
{
    string FileName { get; set; }

    string ThumbnailFileName { get; set; }

    ImageSource ThumbnailImageSource { get; set; }

    PromptSettings? Settings { get; set; }

    HistoryEntity Entity { get; set; }

    bool IsSelected { get; set; }

    void InitWithCachedThumbnail(HistoryEntity entity, string thumbnailFilePath);

    Task InitWith(HistoryEntity entity, IFileService fileService, IImageService imageService, CancellationToken cancellationToken = default);
}

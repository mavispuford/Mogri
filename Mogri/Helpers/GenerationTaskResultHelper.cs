using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Resolves per-image seeds and persists generated images with embedded PNG metadata.
/// </summary>
public static class GenerationTaskResultHelper
{
    /// <summary>
    /// Resolves the seed to record for a generated image without falling back to <c>0</c>
    /// when the backend returns fewer seeds than images.
    /// </summary>
    public static long ResolveImageSeed(
        IReadOnlyList<long>? responseSeeds,
        long requestSeed,
        int responseImageIndex,
        int overallImageIndex)
    {
        if (responseSeeds != null && responseImageIndex >= 0 && responseImageIndex < responseSeeds.Count)
        {
            return responseSeeds[responseImageIndex];
        }

        if (responseSeeds != null && responseSeeds.Count > 0)
        {
            var lastSeedIndex = responseSeeds.Count - 1;
            var lastSeed = responseSeeds[lastSeedIndex];
            if (lastSeed < 0)
            {
                return lastSeed;
            }

            var offset = Math.Max(0, responseImageIndex - lastSeedIndex);
            return lastSeed <= long.MaxValue - offset ? lastSeed + offset : lastSeed;
        }

        if (requestSeed < 0)
        {
            return requestSeed;
        }

        var fallbackOffset = Math.Max(0, overallImageIndex);
        return requestSeed <= long.MaxValue - fallbackOffset ? requestSeed + fallbackOffset : requestSeed;
    }

    /// <summary>
    /// Decodes images from a <see cref="GenerationResponse"/>, writes PNG metadata with resolved
    /// seeds and dimensions, saves each file to internal storage, and appends entries to <paramref name="result"/>.
    /// </summary>
    /// <returns>The next 1-based image number to use for subsequent responses.</returns>
    public static async Task<int> SaveGenerationResponseImagesAsync(
        GenerationTaskRequest request,
        ApiResponse response,
        GenerationResponse generationResponse,
        GenerationTaskResult result,
        int startingImageNumber,
        IImageService imageService,
        IFileService fileService,
        IHistoryService? historyService = null)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(generationResponse);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(imageService);
        ArgumentNullException.ThrowIfNull(fileService);

        var imageNumber = startingImageNumber;
        var hasBinaryImages = generationResponse.ImageBytes is { Count: > 0 };
        var hasBase64Images = generationResponse.Images is { Count: > 0 };
        if (!hasBinaryImages && !hasBase64Images)
        {
            return imageNumber;
        }

        var sanitizedPrompt = FileNameHelper.SanitizePrompt(request.SanitizedPrompt);

        if (hasBinaryImages)
        {
            var binaryImages = generationResponse.ImageBytes!;
            for (var responseImageIndex = 0; responseImageIndex < binaryImages.Count; responseImageIndex++)
            {
                await saveImageBytesAsync(
                    request,
                    response,
                    generationResponse.Seeds,
                    result,
                    sanitizedPrompt,
                    binaryImages[responseImageIndex],
                    responseImageIndex,
                    imageNumber,
                    imageService,
                    fileService,
                    historyService);

                imageNumber++;
            }

            return imageNumber;
        }

        var base64Images = generationResponse.Images!;
        for (var responseImageIndex = 0; responseImageIndex < base64Images.Count; responseImageIndex++)
        {
            var imageBytes = Convert.FromBase64String(base64Images[responseImageIndex]);
            await saveImageBytesAsync(
                request,
                response,
                generationResponse.Seeds,
                result,
                sanitizedPrompt,
                imageBytes,
                responseImageIndex,
                imageNumber,
                imageService,
                fileService,
                historyService);

            imageNumber++;
        }

        return imageNumber;
    }

    private static async Task saveImageBytesAsync(
        GenerationTaskRequest request,
        ApiResponse response,
        IReadOnlyList<long>? responseSeeds,
        GenerationTaskResult result,
        string sanitizedPrompt,
        byte[] imageBytes,
        int responseImageIndex,
        int imageNumber,
        IImageService imageService,
        IFileService fileService,
        IHistoryService? historyService)
    {
        var imageSettings = request.Settings.Clone();
        imageSettings.Seed = ResolveImageSeed(
            responseSeeds,
            request.Settings.Seed,
            responseImageIndex,
            imageNumber - 1);

        using var imageStream = new MemoryStream(imageBytes);
        var dimensions = imageService.GetImageDimensionsFromStream(imageStream);
        if (dimensions.HasValue)
        {
            imageSettings.ActualWidth = dimensions.Value.Width;
            imageSettings.ActualHeight = dimensions.Value.Height;
        }

        var fileName = $"{sanitizedPrompt}-{imageSettings.Seed}-{DateTime.Now.Ticks}-{imageNumber}.png";
        using var pngStream = PngMetadataHelper.CreateStreamWithSettings(imageBytes, imageSettings);
        var internalUri = await fileService.WriteFileToInternalStorageAsync(fileName, pngStream);

        var thumbnailFileName = HistoryThumbnailHelper.GetJpegThumbnailFileName(fileName);
        if (!string.IsNullOrEmpty(internalUri) && !string.IsNullOrEmpty(thumbnailFileName))
        {
            try
            {
                using var thumbnailSourceStream = new MemoryStream(imageBytes);
                var thumbnailBytes = imageService.CreateJpegThumbnailBytes(thumbnailSourceStream);
                if (thumbnailBytes is { Length: > 0 })
                {
                    await fileService.WriteFileToInternalStorageAsync(thumbnailFileName, thumbnailBytes);
                }
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"[GenerationTaskResultHelper] Failed to save thumbnail for {fileName}: {ex.Message}");
            }

            if (historyService != null)
            {
                try
                {
                    var (combinedPrompt, combinedNegativePrompt) = imageSettings.GetCombinedPromptAndPromptStyles();
                    await historyService.AddItemAsync(new HistoryEntity
                    {
                        ImageFileName = fileName,
                        ThumbnailFileName = thumbnailFileName,
                        UserPrompt = combinedPrompt ?? string.Empty,
                        NegativePrompt = combinedNegativePrompt ?? string.Empty,
                        CreatedAt = DateTime.Now,
                        IsHidden = false
                    });
                }
                catch (Exception ex)
                {
                    System.Diagnostics.Debug.WriteLine($"[GenerationTaskResultHelper] Failed to record history entry for {fileName}: {ex.Message}");
                }
            }
        }

        result.Images.Add(new GenerationResultImage
        {
            InternalUri = internalUri,
            Settings = imageSettings,
            Response = response,
            ImageNumber = imageNumber
        });
    }
}

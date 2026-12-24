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
        IFileService fileService)
    {
        ArgumentNullException.ThrowIfNull(request);
        ArgumentNullException.ThrowIfNull(response);
        ArgumentNullException.ThrowIfNull(generationResponse);
        ArgumentNullException.ThrowIfNull(result);
        ArgumentNullException.ThrowIfNull(imageService);
        ArgumentNullException.ThrowIfNull(fileService);

        var imageNumber = startingImageNumber;
        if (generationResponse.Images == null || generationResponse.Images.Count == 0)
        {
            return imageNumber;
        }

        var sanitizedPrompt = FileNameHelper.SanitizePrompt(request.SanitizedPrompt);

        for (var responseImageIndex = 0; responseImageIndex < generationResponse.Images.Count; responseImageIndex++)
        {
            var imageBase64 = generationResponse.Images[responseImageIndex];
            var imageBytes = Convert.FromBase64String(imageBase64);
            var imageSettings = request.Settings.Clone();
            imageSettings.Seed = ResolveImageSeed(
                generationResponse.Seeds,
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

            imageBytes = PngMetadataHelper.WriteSettings(imageBytes, imageSettings);

            var fileName = $"{sanitizedPrompt}-{imageSettings.Seed}-{DateTime.Now.Ticks}-{imageNumber}.png";
            var internalUri = await fileService.WriteFileToInternalStorageAsync(fileName, imageBytes);

            result.Images.Add(new GenerationResultImage
            {
                InternalUri = internalUri,
                Settings = imageSettings,
                Response = response,
                ImageNumber = imageNumber
            });

            imageNumber++;
        }

        return imageNumber;
    }
}

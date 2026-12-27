using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;
using System.Diagnostics;

namespace Mogri.Services;

/// <summary>
/// Provides on-device EdgeSAM image segmentation with serialized ONNX Runtime session access.
/// </summary>
public class SegmentationService : ISegmentationService, IDisposable
{
    private readonly IImageService _imageService;
    private readonly SemaphoreSlim _sessionLock = new(1, 1);

    private InferenceSession? _encoderSession;
    private InferenceSession? _decoderSession;
    private float[]? _encoderInputBuffer;
    private bool _legacyModelsCleaned;

    private int _imageWidth;
    private int _imageHeight;
    private int _resizedWidth;
    private int _resizedHeight;
    private float _scaleX;
    private float _scaleY;
    private Tensor<float>? _imageEmbeddings;

    public SKColor MaskColor => SKColors.Red;

    public SegmentationService(IImageService imageService)
    {
        _imageService = imageService ?? throw new ArgumentNullException(nameof(imageService));
    }

    public void Dispose()
    {
        Console.WriteLine("[SegmentationService] Disposing...");
        // Keep semaphore alive and allow reloading so Android Activity recreation in the same process stays functional.
        _sessionLock.Wait();
        try
        {
            disposeSessionsLocked();
            clearEmbeddingsLocked();
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    public void Reset()
    {
    }

    public SKBitmap InvertMask(SKBitmap currentMask)
    {
        return SegmentationMaskHelper.InvertMask(currentMask, MaskColor);
    }

    public void UnloadModel()
    {
        Console.WriteLine("[SegmentationService] Unloading models to free memory...");
        _sessionLock.Wait();
        try
        {
            disposeSessionsLocked();
        }
        finally
        {
            _sessionLock.Release();
        }
    }

    private void disposeSessionsLocked()
    {
        try
        {
            _encoderSession?.Dispose();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SegmentationService] Error disposing encoder session: {ex}");
        }
        finally
        {
            _encoderSession = null;
        }

        try
        {
            _decoderSession?.Dispose();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SegmentationService] Error disposing decoder session: {ex}");
        }
        finally
        {
            _decoderSession = null;
        }

        _encoderInputBuffer = null;
    }

    private void clearEmbeddingsLocked()
    {
        _imageEmbeddings = null;
        _imageWidth = 0;
        _imageHeight = 0;
        _resizedWidth = 0;
        _resizedHeight = 0;
        _scaleX = 0;
        _scaleY = 0;
    }

    private static SessionOptions createSessionOptions()
    {
        var sessionOptions = new SessionOptions();

#if ANDROID
        try
        {
            sessionOptions.AppendExecutionProvider_Nnapi();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SegmentationService] Warning: Failed to append NNAPI provider, falling back to CPU: {ex.Message}");
        }
#elif IOS
        try
        {
            sessionOptions.AppendExecutionProvider_CoreML();
        }
        catch (Exception ex)
        {
            Console.WriteLine($"[SegmentationService] Warning: Failed to append CoreML provider, falling back to CPU: {ex.Message}");
        }
#endif

        return sessionOptions;
    }

    private async Task EnsureEncoderInitializedLockedAsync(CancellationToken cancellationToken)
    {
        if (_encoderSession != null)
        {
            return;
        }

        InferenceSession? encoderSession = null;

        try
        {
            using var sessionOptions = createSessionOptions();

            if (!_legacyModelsCleaned)
            {
                cleanUpLegacyModels();
                _legacyModelsCleaned = true;
            }

            var encoderPath = Path.Combine(FileSystem.CacheDirectory, "edge_sam_3x_encoder.onnx");
            await AtomicFileHelper.EnsureFileExtractedAsync(
                encoderPath,
                () => FileSystem.OpenAppPackageFileAsync("edge_sam_3x_encoder.onnx"),
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            encoderSession = new InferenceSession(encoderPath, sessionOptions);

            _encoderSession = encoderSession;
            encoderSession = null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error initializing SegmentationService encoder: {ex}");
            throw;
        }
        finally
        {
            encoderSession?.Dispose();
        }
    }

    private async Task EnsureDecoderInitializedLockedAsync(CancellationToken cancellationToken)
    {
        if (_decoderSession != null)
        {
            return;
        }

        InferenceSession? decoderSession = null;

        try
        {
            using var sessionOptions = createSessionOptions();

            if (!_legacyModelsCleaned)
            {
                cleanUpLegacyModels();
                _legacyModelsCleaned = true;
            }

            var decoderPath = Path.Combine(FileSystem.CacheDirectory, "edge_sam_3x_decoder.onnx");
            await AtomicFileHelper.EnsureFileExtractedAsync(
                decoderPath,
                () => FileSystem.OpenAppPackageFileAsync("edge_sam_3x_decoder.onnx"),
                cancellationToken).ConfigureAwait(false);
            cancellationToken.ThrowIfCancellationRequested();
            decoderSession = new InferenceSession(decoderPath, sessionOptions);

            _decoderSession = decoderSession;
            decoderSession = null;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Error initializing SegmentationService decoder: {ex}");
            throw;
        }
        finally
        {
            decoderSession?.Dispose();
        }
    }

    private static void cleanUpLegacyModels()
    {
        try
        {
            var legacyEncoder = Path.Combine(FileSystem.CacheDirectory, "mobile_sam.encoder.onnx");
            if (File.Exists(legacyEncoder))
            {
                File.Delete(legacyEncoder);
                Console.WriteLine("[SegmentationService] Cleaned up legacy mobile_sam.encoder.onnx from cache.");
            }

            var legacyDecoder = Path.Combine(FileSystem.CacheDirectory, "mobile_sam.decoder.onnx");
            if (File.Exists(legacyDecoder))
            {
                File.Delete(legacyDecoder);
                Console.WriteLine("[SegmentationService] Cleaned up legacy mobile_sam.decoder.onnx from cache.");
            }
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"[SegmentationService] Could not clean up legacy cached models: {ex.Message}");
        }
    }

    public Task<bool> SetImage(SKBitmap bitmap, CancellationToken token)
    {
        if (bitmap == null)
        {
            return Task.FromResult(false);
        }

        return Task.Run(async () =>
        {
            var lockAcquired = false;
            try
            {
                await _sessionLock.WaitAsync(token).ConfigureAwait(false);
                lockAcquired = true;

                await EnsureEncoderInitializedLockedAsync(token).ConfigureAwait(false);

                Console.WriteLine("** SegmentationService.SetImage() STARTED **");

                token.ThrowIfCancellationRequested();

                Console.WriteLine($"Original image size: {bitmap.Width}x{bitmap.Height} pixels");

                // Keep derived values local until the request survives the final cancellation check.
                var (processedBitmap, scaleX, scaleY) = PreprocessImage(bitmap);
                using var ownedProcessedBitmap = !ReferenceEquals(processedBitmap, bitmap)
                    ? processedBitmap
                    : null;

                token.ThrowIfCancellationRequested();

                Console.WriteLine($"Resized image size: {processedBitmap.Width}x{processedBitmap.Height} pixels");

                var imageDataTensor = ImageToDenseTensor(processedBitmap);

                token.ThrowIfCancellationRequested();

                var encoderInputs = new NamedOnnxValue[] { NamedOnnxValue.CreateFromTensor("image", imageDataTensor) };

                if (_encoderSession == null)
                {
                    Console.WriteLine("Encoder session is null.");
                    return false;
                }

                token.ThrowIfCancellationRequested();

                var stopwatch = Stopwatch.StartNew();

                using (var encoderResult = _encoderSession.Run(encoderInputs))
                {
                    stopwatch.Stop();
                    Console.WriteLine($"Encoder: {stopwatch.Elapsed.TotalMilliseconds}ms");

                    // Run is synchronous, so this is the first point where a canceled older request can bail out
                    // without overwriting embeddings for a newer image.
                    token.ThrowIfCancellationRequested();

                    // Copy embeddings into managed memory before encoderResult disposes the native OrtValue buffer.
                    var tensor = encoderResult.First().AsTensor<float>();
                    var embeddingsData = tensor is DenseTensor<float> denseTensor
                        ? denseTensor.Buffer.ToArray()
                        : tensor.ToArray();
                    _imageEmbeddings = new DenseTensor<float>(embeddingsData, tensor.Dimensions.ToArray());
                    _imageWidth = bitmap.Width;
                    _imageHeight = bitmap.Height;
                    _resizedWidth = processedBitmap.Width;
                    _resizedHeight = processedBitmap.Height;
                    _scaleX = scaleX;
                    _scaleY = scaleY;
                }

                return true;
            }
            catch (OperationCanceledException)
            {
                return false;
            }
            catch (Exception) when (token.IsCancellationRequested)
            {
                return false;
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SegmentationService] SetImage failed: {ex}");
                if (lockAcquired)
                {
                    clearEmbeddingsLocked();
                }

                return false;
            }
            finally
            {
                if (lockAcquired)
                {
                    _sessionLock.Release();
                }

                Console.WriteLine("** SegmentationService.SetImage() FINISHED **");
            }
        }, CancellationToken.None);
    }

    public Task<SKBitmap?> DoSegmentation(SKPoint[] points, bool reset = false)
    {
        if (points == null || points.Length == 0)
        {
            return Task.FromResult<SKBitmap?>(null);
        }

        return Task.Run<SKBitmap?>(async () =>
        {
            await _sessionLock.WaitAsync().ConfigureAwait(false);
            try
            {
                if (_imageEmbeddings == null ||
                    _imageWidth == 0 ||
                    _imageHeight == 0)
                {
                    return null;
                }

                await EnsureDecoderInitializedLockedAsync(CancellationToken.None).ConfigureAwait(false);

                if (_decoderSession == null)
                {
                    return null;
                }

                var pointCoordsScaled = new List<float>();
                var labels = new List<float>();

                for (int i = 0; i < points.Length; i++)
                {
                    var point = points[i];
                    pointCoordsScaled.Add(point.X * _scaleX);
                    pointCoordsScaled.Add(point.Y * _scaleY);

                    if (points.Length == 2)
                    {
                        // 2 points represents a gesture bounding box [topLeft, bottomRight]
                        // 2.0 = box top-left, 3.0 = box bottom-right
                        labels.Add(i + 2);
                    }
                    else
                    {
                        // Single tap or discrete point click(s)
                        // 1.0 = positive/foreground click
                        labels.Add(1.0f);
                    }
                }

                var pointCoords = new DenseTensor<float>(pointCoordsScaled.ToArray(), new int[] { 1, points.Length, 2 });
                var pointLabels = new DenseTensor<float>(labels.ToArray(), new int[] { 1, points.Length });

                var decoderInputs = new NamedOnnxValue[]
                {
                    NamedOnnxValue.CreateFromTensor("image_embeddings", _imageEmbeddings),
                    NamedOnnxValue.CreateFromTensor("point_coords", pointCoords),
                    NamedOnnxValue.CreateFromTensor("point_labels", pointLabels)
                };

                var stopwatch = Stopwatch.StartNew();

                using (var results = _decoderSession.Run(decoderInputs))
                {
                    stopwatch.Stop();
                    Console.WriteLine($"Decoder: {stopwatch.Elapsed.TotalMilliseconds}ms");

                    var scoresTensor = results.First(r => r.Name == "scores").AsTensor<float>();
                    var maskTensor = results.First(r => r.Name == "masks").AsTensor<float>();

                    int bestIndex = 0;
                    float bestScore = float.NegativeInfinity;
                    int numMasks = scoresTensor.Dimensions[1];
                    for (int i = 0; i < numMasks; i++)
                    {
                        float score = scoresTensor[0, i];
                        if (score > bestScore)
                        {
                            bestScore = score;
                            bestIndex = i;
                        }
                    }

                    return GetImageFromMaskTensor(maskTensor, bestIndex);
                }
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"[SegmentationService] DoSegmentation failed: {ex}");
                return null;
            }
            finally
            {
                _sessionLock.Release();
            }
        });
    }

    private (SKBitmap ProcessedBitmap, float ScaleX, float ScaleY) PreprocessImage(SKBitmap bitmap)
    {
        int targetWidth = 1024;
        int targetHeight = 1024;
        var resized = _imageService.GetResizedSKBitmap(bitmap, targetWidth, targetHeight, false, true, false);

        if (resized == null)
        {
            throw new Exception("Failed to resize image");
        }

        var scaleX = resized.Width / (float)bitmap.Width;
        var scaleY = resized.Height / (float)bitmap.Height;
        var ownsResized = !ReferenceEquals(resized, bitmap);

        try
        {
            var converted = ConvertColorFormat(resized);
            if (ownsResized && !ReferenceEquals(converted, resized))
            {
                resized.Dispose();
            }

            return (converted, scaleX, scaleY);
        }
        catch
        {
            if (ownsResized)
            {
                resized.Dispose();
            }

            throw;
        }
    }

    private SKBitmap ConvertColorFormat(SKBitmap image)
    {
        const SKColorType targetColorType = SKColorType.Rgba8888;

        if (image.ColorType == targetColorType)
        {
            return image;
        }

        var convertedImage = new SKBitmap(image.Width, image.Height, targetColorType, image.AlphaType);

        if (!image.CopyTo(convertedImage, targetColorType))
        {
            convertedImage.Dispose();
            throw new InvalidOperationException($"Failed to convert bitmap color format from {image.ColorType} to {targetColorType}.");
        }

        return convertedImage;
    }

    private unsafe DenseTensor<float> ImageToDenseTensor(SKBitmap image)
    {
        var stopwatch = Stopwatch.StartNew();

        const int targetSize = 1024;
        const int channelSize = targetSize * targetSize;
        int width = image.Width;
        int height = image.Height;

        // ImageNet normalization constants expected by EdgeSAM
        const float meanR = 123.675f;
        const float meanG = 116.28f;
        const float meanB = 103.53f;
        const float stdR = 58.395f;
        const float stdG = 57.12f;
        const float stdB = 57.375f;

        // Reuse a single 1x3x1024x1024 buffer under _sessionLock and clear padding so stale pixels never bleed across aspect ratios.
        var chwArray = _encoderInputBuffer ??= new float[3 * channelSize];
        Array.Clear(chwArray);

        byte* pixels = (byte*)image.GetPixels().ToPointer();
        int pixelStride = image.RowBytes;

        for (int y = 0; y < height; y++)
        {
            byte* rowPtr = pixels + y * pixelStride;
            int rowOffset = y * targetSize;

            for (int x = 0; x < width; x++)
            {
                int pixelOffset = rowOffset + x;
                byte pixelR = rowPtr[x * 4];
                byte pixelG = rowPtr[x * 4 + 1];
                byte pixelB = rowPtr[x * 4 + 2];

                chwArray[0 * channelSize + pixelOffset] = (pixelR - meanR) / stdR;
                chwArray[1 * channelSize + pixelOffset] = (pixelG - meanG) / stdG;
                chwArray[2 * channelSize + pixelOffset] = (pixelB - meanB) / stdB;
            }
        }

        var imageDataTensor = new DenseTensor<float>(chwArray, new int[] { 1, 3, targetSize, targetSize });

        stopwatch.Stop();
        Console.WriteLine($"ImageToDenseTensor: {stopwatch.Elapsed.TotalMilliseconds}ms");

        return imageDataTensor;
    }

    private unsafe SKBitmap GetImageFromMaskTensor(Tensor<float> tensor, int maskIndex)
    {
        var stopwatch = Stopwatch.StartNew();

        const int lowResSize = 256;
        var maskSpan = tensor is DenseTensor<float> denseMask
            ? denseMask.Buffer.Span
            : tensor.ToArray().AsSpan();
        int maskOffset = maskIndex * lowResSize * lowResSize;

        // Create 256x256 Alpha8 bitmap containing the sigmoid probability map
        using var lowResBitmap = new SKBitmap(lowResSize, lowResSize, SKColorType.Alpha8, SKAlphaType.Premul);
        byte* lowResPixels = (byte*)lowResBitmap.GetPixels().ToPointer();
        int lowResRowBytes = lowResBitmap.RowBytes;

        for (int y = 0; y < lowResSize; y++)
        {
            byte* lowResRow = lowResPixels + y * lowResRowBytes;
            int rowOffset = maskOffset + y * lowResSize;

            for (int x = 0; x < lowResSize; x++)
            {
                float logit = maskSpan[rowOffset + x];
                float prob = 1.0f / (1.0f + MathF.Exp(-logit));
                lowResRow[x] = (byte)(prob * 255.0f);
            }
        }

        // Upscale the valid (unpadded) region of the low-res mask back to original image dimensions
        using var upscaledAlpha = new SKBitmap(_imageWidth, _imageHeight, SKColorType.Alpha8, SKAlphaType.Premul);
        using (var canvas = new SKCanvas(upscaledAlpha))
        {
            canvas.Clear(SKColors.Transparent);
            var srcRect = new SKRect(0, 0, (float)_resizedWidth / 4.0f, (float)_resizedHeight / 4.0f);
            var dstRect = new SKRect(0, 0, _imageWidth, _imageHeight);
            canvas.DrawBitmap(lowResBitmap, srcRect, dstRect, new SKSamplingOptions(SKFilterMode.Linear, SKMipmapMode.None));
        }

        var result = new SKBitmap(_imageWidth, _imageHeight, SKColorType.Rgba8888, SKAlphaType.Premul);
        var maskColor = MaskColor;

        using (var pixmap = result.PeekPixels())
        {
            byte* dstPixels = (byte*)pixmap.GetPixels().ToPointer();
            int dstStride = pixmap.Info.RowBytes;
            byte* alphaPixels = (byte*)upscaledAlpha.GetPixels().ToPointer();
            int alphaStride = upscaledAlpha.RowBytes;

            for (var y = 0; y < _imageHeight; y++)
            {
                byte* alphaRow = alphaPixels + y * alphaStride;
                byte* dstRow = dstPixels + y * dstStride;

                for (var x = 0; x < _imageWidth; x++)
                {
                    int pixelOffset = x * 4;
                    if (alphaRow[x] >= 128)
                    {
                        dstRow[pixelOffset] = maskColor.Red;
                        dstRow[pixelOffset + 1] = maskColor.Green;
                        dstRow[pixelOffset + 2] = maskColor.Blue;
                        dstRow[pixelOffset + 3] = maskColor.Alpha;
                    }
                    else
                    {
                        dstRow[pixelOffset] = 0;
                        dstRow[pixelOffset + 1] = 0;
                        dstRow[pixelOffset + 2] = 0;
                        dstRow[pixelOffset + 3] = 0;
                    }
                }
            }
        }

        stopwatch.Stop();
        Console.WriteLine($"GetImageFromMaskTensor: {stopwatch.Elapsed.TotalMilliseconds}ms");

        return result;
    }

}
using Microsoft.ML.OnnxRuntime;
using Microsoft.ML.OnnxRuntime.Tensors;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using SkiaSharp;

namespace Mogri.Services
{
    /// <summary>
    /// Performs on-device AOT-GAN inpainting/patching with serialized ONNX Runtime session access.
    /// </summary>
    public class AotGanPatchService : IPatchService, IDisposable
    {
        private const int ModelInputSize = 512;

        private readonly SemaphoreSlim _sessionLock = new(1, 1);

        private InferenceSession? _session;
        private bool _disposed;

        public AotGanPatchService()
        {
        }

        private async Task EnsureInitializedLockedAsync()
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (_session != null)
            {
                return;
            }

            Console.WriteLine("[AotGanPatchService] EnsureInitializedLockedAsync started.");

            try
            {
                var cacheDir = FileSystem.CacheDirectory;
                var modelPath = Path.Combine(cacheDir, "aot_gan.onnx");
                // The .onnx file internally references external data as "model.data",
                // so the cached copy must use that exact filename.
                var dataPath = Path.Combine(cacheDir, "model.data");

                await AtomicFileHelper.EnsureFileExtractedAsync(
                    dataPath,
                    () => FileSystem.OpenAppPackageFileAsync("aot_model.data")).ConfigureAwait(false);

                await AtomicFileHelper.EnsureFileExtractedAsync(
                    modelPath,
                    () => FileSystem.OpenAppPackageFileAsync("aot_gan.onnx")).ConfigureAwait(false);

                using var options = new SessionOptions();

                if (DeviceInfo.Current.DeviceType == DeviceType.Virtual)
                {
                    Console.WriteLine("[AotGanPatchService] Emulator detected: Using CPU settings");
                    // CRITICAL: Strict memory conservation for mobile devices
                    options.EnableCpuMemArena = false;
                    options.ExecutionMode = ExecutionMode.ORT_SEQUENTIAL;
                    options.InterOpNumThreads = 2;
                    options.IntraOpNumThreads = 2;
                    options.GraphOptimizationLevel = GraphOptimizationLevel.ORT_ENABLE_BASIC;

                    options.LogSeverityLevel = OrtLoggingLevel.ORT_LOGGING_LEVEL_VERBOSE;
                }
                else
                {
#if ANDROID
                    Console.WriteLine("[AotGanPatchService] Physical Android device detected: Using NNAPI");
                    try
                    {
                        options.AppendExecutionProvider_Nnapi();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[AotGanPatchService] Warning: Failed to append NNAPI provider, falling back to CPU: {ex.Message}");
                    }
#elif IOS
                    Console.WriteLine("[AotGanPatchService] Physical iOS device detected: Using CoreML");
                    try
                    {
                        options.AppendExecutionProvider_CoreML();
                    }
                    catch (Exception ex)
                    {
                        Console.WriteLine($"[AotGanPatchService] Warning: Failed to append CoreML provider, falling back to CPU: {ex.Message}");
                    }
#endif
                }

                _session = new InferenceSession(modelPath, options);
                Console.WriteLine("[AotGanPatchService] InferenceSession created successfully.");

                foreach (var input in _session.InputMetadata)
                {
                    Console.WriteLine($"[AotGanPatchService] Input: {input.Key}, Type: {input.Value.ElementType}, dimensions: {string.Join(",", input.Value.Dimensions)}");
                }
                foreach (var output in _session.OutputMetadata)
                {
                    Console.WriteLine($"[AotGanPatchService] Output: {output.Key}, Type: {output.Value.ElementType}, dimensions: {string.Join(",", output.Value.Dimensions)}");
                }
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AotGanPatchService] Failed to load AOT-GAN model: {ex.Message}");
                Console.WriteLine(ex.StackTrace);
                throw;
            }
        }

        public void Dispose()
        {
            Console.WriteLine("[AotGanPatchService] Disposing...");
            _sessionLock.Wait();
            try
            {
                if (_disposed)
                {
                    return;
                }

                _disposed = true;
                disposeSessionLocked();
            }
            finally
            {
                _sessionLock.Release();
            }
        }

        public void UnloadModel()
        {
            Console.WriteLine("[AotGanPatchService] Unloading model...");
            _sessionLock.Wait();
            try
            {
                disposeSessionLocked();
            }
            finally
            {
                _sessionLock.Release();
            }
        }

        private void disposeSessionLocked()
        {
            try
            {
                _session?.Dispose();
            }
            catch (Exception ex)
            {
                Console.WriteLine($"[AotGanPatchService] Error disposing session: {ex}");
            }
            finally
            {
                _session = null;
            }
        }

        public Task<SKBitmap> PatchImageAsync(SKBitmap image, SKBitmap mask)
        {
            ArgumentNullException.ThrowIfNull(image);
            ArgumentNullException.ThrowIfNull(mask);

            Console.WriteLine("[AotGanPatchService] PatchImageAsync started");

            return Task.Run(async () =>
            {
                await _sessionLock.WaitAsync().ConfigureAwait(false);
                try
                {
                    ObjectDisposedException.ThrowIf(_disposed, this);

                    // 1. Get Bounding Box since 4K resizing is destructive
                    Console.WriteLine("[AotGanPatchService] Calculating ROI...");
                    var bbox = GetBoundingBox(mask);
                    if (bbox.IsEmpty)
                    {
                        Console.WriteLine("[AotGanPatchService] Empty mask, returning original image.");
                        return image.Copy();
                    }

                    await EnsureInitializedLockedAsync().ConfigureAwait(false);
                    if (_session == null)
                    {
                        Console.WriteLine("[AotGanPatchService] Failed to initialize session");
                        throw new InvalidOperationException("Model not loaded");
                    }

                    // 2. Expand to Square Crop
                    var cropRect = GetExpandedCropRect(bbox, image.Width, image.Height);
                    Console.WriteLine($"[AotGanPatchService] ROI: {bbox}, Crop: {cropRect}");

                    // 3. Crop Image and Mask
                    using var croppedImage = new SKBitmap(cropRect.Width, cropRect.Height);
                    using var croppedMask = new SKBitmap(cropRect.Width, cropRect.Height);

                    using (var c = new SKCanvas(croppedImage))
                    {
                        c.Clear(SKColors.Black);
                        c.DrawBitmap(image, -cropRect.Left, -cropRect.Top, SKSamplingOptions.Default, null);
                    }
                    using (var c = new SKCanvas(croppedMask))
                    {
                        c.Clear(SKColors.Transparent);
                        c.DrawBitmap(mask, -cropRect.Left, -cropRect.Top, SKSamplingOptions.Default, null);
                    }

                    // Ensure mask is truly transparent where black/empty, to support DstIn blending.
                    EnsureMaskTransparency(croppedMask);

                    // 4. Resize to 512x512 for Model
                    using var resizedImage = croppedImage.Resize(new SKImageInfo(ModelInputSize, ModelInputSize, SKColorType.Rgba8888), SKSamplingOptions.Default);
                    // Use Nearest Neighbor for mask to preserve hard edges and avoid gray halos
                    using var resizedMask = croppedMask.Resize(new SKImageInfo(ModelInputSize, ModelInputSize, SKColorType.Rgba8888), new SKSamplingOptions(SKFilterMode.Nearest, SKMipmapMode.None));

                    if (resizedImage == null || resizedMask == null)
                    {
                        throw new InvalidOperationException("Failed to resize crop to 512x512");
                    }

                    // 5. Run Inference
                    using var output512 = RunAotGanModel(resizedImage, resizedMask);

                    // 6. Resize output back to Crop Size
                    using var outputCroppedSize = output512.Resize(new SKImageInfo(cropRect.Width, cropRect.Height), SKSamplingOptions.Default);
                    if (outputCroppedSize == null)
                    {
                        throw new InvalidOperationException("Failed to resize patched output back to crop size");
                    }

                    // 7. Composite back onto full image
                    Console.WriteLine("[AotGanPatchService] Compositing patch back to original...");
                    var result = image.Copy();

                    using (var canvas = new SKCanvas(result))
                    using (var paint = new SKPaint())
                    {
                        canvas.SaveLayer(new SKRect(cropRect.Left, cropRect.Top, cropRect.Right, cropRect.Bottom), null);
                        canvas.DrawBitmap(outputCroppedSize, cropRect.Left, cropRect.Top, SKSamplingOptions.Default, null);

                        paint.BlendMode = SKBlendMode.DstIn;
                        canvas.DrawBitmap(croppedMask, cropRect.Left, cropRect.Top, SKSamplingOptions.Default, paint);
                        canvas.Restore();
                    }

                    Console.WriteLine("[AotGanPatchService] PatchImageAsync completed successfully");
                    return result;
                }
                catch (Exception ex)
                {
                    Console.WriteLine($"[AotGanPatchService] ERROR in PatchImageAsync: {ex.Message}");
                    Console.WriteLine(ex.StackTrace);
                    throw;
                }
                finally
                {
                    _sessionLock.Release();
                }
            });
        }

        private unsafe SKBitmap RunAotGanModel(SKBitmap resizedImage, SKBitmap resizedMask)
        {
            if (resizedImage.Width != ModelInputSize || resizedImage.Height != ModelInputSize)
                throw new ArgumentException($"RunAotGanModel expects {ModelInputSize}x{ModelInputSize} image");

            Console.WriteLine("[AotGanPatchService] Preparing tensors for AOT-GAN...");

            var inputPixelCount = ModelInputSize * ModelInputSize;
            var imageArray = new float[1 * 3 * inputPixelCount];
            var maskArray = new float[1 * 1 * inputPixelCount];

            // Note: AOT-GAN expects BGR layout: Channel 0 = Blue, Channel 1 = Green, Channel 2 = Red.
            int bOffset = 0;
            int gOffset = inputPixelCount;
            int rOffset = inputPixelCount * 2;

            byte* imgPtr = (byte*)resizedImage.GetPixels().ToPointer();
            byte* maskPtr = (byte*)resizedMask.GetPixels().ToPointer();
            int imgRowBytes = resizedImage.RowBytes;
            int maskRowBytes = resizedMask.RowBytes;

            for (int y = 0; y < ModelInputSize; y++)
            {
                byte* imgRow = imgPtr + y * imgRowBytes;
                byte* maskRow = maskPtr + y * maskRowBytes;
                int rowPixelOffset = y * ModelInputSize;

                for (int x = 0; x < ModelInputSize; x++)
                {
                    int pixelIndex = rowPixelOffset + x;
                    int ptrOffset = x * 4;

                    // CreatePatchMask uses an opaque black background and opaque white strokes/masks.
                    byte mr = maskRow[ptrOffset];
                    byte mg = maskRow[ptrOffset + 1];
                    byte mb = maskRow[ptrOffset + 2];
                    byte ma = maskRow[ptrOffset + 3];

                    bool isMask = ma > 0 && (mr > 10 || mg > 10 || mb > 10);
                    var maskVal = isMask ? 1.0f : 0.0f;
                    maskArray[pixelIndex] = maskVal;

                    byte r = imgRow[ptrOffset];
                    byte g = imgRow[ptrOffset + 1];
                    byte b = imgRow[ptrOffset + 2];

                    if (maskVal > 0.5f)
                    {
                        imageArray[rOffset + pixelIndex] = 1.0f;
                        imageArray[gOffset + pixelIndex] = 1.0f;
                        imageArray[bOffset + pixelIndex] = 1.0f;
                    }
                    else
                    {
                        imageArray[rOffset + pixelIndex] = r / 255.0f;
                        imageArray[gOffset + pixelIndex] = g / 255.0f;
                        imageArray[bOffset + pixelIndex] = b / 255.0f;
                    }
                }
            }

            var imageTensor = new DenseTensor<float>(imageArray, new[] { 1, 3, ModelInputSize, ModelInputSize });
            var maskTensor = new DenseTensor<float>(maskArray, new[] { 1, 1, ModelInputSize, ModelInputSize });

            var inputs = new List<NamedOnnxValue>
            {
                NamedOnnxValue.CreateFromTensor("image", imageTensor),
                NamedOnnxValue.CreateFromTensor("mask", maskTensor)
            };

            Console.WriteLine("[AotGanPatchService] Running inference...");

            if (_session == null)
            {
                throw new InvalidOperationException("Inference session not initialized");
            }

            using var results = _session.Run(inputs);
            var outputTensor = results.First().AsTensor<float>();
            var outputSpan = outputTensor is DenseTensor<float> denseOutput
                ? denseOutput.Buffer.Span
                : outputTensor.ToArray().AsSpan();

            return AotGanPostProcessHelper.CreateOutputBitmap(outputSpan, ModelInputSize, ModelInputSize);
        }

        private unsafe SKRectI GetBoundingBox(SKBitmap mask)
        {
            int minX = mask.Width;
            int minY = mask.Height;
            int maxX = 0;
            int maxY = 0;
            bool found = false;

            int width = mask.Width;
            int height = mask.Height;
            byte* ptr = (byte*)mask.GetPixels().ToPointer();
            int rowBytes = mask.RowBytes;

            if (mask.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
            {
                for (int y = 0; y < height; y++)
                {
                    byte* row = ptr + y * rowBytes;
                    for (int x = 0; x < width; x++)
                    {
                        byte b0 = row[x * 4];
                        byte b1 = row[x * 4 + 1];
                        byte b2 = row[x * 4 + 2];
                        byte b3 = row[x * 4 + 3];

                        if (b3 > 0 && (b0 > 10 || b1 > 10 || b2 > 10))
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                            found = true;
                        }
                    }
                }
            }
            else
            {
                for (int y = 0; y < mask.Height; y++)
                {
                    for (int x = 0; x < mask.Width; x++)
                    {
                        var color = mask.GetPixel(x, y);
                        // Exclude opaque black background produced by CreatePatchMask.
                        if (color.Alpha > 0 && (color.Red > 10 || color.Green > 10 || color.Blue > 10))
                        {
                            if (x < minX) minX = x;
                            if (x > maxX) maxX = x;
                            if (y < minY) minY = y;
                            if (y > maxY) maxY = y;
                            found = true;
                        }
                    }
                }
            }

            if (!found) return SKRectI.Empty;
            return new SKRectI(minX, minY, maxX + 1, maxY + 1);
        }

        private SKRectI GetExpandedCropRect(SKRectI bbox, int imageWidth, int imageHeight)
        {
            int requiredSize = Math.Max(bbox.Width, bbox.Height);
            int targetSize = requiredSize * 2;
            int maxSize = Math.Max(imageWidth, imageHeight);

            int size = targetSize;
            if (size > maxSize) size = maxSize;
            if (size < requiredSize) size = requiredSize;

            int cx = bbox.MidX;
            int cy = bbox.MidY;

            int half = size / 2;
            int left = cx - half;
            int top = cy - half;

            if (size <= imageWidth)
            {
                if (left < 0) left = 0;
                if (left + size > imageWidth) left = imageWidth - size;
            }

            if (size <= imageHeight)
            {
                if (top < 0) top = 0;
                if (top + size > imageHeight) top = imageHeight - size;
            }

            var rect = new SKRectI(left, top, left + size, top + size);
            rect.Intersect(new SKRectI(0, 0, imageWidth, imageHeight));
            return rect;
        }

        private unsafe void EnsureMaskTransparency(SKBitmap mask)
        {
            // Force opaque black background pixels from CreatePatchMask to transparent for DstIn blending.
            if (mask.ColorType is SKColorType.Rgba8888 or SKColorType.Bgra8888)
            {
                byte* ptr = (byte*)mask.GetPixels().ToPointer();
                int width = mask.Width;
                int height = mask.Height;
                int rowBytes = mask.RowBytes;

                for (int y = 0; y < height; y++)
                {
                    byte* row = ptr + y * rowBytes;
                    for (int x = 0; x < width; x++)
                    {
                        int offset = x * 4;
                        byte b0 = row[offset];
                        byte b1 = row[offset + 1];
                        byte b2 = row[offset + 2];
                        byte b3 = row[offset + 3];

                        if (b3 > 0 && b0 < 10 && b1 < 10 && b2 < 10)
                        {
                            *(int*)(row + offset) = 0;
                        }
                    }
                }
            }
            else
            {
                var pixels = mask.Pixels;
                bool modified = false;

                for (int i = 0; i < pixels.Length; i++)
                {
                    if (pixels[i].Alpha > 0 && pixels[i].Red < 10 && pixels[i].Green < 10 && pixels[i].Blue < 10)
                    {
                        pixels[i] = SKColors.Transparent;
                        modified = true;
                    }
                }

                if (modified)
                {
                    mask.Pixels = pixels;
                }
            }
        }

    }
}
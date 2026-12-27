using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;
using Mogri.Enums;
using Mogri.Clients.SdForgeNeo;
using Mogri.Clients.SdForgeNeo.Models;
using Mogri.Clients.SdForgeNeo.Sdapi.V1.Options;
using Mogri.ViewModels;
using Mogri.Helpers;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Abstractions.Serialization;
using System.Globalization;

namespace Mogri.Services
{
    /// <summary>
    /// Implementation of IImageGenerationBackend for the "SD Forge Neo" (Automatic1111 fork) API.
    /// Handles communication with the /sdapi/v1 endpoints.
    /// </summary>
    public class SdForgeNeoService : IImageGenerationBackend, IDisposable
    {
        public string Name => Constants.BackendNames.SdForgeNeo;
        public BackendCapabilities Capabilities => BackendCapabilities.Full;
        
        private readonly IHttpClientFactory _httpClientFactory;
        private readonly IServiceProvider _serviceProvider;
        private readonly IBackendConnectionSettingsService _connectionSettingsService;
        private readonly SemaphoreSlim _initializeLock = new(1, 1);
        private SdForgeNeoClient? _client;
        private SdForgeNeoClient? _progressClient;
        private HttpClient? _httpClient;
        private HttpClientRequestAdapter? _requestAdapter;
        private HttpClient? _progressHttpClient;
        private HttpClientRequestAdapter? _progressRequestAdapter;
        private string? _baseUrl;
        private Uri? _baseUri;
        private string? _authHeaderName;
        private string? _authHeaderValue;
        private CancellationTokenSource? _mainRequestCancellationSource;
        private Task? _initializeTask;
        private int _disposed;

        private List<SamplerItem>? _samplers;
        private List<SchedulerItem>? _schedulers;
        private List<SDModelItem>? _models;
        private List<LoraItem>? _loras;
        private List<UpscalerItem>? _upscalers;
        private List<string>? _moduleVaes;
        private List<string>? _textEncoders;
        private Options? _options;

        public bool Initialized { get; private set; }

        public SdForgeNeoService(
            IHttpClientFactory httpClientFactory,
            IServiceProvider serviceProvider,
            IBackendConnectionSettingsService connectionSettingsService)
        {
            _httpClientFactory = httpClientFactory;
            _serviceProvider = serviceProvider;
            _connectionSettingsService = connectionSettingsService ?? throw new ArgumentNullException(nameof(connectionSettingsService));
        }

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

            Task initTask;
            await _initializeLock.WaitAsync(cancellationToken);
            try
            {
                if (_initializeTask == null || _initializeTask.IsCompleted)
                {
                    _initializeTask = initializeCoreAsync();
                }

                initTask = _initializeTask;
            }
            finally
            {
                _initializeLock.Release();
            }

            await initTask.WaitAsync(cancellationToken);
        }

        private async Task initializeCoreAsync()
        {
            Initialized = false;
            _client = null;
            _progressClient = null;
            _baseUrl = null;
            _baseUri = null;
            _authHeaderName = null;
            _authHeaderValue = null;
            disposeClients();

            var connectionSettings = await _connectionSettingsService.GetSettingsAsync(Name);
            var rawServerUrl = (connectionSettings.ServerUrl ?? string.Empty).Trim();

            if (string.IsNullOrEmpty(rawServerUrl))
            {
                return;
            }

            if (!BackendConnectionHelper.TryValidateServerUrl(rawServerUrl, out var baseUri, out var urlError))
            {
                throw new InvalidOperationException(urlError);
            }

            if (!BackendConnectionHelper.TryValidateCustomAuthHeader(connectionSettings.AuthHeaderName, connectionSettings.AuthHeaderValue, out var authError))
            {
                throw new InvalidOperationException(authError);
            }

            _baseUri = baseUri!;
            _baseUrl = _baseUri.AbsoluteUri.TrimEnd('/');
            _authHeaderName = (connectionSettings.AuthHeaderName ?? string.Empty).Trim();
            _authHeaderValue = (connectionSettings.AuthHeaderValue ?? string.Empty).Trim();

            // Initialize client
            var httpClient = createConfiguredHttpClient(_baseUri, Timeout.InfiniteTimeSpan);
            _httpClient = httpClient;

            // Kiota setup
            var authProvider = new AnonymousAuthenticationProvider();
            var adapter = new HttpClientRequestAdapter(authProvider, httpClient: httpClient);
            adapter.BaseUrl = _baseUrl;
            _requestAdapter = adapter;
            _client = new SdForgeNeoClient(adapter);

            // Initialize progress client
            var progressHttpClient = createConfiguredHttpClient(_baseUri, Timeout.InfiniteTimeSpan);
            _progressHttpClient = progressHttpClient;

            var progressAdapter = new HttpClientRequestAdapter(authProvider, httpClient: progressHttpClient);
            progressAdapter.BaseUrl = _baseUrl;
            _progressRequestAdapter = progressAdapter;
            _progressClient = new SdForgeNeoClient(progressAdapter);

            await RefreshResourcesAsync();

            Initialized = true;
        }

        public async Task<BackendConnectionTestResult> TestConnectionAsync(
            BackendConnectionSettings settings,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(settings);

            if (!BackendConnectionHelper.TryValidateServerUrl(settings.ServerUrl, out var baseUri, out var urlError) || baseUri == null)
            {
                return BackendConnectionTestResult.Failure(urlError ?? "Invalid server URL.");
            }

            if (!BackendConnectionHelper.TryValidateCustomAuthHeader(settings.AuthHeaderName, settings.AuthHeaderValue, out var authError))
            {
                return BackendConnectionTestResult.Failure(authError ?? "Invalid auth header settings.");
            }

            using var client = _httpClientFactory.CreateClient(BackendConnectionHelper.ConnectionTestHttpClientName);
            BackendConnectionHelper.ApplyCustomAuthHeader(client, settings.AuthHeaderName, settings.AuthHeaderValue);

            return await BackendConnectionHelper.ProbeConnectionAsync(
                client,
                baseUri,
                "sdapi/v1/options",
                fallbackOn404RelativePath: null,
                Name,
                isComfyCloud: false,
                TimeSpan.FromSeconds(5),
                cancellationToken);
        }

        public async Task<bool> CheckServerAsync(CancellationToken cancellationToken = default)
        {
            if (_client == null)
            {
                await InitializeAsync(cancellationToken);
                if (_client == null) return false;
            }

            try
            {
                using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
                cts.CancelAfter(TimeSpan.FromSeconds(5));
                
                await _client.Sdapi.V1.OptionsPath.GetAsync(cancellationToken: cts.Token);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        public async IAsyncEnumerable<ApiResponse> SubmitImageRequestAsync(PromptSettings settings, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            if (settings is null)
            {
                yield break;
            }

            if (string.IsNullOrEmpty(settings.InitImage))
            {
                // No image - Just do txt2img
                await foreach (ApiResponse apiResponse in sendTextToImageRequest(settings, cancellationToken))
                {
                    yield return apiResponse;
                }
            }
            else
            {
                // Image included - Do img2img
                await foreach (ApiResponse apiResponse in sendImageToImageRequest(settings, cancellationToken))
                {
                    yield return apiResponse;
                }
            }
        }

        private async IAsyncEnumerable<ApiResponse> sendTextToImageRequest(PromptSettings settings, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var request = txt2ImageRequestFromSettings(settings);

            var mainRequestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var progressCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var mainToken = mainRequestCts.Token;
            var progressToken = progressCts.Token;

            var previousCts = Interlocked.Exchange(ref _mainRequestCancellationSource, mainRequestCts);
            cancelCtsSafely(previousCts);

            TextToImageResponse? txt2ImgResponse = null;
            var client = _client;

            var textToImageTask = Task.Run(async () =>
            {
                if (client == null) return;
                try
                {
                    txt2ImgResponse = await client.Sdapi.V1.Txt2img.PostAsync(request, cancellationToken: mainToken);
                }
                finally
                {
                    Interlocked.CompareExchange(ref _mainRequestCancellationSource, null, mainRequestCts);
                    cancelCtsSafely(progressCts);
                }
            }, mainToken);

            try
            {
                ApiResponse? apiResponse = null;
                var skipCurrentImage = true;
                var finished = false;

                while (!finished)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        yield break;
                    }

                    try
                    {
                        apiResponse = await getCurrentProgress(progressToken, skipCurrentImage);

                        if (apiResponse.ResponseObject is ProgressResponse pr && pr.IsInterrupted)
                        {
                            try
                            {
                                await textToImageTask;
                            }
                            catch
                            {
                                // Ignore
                            }

                            var generationResponse = new GenerationResponse
                            {
                                Images = txt2ImgResponse?.Images ?? [],
                                Info = txt2ImgResponse?.Info ?? string.Empty
                            };
                            PopulateSeeds(generationResponse);

                            apiResponse = new ApiResponse
                            {
                                ResponseObject = generationResponse,
                                Progress = 1f
                            };

                            finished = true;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        await textToImageTask;

                        // Set the final response
                        var generationResponse = new GenerationResponse
                        {
                            Images = txt2ImgResponse?.Images ?? [],
                            Info = txt2ImgResponse?.Info ?? string.Empty
                        };
                        PopulateSeeds(generationResponse);

                        apiResponse = new ApiResponse
                        {
                            ResponseObject = generationResponse,
                            Progress = 1f
                        };

                        finished = true;
                    }

                    if (apiResponse != null)
                    {
                        yield return apiResponse;
                    }

                    // Skip current image every other time
                    // skipCurrentImage = !skipCurrentImage;
                    skipCurrentImage = true;
                }
            }
            finally
            {
                Interlocked.CompareExchange(ref _mainRequestCancellationSource, null, mainRequestCts);
                cancelCtsSafely(mainRequestCts);
                cancelCtsSafely(progressCts);

                try
                {
                    await textToImageTask;
                }
                catch
                {
                    // Ensure background request unwinds before disposing linked CTS instances.
                }

                mainRequestCts.Dispose();
                progressCts.Dispose();
            }
        }

        private async IAsyncEnumerable<ApiResponse> sendImageToImageRequest(PromptSettings settings, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
        {
            var request = image2ImageRequestFromSettings(settings);

            var mainRequestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var progressCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            var mainToken = mainRequestCts.Token;
            var progressToken = progressCts.Token;

            var previousCts = Interlocked.Exchange(ref _mainRequestCancellationSource, mainRequestCts);
            cancelCtsSafely(previousCts);

            ImageToImageResponse? img2ImgResponse = null;
            var client = _client;

            var imgToImageTask = Task.Run(async () =>
            {
                if (client == null) return;
                try
                {
                    img2ImgResponse = await client.Sdapi.V1.Img2img.PostAsync(request, cancellationToken: mainToken);
                }
                finally
                {
                    Interlocked.CompareExchange(ref _mainRequestCancellationSource, null, mainRequestCts);
                    cancelCtsSafely(progressCts);
                }
            }, mainToken);

            try
            {
                ApiResponse? apiResponse = null;
                var skipCurrentImage = true;
                var finished = false;

                while (!finished)
                {
                    if (cancellationToken.IsCancellationRequested)
                    {
                        yield break;
                    }

                    try
                    {
                        apiResponse = await getCurrentProgress(progressToken, skipCurrentImage);

                        if (apiResponse.ResponseObject is ProgressResponse pr && pr.IsInterrupted)
                        {
                            try
                            {
                                await imgToImageTask;
                            }
                            catch
                            {
                                // Ignore
                            }

                            var generationResponse = await createImageToImageGenerationResponse(
                                settings,
                                img2ImgResponse,
                                cancellationToken);

                            apiResponse = new ApiResponse
                            {
                                ResponseObject = generationResponse,
                                Progress = 1f
                            };

                            finished = true;
                        }
                    }
                    catch (OperationCanceledException)
                    {
                        await imgToImageTask;

                        // Set the final response
                        var generationResponse = await createImageToImageGenerationResponse(
                            settings,
                            img2ImgResponse,
                            cancellationToken);

                        apiResponse = new ApiResponse
                        {
                            ResponseObject = generationResponse,
                            Progress = 1f
                        };

                        finished = true;
                    }

                    if (apiResponse != null)
                    {
                        yield return apiResponse;
                    }

                    // Skip current image every other time
                    // skipCurrentImage = !skipCurrentImage;
                }
            }
            finally
            {
                Interlocked.CompareExchange(ref _mainRequestCancellationSource, null, mainRequestCts);
                cancelCtsSafely(mainRequestCts);
                cancelCtsSafely(progressCts);

                try
                {
                    await imgToImageTask;
                }
                catch
                {
                    // Ensure background request unwinds before disposing linked CTS instances.
                }

                mainRequestCts.Dispose();
                progressCts.Dispose();
            }
        }

        private async Task<GenerationResponse> createImageToImageGenerationResponse(
            PromptSettings settings,
            ImageToImageResponse? response,
            CancellationToken cancellationToken)
        {
            var images = response?.Images ?? [];

            if (settings.EnableUpscaling &&
                !string.IsNullOrWhiteSpace(settings.Upscaler) &&
                settings.UpscaleLevel > 0 &&
                _client != null)
            {
                images = await upscaleImagesAsync(images, settings, cancellationToken);
            }

            var generationResponse = new GenerationResponse
            {
                Images = images,
                Info = response?.Info ?? string.Empty
            };
            PopulateSeeds(generationResponse);

            return generationResponse;
        }

        private async Task<List<string>> upscaleImagesAsync(
            List<string> images,
            PromptSettings settings,
            CancellationToken cancellationToken)
        {
            var upscaledImages = new List<string>(images.Count);

            foreach (var image in images)
            {
                cancellationToken.ThrowIfCancellationRequested();

                if (string.IsNullOrWhiteSpace(image))
                {
                    upscaledImages.Add(image);
                    continue;
                }

                var extrasResponse = await _client!.Sdapi.V1.ExtraSingleImage.PostAsync(
                    new ExtrasSingleImageRequest
                    {
                        Image = image,
                        ResizeMode = 0,
                        ShowExtrasResults = true,
                        Upscaler1 = settings.Upscaler,
                        UpscalingResize = settings.UpscaleLevel
                    },
                    cancellationToken: cancellationToken);

                var upscaledImage = extrasResponse?.Image;
                upscaledImages.Add(string.IsNullOrWhiteSpace(upscaledImage) ? image : upscaledImage!);
            }

            return upscaledImages;
        }

        private async Task<ApiResponse> getCurrentProgress(CancellationToken token, bool skipCurrentImage)
        {
            if (_progressClient == null)
            {
                throw new InvalidOperationException("API Client not initialized");
            }

            await Task.Delay(500, token);

            token.ThrowIfCancellationRequested();

            var progressGetResponse = await _progressClient.Sdapi.V1.Progress.GetAsync((config) =>
            {
                config.QueryParameters.SkipCurrentImage = skipCurrentImage;
            }, token);

            if (progressGetResponse == null)
            {
                return new ApiResponse { Progress = 0, ResponseObject = new ProgressResponse() };
            }

            var progress = progressGetResponse.EtaRelative > 0 ? progressGetResponse.Progress : 1d;

            var isInterrupted = false;
            if (progressGetResponse.State?.AdditionalData != null &&
                progressGetResponse.State.AdditionalData.TryGetValue("interrupted", out var interruptedObj))
            {
                if (interruptedObj is UntypedBoolean interruptedBool)
                {
                    isInterrupted = interruptedBool.GetValue();
                }
                else if (interruptedObj is bool b)
                {
                    isInterrupted = b;
                }
            }

            var progressResponse = new ProgressResponse
            {
                Progress = progressGetResponse.Progress ?? 0,
                EtaRelative = progressGetResponse.EtaRelative ?? 0,
                CurrentImage = progressGetResponse.CurrentImage,
                IsInterrupted = isInterrupted
            };

            return new ApiResponse
            {
                ResponseObject = progressResponse,
                Progress = progress ?? 0
            };
        }

        private StableDiffusionProcessingTxt2Img txt2ImageRequestFromSettings(PromptSettings settings)
        {
            var request = new StableDiffusionProcessingTxt2Img();

            request.NIter = settings.BatchCount;
            request.BatchSize = settings.BatchSize;
            request.CfgScale = settings.GuidanceScale;
            request.Width = (int)settings.Width;
            request.Height = (int)settings.Height;
            request.DenoisingStrength = settings.DenoisingStrength;
            request.Steps = settings.Steps;
            request.Seed = settings.Seed;
            request.Tiling = settings.EnableTiling;

            // Hires Fix
            request.EnableHr = settings.EnableUpscaling &&
                !string.IsNullOrEmpty(settings.Upscaler) &&
                settings.UpscaleLevel > 0 &&
                settings.UpscaleSteps > 0;

            if (request.EnableHr == true)
            {
                request.HrScale = settings.UpscaleLevel;
                request.HrSecondPassSteps = settings.UpscaleSteps;
                request.HrUpscaler = settings.Upscaler;

                var additionalModules = new List<UntypedNode>();

                if (!string.IsNullOrEmpty(settings.Vae) && settings.Vae != "Automatic" && settings.Vae != "None")
                {
                    if (_moduleVaes != null && _moduleVaes.Contains(settings.Vae))
                    {
                        additionalModules.Add(new UntypedString(settings.Vae));
                    }
                }

                if (!string.IsNullOrEmpty(settings.TextEncoder) && settings.TextEncoder != "None")
                {
                    additionalModules.Add(new UntypedString(settings.TextEncoder));
                }

                request.HrAdditionalModules = new UntypedArray(additionalModules);
            }
            

            var combinedPromptAndStyles = settings.GetCombinedPromptAndPromptStyles();
            request.Prompt = combinedPromptAndStyles.Prompt;
            request.NegativePrompt = combinedPromptAndStyles.NegativePrompt;

            request.SamplerName = settings.Sampler;

            System.Diagnostics.Debug.WriteLine($"[SdForgeNeoService] Generating image with ModelType: {settings.ModelType}");
            System.Diagnostics.Debug.WriteLine($"[SdForgeNeoService] Model: {settings.Model?.DisplayName}");
            System.Diagnostics.Debug.WriteLine($"[SdForgeNeoService] Steps: {settings.Steps}, CFG: {settings.GuidanceScale}, Sampler: {settings.Sampler}");

            request.Scheduler = settings.Scheduler;
            System.Diagnostics.Debug.WriteLine($"[SdForgeNeoService] Scheduler: {settings.Scheduler}");

            if (settings.ModelType == Enums.ModelType.ZImageTurbo ||
                settings.ModelType == Enums.ModelType.Flux ||
                settings.ModelType == Enums.ModelType.Krea2Turbo)
            {
                if (settings.DistilledCfgScale.HasValue)
                {
                    request.AdditionalData.Add("distilled_cfg_scale", settings.DistilledCfgScale.Value);
                    System.Diagnostics.Debug.WriteLine($"[SdForgeNeoService] DistilledCfgScale: {settings.DistilledCfgScale.Value}");
                }
            }

            foreach (var lora in settings.Loras)
            {
                request.Prompt += $" <lora:{lora.Name}:{lora.Strength:F1}>";
            }

            return request;
        }

        private StableDiffusionProcessingImg2Img image2ImageRequestFromSettings(PromptSettings settings)
        {
            var request = new StableDiffusionProcessingImg2Img();

            request.NIter = settings.BatchCount;
            request.BatchSize = settings.BatchSize;
            request.CfgScale = settings.GuidanceScale;
            request.Width = (int)settings.Width;
            request.Height = (int)settings.Height;
            request.DenoisingStrength = settings.DenoisingStrength;
            request.Steps = settings.Steps;
            request.Seed = settings.Seed;
            request.Tiling = settings.EnableTiling;

            var combinedPromptAndStyles = settings.GetCombinedPromptAndPromptStyles();
            request.Prompt = combinedPromptAndStyles.Prompt;
            request.NegativePrompt = combinedPromptAndStyles.NegativePrompt;

            request.SamplerName = settings.Sampler;

            var initImagesList = new List<UntypedNode>
            {
                new UntypedString(settings.InitImage)
            };
            request.InitImages = new UntypedArray(initImagesList);

            request.Mask = !string.IsNullOrEmpty(settings.Mask) ? settings.Mask : null;
            request.InpaintingFill = 1;

            // Because we colorize the image, blurring the mask would cause some of the colorized pixels to stay
            // However, if the user has explicitly set a mask blur, we should honor it.
            request.MaskBlur = settings.MaskBlur;
            request.MaskRound = false;

            request.Scheduler = settings.Scheduler;

            if (settings.ModelType == Enums.ModelType.ZImageTurbo ||
                settings.ModelType == Enums.ModelType.Flux ||
                settings.ModelType == Enums.ModelType.Krea2Turbo)
            {
                if (settings.DistilledCfgScale.HasValue)
                {
                    request.AdditionalData.Add("distilled_cfg_scale", settings.DistilledCfgScale.Value);
                }
            }

            foreach (var lora in settings.Loras)
            {
                request.Prompt += $" <lora:{lora.Name}:{lora.Strength:F1}>";
            }

            return request;
        }

        public async Task<byte[]> GetImageBytesAsync(string url, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrEmpty(url)) return Array.Empty<byte>();

            try
            {
                var isRelative = !Uri.TryCreate(url, UriKind.Absolute, out var targetUri);
                var shouldAttachAuth = _baseUri != null && (isRelative || BackendConnectionHelper.IsSameOrigin(_baseUri, targetUri));
                using var client = shouldAttachAuth
                    ? createConfiguredHttpClient(_baseUri!)
                    : _httpClientFactory.CreateClient();
                return await client.GetByteArrayAsync(url, cancellationToken);
            }
            catch
            {
                return Array.Empty<byte>();
            }
        }

        private HttpClient createConfiguredHttpClient(Uri baseUri, TimeSpan? timeout = null)
        {
            var client = _httpClientFactory.CreateClient();
            client.BaseAddress = baseUri;
            if (timeout.HasValue)
            {
                client.Timeout = timeout.Value;
            }

            BackendConnectionHelper.ApplyCustomAuthHeader(client, _authHeaderName, _authHeaderValue);
            return client;
        }
        /// <summary>
        /// Reads generation parameters from an image stream.
        /// Prioritizes the JSON format but falls back to Forge's text format.
        /// Attempts to resolve the full Model object from the currently loaded list.
        /// </summary>
        public async Task<PromptSettings?> GetImageInfoAsync(string base64EncodedImage, CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(base64EncodedImage)) return null;

            try 
            {
                // Remove data uri prefix if present
                var base64Data = base64EncodedImage;
                if (base64Data.Contains(","))
                {
                    base64Data = base64Data.Split(',')[1];
                }

                var bytes = Convert.FromBase64String(base64Data);
                using var stream = new MemoryStream(bytes);
                return await GetImageInfoAsync(stream, cancellationToken);
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to parse image info locally: {ex}");
                return null;
            }
        }

        public async Task<PromptSettings?> GetImageInfoAsync(Stream imageStream, CancellationToken cancellationToken = default)
        {
            if (imageStream == null) return null;

            try
            {
                if (imageStream.CanSeek)
                {
                    imageStream.Position = 0;
                }

                var settings = await PngMetadataHelper.ReadSettingsFromStreamAsync(imageStream);

                if (settings != null)
                {
                    // Try to resolve the model model (which might just have Name/Key from JSON)
                    // against our actual loaded model list to ensure we have the full object
                    if (settings.Model != null && _models?.Any() == true)
                    {
                        // Match by Hash (Key) or Name
                        var matchingModel = _models.FirstOrDefault(m => 
                            (settings.Model.Key != null && m.Sha256 == settings.Model.Key) ||
                            (settings.Model.DisplayName != null && m.ModelName == settings.Model.DisplayName) ||
                            (settings.Model.DisplayName != null && m.Title == settings.Model.DisplayName)
                        );

                        if (matchingModel != null)
                        {
                            var modelVm = _serviceProvider.GetService<IModelViewModel>();
                            if (modelVm != null)
                            {
                                modelVm.DisplayName = ModelIdentityHelper.GetDisplayName(matchingModel.ModelName, matchingModel.Title);
                                modelVm.Key = matchingModel.Title ?? string.Empty;
                                settings.Model = modelVm;
                            }
                        }
                    }

                    if (settings.Model != null && string.IsNullOrWhiteSpace(settings.Model.DisplayName))
                    {
                        settings.Model.DisplayName = ModelIdentityHelper.GetDisplayName(settings.Model.DisplayName, settings.Model.Key);
                    }

                    if (settings.Model == null && _client != null)
                    {
                        settings.Model = await GetSelectedModelAsync(cancellationToken);
                    }
                }

                return settings;
            }
            catch (Exception ex)
            {
                System.Diagnostics.Debug.WriteLine($"Failed to parse image info locally: {ex}");
                return null;
            }
        }

        public async Task RefreshResourcesAsync(CancellationToken cancellationToken = default)
        {
            if (_client == null || _baseUri == null) return;

            // 1. Connectivity probe + reuse the returned options payload so we only fetch it once.
            using (var probeCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken))
            {
                probeCts.CancelAfter(TimeSpan.FromSeconds(4));
                _options = await _client.Sdapi.V1.OptionsPath.GetAsync(cancellationToken: probeCts.Token);
            }

            // 2. If connected, proceed with parallel resource fetching.
            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(TimeSpan.FromSeconds(10));

            var tasks = new List<Task>
            {
                fetchSamplersAsync(cts.Token),
                fetchSchedulersAsync(cts.Token),
                fetchModelsAsync(cts.Token),
                fetchModulesAsync(_baseUri, cts.Token),
                fetchLorasAsync(cts.Token),
                fetchUpscalersAsync(cts.Token)
            };

            try
            {
                while (tasks.Count > 0)
                {
                    var finishedTask = await Task.WhenAny(tasks);

                    if (finishedTask.IsFaulted || finishedTask.IsCanceled)
                    {
                        cts.Cancel();
                        await finishedTask;
                    }

                    tasks.Remove(finishedTask);
                }
            }
            catch
            {
                cts.Cancel();
                throw;
            }
        }

        private async Task fetchSamplersAsync(CancellationToken cancellationToken)
        {
            try
            {
                _samplers = await _client!.Sdapi.V1.Samplers.GetAsync(cancellationToken: cancellationToken);
            }
            catch { /* Ignore if endpoint doesn't exist */ }
        }

        private async Task fetchSchedulersAsync(CancellationToken cancellationToken)
        {
            try
            {
                _schedulers = await _client!.Sdapi.V1.Schedulers.GetAsync(cancellationToken: cancellationToken);
            }
            catch { /* Ignore if endpoint doesn't exist */ }
        }

        private async Task fetchModelsAsync(CancellationToken cancellationToken)
        {
            _models = await _client!.Sdapi.V1.SdModels.GetAsync(cancellationToken: cancellationToken);
        }

        private async Task fetchModulesAsync(Uri baseUri, CancellationToken cancellationToken)
        {
            try
            {
                using var modulesClient = createConfiguredHttpClient(baseUri);
                using var response = await modulesClient.GetAsync(
                    "sdapi/v1/sd-modules",
                    HttpCompletionOption.ResponseHeadersRead,
                    cancellationToken);
                if (!response.IsSuccessStatusCode)
                {
                    return;
                }

                await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
                var (vaes, textEncoders) = await SdForgeResponseHelper.ParseModulesAsync(stream, cancellationToken);
                _moduleVaes = vaes;
                _textEncoders = textEncoders;
            }
            catch { /* Ignore if endpoint doesn't exist */ }
        }

        private async Task fetchLorasAsync(CancellationToken cancellationToken)
        {
            try
            {
                var lorasNode = await _client!.Sdapi.V1.Loras.GetAsync(cancellationToken: cancellationToken);
                _loras = ParseLoras(lorasNode);
            }
            catch { /* Ignore if endpoint doesn't exist */ }
        }

        private async Task fetchUpscalersAsync(CancellationToken cancellationToken)
        {
            try
            {
                _upscalers = await _client!.Sdapi.V1.Upscalers.GetAsync(cancellationToken: cancellationToken);
            }
            catch { /* Ignore if endpoint doesn't exist */ }
        }

        private List<LoraItem> ParseLoras(UntypedNode? node)
        {
            var loras = new List<LoraItem>();
            if (node is UntypedArray array)
            {
                var items = array.GetValue();
                if (items != null)
                {
                    foreach (var item in items)
                    {
                        if (item is UntypedObject obj)
                        {
                            var properties = obj.GetValue();
                            if (properties == null) continue;

                            var lora = new LoraItem();

                            if (properties.TryGetValue("name", out var nameNode) && nameNode is UntypedString nameStr)
                            {
                                lora.Name = nameStr.GetValue();
                            }

                            if (properties.TryGetValue("alias", out var aliasNode) && aliasNode is UntypedString aliasStr)
                            {
                                lora.Alias = aliasStr.GetValue();
                            }

                            if (properties.TryGetValue("path", out var pathNode) && pathNode is UntypedString pathStr)
                            {
                                lora.Path = pathStr.GetValue();
                            }

                            if (properties.TryGetValue("metadata", out var metadataNode))
                            {
                                lora.Metadata = parseLoraMetadata(metadataNode);
                            }

                            loras.Add(lora);
                        }
                    }
                }
            }
            return loras;
        }

        private static Dictionary<string, object>? parseLoraMetadata(UntypedNode? metadataNode)
        {
            if (metadataNode is not UntypedObject metadataObj)
            {
                return null;
            }

            var rawEntries = metadataObj.GetValue();
            if (rawEntries == null || rawEntries.Count == 0)
            {
                return null;
            }

            var metadata = new Dictionary<string, object>(StringComparer.OrdinalIgnoreCase);
            foreach (var entry in rawEntries)
            {
                if (tryConvertUntypedScalar(entry.Value, out var converted) && converted != null)
                {
                    metadata[entry.Key] = converted;
                }
            }

            return metadata.Count > 0 ? metadata : null;
        }

        private static bool tryConvertUntypedScalar(UntypedNode? node, out string? value)
        {
            switch (node)
            {
                case UntypedString str:
                    value = str.GetValue();
                    return value != null;
                case UntypedInteger integer:
                    value = integer.GetValue().ToString(CultureInfo.InvariantCulture);
                    return true;
                case UntypedLong longValue:
                    value = longValue.GetValue().ToString(CultureInfo.InvariantCulture);
                    return true;
                case UntypedFloat floatValue:
                    value = floatValue.GetValue().ToString(CultureInfo.InvariantCulture);
                    return true;
                case UntypedDouble doubleValue:
                    value = doubleValue.GetValue().ToString(CultureInfo.InvariantCulture);
                    return true;
                case UntypedDecimal decimalValue:
                    value = decimalValue.GetValue().ToString(CultureInfo.InvariantCulture);
                    return true;
                case UntypedBoolean boolValue:
                    value = boolValue.GetValue().ToString();
                    return true;
                default:
                    value = null;
                    return false;
            }
        }

        private static IReadOnlyDictionary<string, string?>? toStringMetadata(Dictionary<string, object>? metadata)
        {
            if (metadata == null || metadata.Count == 0)
            {
                return null;
            }

            var result = new Dictionary<string, string?>(metadata.Count, StringComparer.OrdinalIgnoreCase);
            foreach (var entry in metadata)
            {
                result[entry.Key] = entry.Value switch
                {
                    string str => str,
                    IFormattable formattable => formattable.ToString(null, CultureInfo.InvariantCulture),
                    _ => entry.Value?.ToString()
                };
            }

            return result;
        }

        public Task<Dictionary<string, string>> GetSamplersAsync(CancellationToken cancellationToken = default)
        {
            var result = new Dictionary<string, string>();

            if (_samplers == null)
            {
                return Task.FromResult(result);
            }

            foreach (var sampler in _samplers)
            {
                var name = sampler.Name;
                if (!string.IsNullOrEmpty(name))
                {
                    result.TryAdd(name, sampler.Aliases?.FirstOrDefault() ?? name);
                }
            }

            return Task.FromResult(result);
        }

        public Task<List<string>> GetSchedulersAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<string>();

            if (_schedulers == null)
            {
                return Task.FromResult(result);
            }

            foreach (var scheduler in _schedulers)
            {
                if (!string.IsNullOrEmpty(scheduler.Name))
                {
                    result.Add(scheduler.Name);
                }
            }

            return Task.FromResult(result);
        }

        public Task<List<IModelViewModel>> GetModelsAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<IModelViewModel>();

            if (_models == null)
            {
                return Task.FromResult(result);
            }

            foreach (var model in _models)
            {
                var viewModel = convertModelToViewModel(model);
                // convertModelToViewModel now returns IModelViewModel? so we can filter nulls
                if (viewModel != null)
                    result.Add(viewModel);
            }

            return Task.FromResult(result);
        }

        public Task<List<ILoraViewModel>> GetLorasAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<ILoraViewModel>();

            if (_loras == null)
            {
                return Task.FromResult(result);
            }

            foreach (var lora in _loras)
            {
                var stringMetadata = toStringMetadata(lora.Metadata);
                result.Add(new LoraViewModel
                {
                    Alias = lora.Alias ?? string.Empty,
                    Name = lora.Name ?? string.Empty,
                    BaseModel = LoraBaseModelHelper.ResolveBaseModel(stringMetadata, lora.Path, lora.Name, lora.Alias)
                });
            }

            return Task.FromResult(result);
        }

        public Task<List<IUpscalerViewModel>> GetUpscalersAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<IUpscalerViewModel>();

            if (_upscalers == null)
            {
                return Task.FromResult(result);
            }

            foreach (var upscaler in _upscalers)
            {
                result.Add(new UpscalerViewModel
                {
                    Name = upscaler.Name ?? string.Empty,
                    ModelName = upscaler.ModelName ?? string.Empty,
                    Scale = upscaler.Scale ?? 1.0,
                });
            }

            return Task.FromResult(result);
        }

        public Task<List<string>> GetVaesAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<string> { "Automatic", "None" };

            if (_moduleVaes != null)
            {
                foreach (var vae in _moduleVaes)
                {
                    if (!result.Contains(vae))
                    {
                        result.Add(vae);
                    }
                }
            }

            return Task.FromResult(result);
        }

        public Task<List<string>> GetTextEncodersAsync(CancellationToken cancellationToken = default)
        {
            var result = new List<string> { "None" };

            if (_textEncoders != null)
            {
                foreach (var encoder in _textEncoders)
                {
                    if (!result.Contains(encoder))
                    {
                        result.Add(encoder);
                    }
                }
            }

            return Task.FromResult(result);
        }

        public Task<IModelViewModel?> GetSelectedModelAsync(CancellationToken cancellationToken = default)
        {
            var result = _serviceProvider.GetService<IModelViewModel>();

            if (_options == null) return Task.FromResult<IModelViewModel?>(result);

            var currentModelTitle = GetOptionValue(_options.SdModelCheckpoint);
            var selectedModel = _models?.FirstOrDefault(m => m.Title == currentModelTitle);

            if (selectedModel != null)
            {
                var selectedModelViewModel = convertModelToViewModel(selectedModel);
                if (selectedModelViewModel != null)
                {
                    return Task.FromResult<IModelViewModel?>(selectedModelViewModel);
                }
            }

            if (result != null && !string.IsNullOrWhiteSpace(currentModelTitle))
            {
                result.DisplayName = ModelIdentityHelper.GetDisplayName(null, currentModelTitle);
                result.Key = currentModelTitle;
            }

            return Task.FromResult<IModelViewModel?>(result);
        }

        public async Task SaveSettingsAsync(PromptSettings settings, CancellationToken cancellationToken = default)
        {
            if (_client == null || settings == null) return;

            _options = await _client.Sdapi.V1.OptionsPath.GetAsync(cancellationToken: cancellationToken);
            if (_options == null) return;

            var requestBody = new OptionsPostRequestBody();

            if (settings.Model != null)
            {
                var selectedModel = _models?.FirstOrDefault(m => m.Title == settings.Model.Key);
                var currentCheckpointHash = GetOptionValue(_options.SdCheckpointHash);

                if (selectedModel != null)
                {
                    if (currentCheckpointHash != selectedModel.Sha256)
                    {
                        // TryAdd to avoid exception if key exists (though new request body shouldn't have)
                        requestBody.AdditionalData.TryAdd("sd_model_checkpoint", selectedModel.Title);
                    }

                    // Handle Z-Image Turbo setting
                    string desiredUnetStorage = "Automatic";
                    if (settings.ModelType == Mogri.Enums.ModelType.ZImageTurbo && settings.Loras?.Any() == true)
                    {
                        desiredUnetStorage = "Automatic (fp16 LoRA)";
                    }

                    string? currentUnetStorage = null;
                    if (_options.AdditionalData.TryGetValue("forge_unet_storage_dtype", out var unetStorageObj))
                    {
                        if (unetStorageObj is UntypedString unetStorageStr)
                        {
                            currentUnetStorage = unetStorageStr.GetValue();
                        }
                        else if (unetStorageObj is string str)
                        {
                            currentUnetStorage = str;
                        }
                    }

                    if (currentUnetStorage != desiredUnetStorage)
                    {
                        requestBody.AdditionalData.TryAdd("forge_unet_storage_dtype", desiredUnetStorage);
                    }

                    var additionalModules = new List<string>();

                    if (!string.IsNullOrEmpty(settings.Vae) && settings.Vae != "Automatic" && settings.Vae != "None")
                    {
                        // If the VAE is from the modules list, add it to additional_modules
                        if (_moduleVaes != null && _moduleVaes.Contains(settings.Vae))
                        {
                            additionalModules.Add(settings.Vae);
                            requestBody.AdditionalData.TryAdd("sd_vae", "Automatic"); // Reset sd_vae if using module
                        }
                        else
                        {
                            requestBody.AdditionalData.TryAdd("sd_vae", settings.Vae);
                        }
                    }
                    else
                    {
                        requestBody.AdditionalData.TryAdd("sd_vae", settings.Vae ?? "Automatic");
                    }

                    if (!string.IsNullOrEmpty(settings.TextEncoder) && settings.TextEncoder != "None")
                    {
                        additionalModules.Add(settings.TextEncoder);
                    }

                    requestBody.AdditionalData.TryAdd("forge_additional_modules", additionalModules);
                }
            }

            if (!requestBody.AdditionalData.Any())
            {
                return;
            }

            await _client.Sdapi.V1.OptionsPath.PostAsync(requestBody, cancellationToken: cancellationToken);

            _options = await _client.Sdapi.V1.OptionsPath.GetAsync(cancellationToken: cancellationToken);
        }

        public async Task<bool> CancelAsync(CancellationToken cancellationToken = default)
        {
            if (_client == null) return false;
            try
            {
                await _client.Sdapi.V1.Interrupt.PostAsync(cancellationToken: cancellationToken);
                return true;
            }
            catch (Exception)
            {
                return false;
            }
        }

        private void PopulateSeeds(GenerationResponse response)
        {
            var seeds = SdForgeResponseHelper.ParseSeedsFromInfo(response.Info);
            if (seeds != null)
            {
                response.Seeds = seeds;
            }
        }

        public void Dispose()
        {
            if (Interlocked.Exchange(ref _disposed, 1) != 0)
            {
                return;
            }

            var activeCts = Interlocked.Exchange(ref _mainRequestCancellationSource, null);
            cancelCtsSafely(activeCts);
            disposeClients();
            _initializeLock.Dispose();
        }

        private void disposeClients()
        {
            var requestAdapter = Interlocked.Exchange(ref _requestAdapter, null);
            var httpClient = Interlocked.Exchange(ref _httpClient, null);
            var progressRequestAdapter = Interlocked.Exchange(ref _progressRequestAdapter, null);
            var progressHttpClient = Interlocked.Exchange(ref _progressHttpClient, null);

            requestAdapter?.Dispose();
            httpClient?.Dispose();
            progressRequestAdapter?.Dispose();
            progressHttpClient?.Dispose();
        }

        private static void cancelCtsSafely(CancellationTokenSource? cts)
        {
            if (cts == null)
            {
                return;
            }

            try
            {
                cts.Cancel();
            }
            catch (ObjectDisposedException)
            {
                // CTS was already disposed by its owning request scope.
            }
        }

        private IModelViewModel? convertModelToViewModel(SDModelItem model)
        {
            if (model == null)
            {
                return null;
            }

            var viewModel = _serviceProvider.GetService<IModelViewModel>();
            if (viewModel == null) return null;

            viewModel.DisplayName = ModelIdentityHelper.GetDisplayName(model.ModelName, model.Title);
            viewModel.Key = model.Title ?? string.Empty;

            return viewModel;
        }

        private string? GetOptionValue(UntypedNode? node)
        {
            if (node is UntypedString str)
            {
                return str.GetValue();
            }
            return null;
        }

        private static string? StripModelHash(string? model)
        {
            if (string.IsNullOrEmpty(model))
            {
                return model;
            }

            var hashStartIndex = model.LastIndexOf(" [", StringComparison.Ordinal);
            if (hashStartIndex < 0 || !model.EndsWith("]", StringComparison.Ordinal))
            {
                return model;
            }

            var hashLength = model.Length - hashStartIndex - 3;
            if (hashLength <= 0)
            {
                return model;
            }

            for (var i = hashStartIndex + 2; i < model.Length - 1; i++)
            {
                if (!Uri.IsHexDigit(model[i]))
                {
                    return model;
                }
            }

            return model[..hashStartIndex];
        }

        public Task<ModelType> GetCurrentModelTypeAsync(CancellationToken cancellationToken = default)
        {
            if (_options == null)
            {
                return Task.FromResult(ModelType.SDXL);
            }

            var currentModel = GetOptionValue(_options.SdModelCheckpoint);
            if (string.IsNullOrEmpty(currentModel))
            {
                return Task.FromResult(ModelType.SDXL);
            }

            var normalizedCurrentModel = StripModelHash(currentModel) ?? string.Empty;

            if (normalizedCurrentModel == StripModelHash(GetOptionValue(_options.ForgeCheckpointSd)))
            {
                return Task.FromResult(ModelType.SD15);
            }
            if (normalizedCurrentModel == StripModelHash(GetOptionValue(_options.ForgeCheckpointXl)))
            {
                return Task.FromResult(ModelType.SDXL);
            }
            if (normalizedCurrentModel == StripModelHash(GetOptionValue(_options.ForgeCheckpointZit)))
            {
                return Task.FromResult(ModelType.ZImageTurbo);
            }
            if (normalizedCurrentModel == StripModelHash(GetOptionValue(_options.ForgeCheckpointFlux)))
            {
                return Task.FromResult(ModelType.Flux);
            }

            var kreaCheckpoint = StripModelHash(GetOptionValue(_options.ForgeCheckpointKrea));
            if (normalizedCurrentModel == kreaCheckpoint ||
                normalizedCurrentModel.Contains("krea", StringComparison.OrdinalIgnoreCase))
            {
                if (normalizedCurrentModel.Contains("raw", StringComparison.OrdinalIgnoreCase))
                {
                    return Task.FromResult(ModelType.Krea2Raw);
                }

                return Task.FromResult(ModelType.Krea2Turbo);
            }

            return Task.FromResult(ModelType.SDXL);
        }
    }
}

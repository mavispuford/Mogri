using System.Diagnostics;
using System.Net;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text.Json;
using CommunityToolkit.Mvvm.Messaging;
using Mogri.Clients.ComfyUi;
using Mogri.Clients.ComfyUi.Models;
using Mogri.Enums;
using Mogri.Helpers;
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Messages;
using Mogri.Models;
using Mogri.Services.ComfyUi;
using Mogri.ViewModels;
using Microsoft.Kiota.Abstractions.Authentication;
using Microsoft.Kiota.Http.HttpClientLibrary;
using Microsoft.Maui.Storage;
using PromptRequest = Mogri.Clients.ComfyUi.Models.PromptRequest;
using PromptRequest_prompt = Mogri.Clients.ComfyUi.Models.PromptRequest_prompt;

namespace Mogri.Services;

/// <summary>
/// Implementation of IImageGenerationBackend for ComfyUI.
/// Handles the full lifecycle: constructing workflows, submitting via HTTP,
/// listening for progress via WebSocket, and retrieving resulting images.
/// </summary>
public class ComfyUiService : IImageGenerationBackend, IDisposable
{
    private const int MaxConcurrentOutputDownloads = 4;
    private static readonly string[] RequiredObjectInfoNodes =
    [
        "CheckpointLoaderSimple",
        "UNETLoader",
        "KSampler",
        "VAELoader",
        "CLIPLoader",
        "UpscaleModelLoader",
        "LoraLoader"
    ];

    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IServiceProvider _serviceProvider;
    private readonly ILoraMetadataCacheService _loraMetadataCacheService;
    private readonly IModelMetadataCacheService _modelMetadataCacheService;
    private readonly IBackendConnectionSettingsService _connectionSettingsService;
    private readonly IPreferences _preferences;
    private ComfyUiClient? _client;
    private HttpClientRequestAdapter? _requestAdapter;
    private HttpClient? _httpClient;
    private string? _baseUrl;
    private string? _apiKey;
    private string? _authHeaderName;
    private string? _authHeaderValue;
    private bool _targetedObjectInfoUnsupported;

    // Cached resources
    private readonly object _resourcesSync = new();
    private List<IModelViewModel> _models = new();
    private List<string> _checkpointModels = new();
    private List<string> _diffusionModels = new();
    private Dictionary<string, string> _samplers = new();
    private List<string> _schedulers = new();
    private List<string> _vaes = new();
    private List<string> _textEncoders = new();
    private List<string> _upscalerModels = new();
    private sealed class CachedLora
    {
        public required string Name { get; init; }

        public required string Alias { get; init; }

        public LoraBaseModel BaseModel { get; set; }
    }

    private const int MaxConcurrentLoraMetadataRequests = 6;
    private static readonly TimeSpan LoraMetadataRequestTimeout = TimeSpan.FromSeconds(5);
    private const int MaxConcurrentModelMetadataRequests = 6;
    private static readonly TimeSpan ModelMetadataRequestTimeout = TimeSpan.FromSeconds(5);

    private readonly object _loraMetadataSync = new();
    private List<CachedLora> _loras = new();
    private Dictionary<string, LoraBaseModel> _cachedLoraBaseModels = new(StringComparer.OrdinalIgnoreCase);
    private string? _cachedLoraServerUrl;
    private CancellationTokenSource? _loraMetadataCts;
    private int _loraSnapshotVersion;

    private readonly object _modelMetadataSync = new();
    private Dictionary<string, ModelType?> _cachedModelTypes = new(StringComparer.OrdinalIgnoreCase);
    private Dictionary<string, (bool IsCheckpoint, bool IsDiffusionModel)> _modelSources = new(StringComparer.OrdinalIgnoreCase);
    private string? _cachedModelServerUrl;
    private CancellationTokenSource? _modelMetadataCts;
    private int _modelSnapshotVersion;

    private readonly object _softMaskCacheSync = new();
    private readonly SemaphoreSlim _softMaskProcessingGate = new(1, 1);
    private byte[]? _softMaskCacheHash;
    private int _softMaskCacheBlurRadius;
    private byte[]? _softMaskCacheBytes;
    private int _disposed;

    public virtual string Name => Constants.BackendNames.ComfyUi;

    protected virtual bool UsesComfyCloudApiKey => false;

    protected virtual bool SupportsLoraMetadataEndpoint => true;

    protected virtual bool SupportsModelMetadataEndpoint => true;

    public bool Initialized { get; private set; }
    
    public BackendCapabilities Capabilities => new()
    {
        SupportsSeamless = false,
        SupportsUpscaling = true,
        SupportsConfigurableUpscaleScale = false,
        SupportsHiresFix = false,
        SupportsDistilledCfgScale = true,
        SupportsSamplerList = true,
        SupportsCancellation = true,
        SupportsLoras = true,
        SupportsLoraMetadata = SupportsLoraMetadataEndpoint,
        SupportsSchedulers = true,
        SupportsVaes = true,
        SupportsTextEncoders = true,
        SupportsBatchCount = true,
        SupportsImg2ImgBatchSize = true,
        UsesDirectSourceOnZeroDenoise = true,
        ReloadsGlobalCheckpointOnModelChange = false,
        UsesModelSamplingShift = true
    };

    public ComfyUiService(
        IHttpClientFactory httpClientFactory,
        IServiceProvider serviceProvider,
        ILoraMetadataCacheService loraMetadataCacheService,
        IModelMetadataCacheService modelMetadataCacheService,
        IBackendConnectionSettingsService connectionSettingsService,
        IPreferences preferences)
    {
        _httpClientFactory = httpClientFactory;
        _serviceProvider = serviceProvider;
        _loraMetadataCacheService = loraMetadataCacheService ?? throw new ArgumentNullException(nameof(loraMetadataCacheService));
        _modelMetadataCacheService = modelMetadataCacheService ?? throw new ArgumentNullException(nameof(modelMetadataCacheService));
        _connectionSettingsService = connectionSettingsService ?? throw new ArgumentNullException(nameof(connectionSettingsService));
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
    }

    public async Task InitializeAsync(CancellationToken cancellationToken = default)
    {
        Initialized = false;
        _client = null;
        _baseUrl = null;
        _apiKey = null;
        _authHeaderName = null;
        _authHeaderValue = null;
        _targetedObjectInfoUnsupported = false;
        resetLoraMetadataState();
        resetModelMetadataState();
        disposeClients();

        try
        {
            var connectionSettings = await _connectionSettingsService.GetSettingsAsync(Name, cancellationToken);
            Uri baseUri;

            if (UsesComfyCloudApiKey)
            {
                var trimmedApiKey = (connectionSettings.ComfyCloudApiKey ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmedApiKey))
                {
                    return;
                }

                if (!BackendConnectionHelper.TryValidateApiKey(trimmedApiKey, out var apiKeyError))
                {
                    throw new InvalidOperationException(apiKeyError);
                }

                baseUri = new Uri(Constants.BackendUrls.ComfyCloud);
                _baseUrl = Constants.BackendUrls.ComfyCloud;
                _apiKey = trimmedApiKey;
            }
            else
            {
                _apiKey = null;

                var trimmedServerUrl = (connectionSettings.ServerUrl ?? string.Empty).Trim();
                if (string.IsNullOrEmpty(trimmedServerUrl))
                {
                    return;
                }

                if (!BackendConnectionHelper.TryValidateServerUrl(trimmedServerUrl, out var parsedUri, out var urlError))
                {
                    throw new InvalidOperationException(urlError);
                }

                baseUri = parsedUri!;
                _baseUrl = baseUri.AbsoluteUri.TrimEnd('/');
            }

            // 1. Create wrapper HttpClient
            var httpClient = _httpClientFactory.CreateClient();
            httpClient.BaseAddress = baseUri;

            httpClient.DefaultRequestHeaders.UserAgent.ParseAdd("MogriApp/1.0");
            httpClient.DefaultRequestHeaders.Accept.ParseAdd("application/json");

            BackendConnectionHelper.ConfigureComfyClientHeaders(httpClient, UsesComfyCloudApiKey, connectionSettings);
            _httpClient = httpClient;

            if (!UsesComfyCloudApiKey)
            {
                var trimmedHeaderName = (connectionSettings.AuthHeaderName ?? string.Empty).Trim();
                var trimmedHeaderValue = (connectionSettings.AuthHeaderValue ?? string.Empty).Trim();
                if (!string.IsNullOrEmpty(trimmedHeaderName) && !string.IsNullOrEmpty(trimmedHeaderValue))
                {
                    _authHeaderName = trimmedHeaderName;
                    _authHeaderValue = trimmedHeaderValue;
                }
            }

            var loadedLoraCache = await _loraMetadataCacheService.LoadAsync(_baseUrl, cancellationToken);
            lock (_loraMetadataSync)
            {
                _cachedLoraBaseModels = new Dictionary<string, LoraBaseModel>(loadedLoraCache, StringComparer.OrdinalIgnoreCase);
                _cachedLoraServerUrl = _baseUrl;
            }

            var loadedModelCache = await _modelMetadataCacheService.LoadAsync(_baseUrl, cancellationToken);
            lock (_modelMetadataSync)
            {
                _cachedModelTypes = new Dictionary<string, ModelType?>(loadedModelCache, StringComparer.OrdinalIgnoreCase);
                _cachedModelServerUrl = _baseUrl;
            }

            // 2. Create Kiota Client
            // Since we need custom headers/base url, we can use the HttpClientAdapter
            var authProvider = new AnonymousAuthenticationProvider(); // We handle auth in HttpClient or manual headers
            var adapter = new HttpClientRequestAdapter(authProvider, httpClient: httpClient);
            adapter.BaseUrl = _baseUrl; // Ensure BaseUrl is set on adapter too
            _requestAdapter = adapter;

            _client = new ComfyUiClient(adapter);

            // 3. Refresh Resources
            await RefreshResourcesAsync(cancellationToken);

            Initialized = true;
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"ComfyUI Initialization Failed: {ex}");
            Console.WriteLine($"ComfyUI Initialization Failed: {ex}");
            Initialized = false;
            throw;
        }
    }

    public async Task RefreshResourcesAsync(CancellationToken cancellationToken = default)
    {
        var httpClient = _httpClient;
        if (httpClient == null) return;

        cancelLoraMetadataPrefetch();
        cancelModelMetadataPrefetch();

        try
        {
            ComfyUiObjectInfoResources? parsedResources = null;

            if (!_targetedObjectInfoUnsupported)
            {
                parsedResources = await tryFetchTargetedObjectInfoAsync(httpClient, cancellationToken);
                if (parsedResources == null)
                {
                    _targetedObjectInfoUnsupported = true;
                }
            }

            parsedResources ??= await fetchFullObjectInfoAsync(httpClient, cancellationToken);

            var newModels = new List<IModelViewModel>(
                parsedResources.CheckpointModels.Count + parsedResources.DiffusionModels.Count);
            var seenModelKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var newModelSources = new Dictionary<string, (bool IsCheckpoint, bool IsDiffusionModel)>(StringComparer.OrdinalIgnoreCase);

            var newCheckpointModels = new List<string>(parsedResources.CheckpointModels.Count);
            foreach (var name in parsedResources.CheckpointModels)
            {
                newCheckpointModels.Add(name);
                if (newModelSources.TryGetValue(name, out var existingSource))
                {
                    newModelSources[name] = (true, existingSource.IsDiffusionModel);
                }
                else
                {
                    newModelSources[name] = (true, false);
                }

                if (seenModelKeys.Add(name))
                {
                    newModels.Add(new ModelViewModel
                    {
                        DisplayName = name,
                        Key = name
                    });
                }
            }

            var newDiffusionModels = new List<string>(parsedResources.DiffusionModels.Count);
            foreach (var name in parsedResources.DiffusionModels)
            {
                newDiffusionModels.Add(name);
                if (newModelSources.TryGetValue(name, out var existingSource))
                {
                    newModelSources[name] = (existingSource.IsCheckpoint, true);
                }
                else
                {
                    newModelSources[name] = (false, true);
                }

                if (seenModelKeys.Add(name))
                {
                    newModels.Add(new ModelViewModel
                    {
                        DisplayName = name,
                        Key = name
                    });
                }
            }

            var newSamplers = new Dictionary<string, string>(parsedResources.Samplers.Count);
            foreach (var sampler in parsedResources.Samplers)
            {
                newSamplers[sampler] = sampler;
            }

            var newSchedulers = new List<string>(parsedResources.Schedulers);
            var newVaes = new List<string>(parsedResources.Vaes);
            var newTextEncoders = new List<string>(parsedResources.TextEncoders);
            var newUpscalerModels = new List<string>(parsedResources.UpscalerModels);

            var preparedModelPrefetch = prepareModelMetadataPrefetch(newModels, newModelSources);

            lock (_resourcesSync)
            {
                _models = newModels;
                _checkpointModels = newCheckpointModels;
                _diffusionModels = newDiffusionModels;
                _samplers = newSamplers;
                _schedulers = newSchedulers;
                _vaes = newVaes;
                _textEncoders = newTextEncoders;
                _upscalerModels = newUpscalerModels;
            }

            scheduleLoraMetadataPrefetch(new List<string>(parsedResources.LoraNames));
            launchPreparedModelMetadataPrefetch(preparedModelPrefetch);
        }
        catch (Exception ex)
        {
            Debug.WriteLine($"Failed to refresh resources: {ex.Message}");
            Console.WriteLine($"Failed to refresh resources: {ex.Message}");

            throw;
        }
    }

    private static async Task<ComfyUiObjectInfoResources?> tryFetchTargetedObjectInfoAsync(
        HttpClient httpClient,
        CancellationToken cancellationToken)
    {
        using var batchCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        var fallbackRequested = 0;

        var tasks = RequiredObjectInfoNodes
            .Select(nodeClass => fetchNodeObjectInfoAsync(
                httpClient,
                nodeClass,
                batchCts,
                () => Interlocked.Exchange(ref fallbackRequested, 1),
                cancellationToken))
            .ToArray();

        var results = await Task.WhenAll(tasks);

        if (Volatile.Read(ref fallbackRequested) != 0)
        {
            return null;
        }

        var checkpointModels = Array.Empty<string>() as IReadOnlyList<string>;
        var diffusionModels = Array.Empty<string>() as IReadOnlyList<string>;
        var samplers = Array.Empty<string>() as IReadOnlyList<string>;
        var schedulers = Array.Empty<string>() as IReadOnlyList<string>;
        var vaes = Array.Empty<string>() as IReadOnlyList<string>;
        var textEncoders = Array.Empty<string>() as IReadOnlyList<string>;
        var upscalerModels = Array.Empty<string>() as IReadOnlyList<string>;
        var loraNames = Array.Empty<string>() as IReadOnlyList<string>;

        for (var i = 0; i < RequiredObjectInfoNodes.Length; i++)
        {
            var result = results[i];
            if (result == null)
            {
                return null;
            }

            switch (RequiredObjectInfoNodes[i])
            {
                case "CheckpointLoaderSimple":
                    checkpointModels = result.CheckpointModels;
                    break;
                case "UNETLoader":
                    diffusionModels = result.DiffusionModels;
                    break;
                case "KSampler":
                    samplers = result.Samplers;
                    schedulers = result.Schedulers;
                    break;
                case "VAELoader":
                    vaes = result.Vaes;
                    break;
                case "CLIPLoader":
                    textEncoders = result.TextEncoders;
                    break;
                case "UpscaleModelLoader":
                    upscalerModels = result.UpscalerModels;
                    break;
                case "LoraLoader":
                    loraNames = result.LoraNames;
                    break;
            }
        }

        return new ComfyUiObjectInfoResources(
            checkpointModels,
            diffusionModels,
            samplers,
            schedulers,
            vaes,
            textEncoders,
            upscalerModels,
            loraNames);
    }

    private static async Task<ComfyUiObjectInfoResources?> fetchNodeObjectInfoAsync(
        HttpClient httpClient,
        string nodeClass,
        CancellationTokenSource batchCts,
        Action requestFallback,
        CancellationToken callerToken)
    {
        try
        {
            var endpoint = ComfyUiResourceHelper.BuildNodeObjectInfoEndpoint(nodeClass);
            using var response = await httpClient.GetAsync(endpoint, HttpCompletionOption.ResponseHeadersRead, batchCts.Token);

            if (response.StatusCode is HttpStatusCode.NotFound
                or HttpStatusCode.MethodNotAllowed
                or HttpStatusCode.NotImplemented)
            {
                requestFallback();
                batchCts.Cancel();
                return null;
            }

            if (!response.IsSuccessStatusCode)
            {
                await throwObjectInfoHttpErrorAsync(response, batchCts.Token);
            }

            await using var stream = await response.Content.ReadAsStreamAsync(batchCts.Token);
            using var document = await JsonDocument.ParseAsync(stream, cancellationToken: batchCts.Token);
            return ComfyUiResourceHelper.ParseObjectInfo(document.RootElement);
        }
        catch (OperationCanceledException) when (!callerToken.IsCancellationRequested && batchCts.IsCancellationRequested)
        {
            return null;
        }
    }

    private static async Task<ComfyUiObjectInfoResources> fetchFullObjectInfoAsync(
        HttpClient httpClient,
        CancellationToken cancellationToken)
    {
        using var response = await httpClient.GetAsync("/api/object_info", HttpCompletionOption.ResponseHeadersRead, cancellationToken);

        if (!response.IsSuccessStatusCode)
        {
            await throwObjectInfoHttpErrorAsync(response, cancellationToken);
        }

        await using var stream = await response.Content.ReadAsStreamAsync(cancellationToken);
        using var document = await JsonDocument.ParseAsync(stream, cancellationToken: cancellationToken);
        return ComfyUiResourceHelper.ParseObjectInfo(document.RootElement);
    }

    private static async Task throwObjectInfoHttpErrorAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
        var content = await response.Content.ReadAsStringAsync(cancellationToken);
        var serverMessage = ComfyUiResourceHelper.TryExtractErrorMessage(content);
        var errorMessage = !string.IsNullOrEmpty(serverMessage)
            ? $"ComfyUI Error: {serverMessage}"
            : $"Failed to get object info ({(int)response.StatusCode}). Response: {content}";

        throw new Exception(errorMessage);
    }

    public async Task<BackendConnectionTestResult> TestConnectionAsync(
        BackendConnectionSettings settings,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(settings);

        Uri baseUri;
        if (UsesComfyCloudApiKey)
        {
            if (string.IsNullOrWhiteSpace(settings.ComfyCloudApiKey))
            {
                return BackendConnectionTestResult.Failure("Comfy Cloud API key is required.");
            }

            if (!BackendConnectionHelper.TryValidateApiKey(settings.ComfyCloudApiKey, out var apiKeyError))
            {
                return BackendConnectionTestResult.Failure(apiKeyError ?? "Invalid Comfy Cloud API key.");
            }

            baseUri = new Uri(Constants.BackendUrls.ComfyCloud);
        }
        else
        {
            if (!BackendConnectionHelper.TryValidateServerUrl(settings.ServerUrl, out var parsedUri, out var urlError))
            {
                return BackendConnectionTestResult.Failure(urlError ?? "Invalid server URL.");
            }

            if (!BackendConnectionHelper.TryValidateCustomAuthHeader(settings.AuthHeaderName, settings.AuthHeaderValue, out var authError))
            {
                return BackendConnectionTestResult.Failure(authError ?? "Invalid auth header settings.");
            }

            baseUri = parsedUri!;
        }

        using var client = _httpClientFactory.CreateClient(BackendConnectionHelper.ConnectionTestHttpClientName);
        BackendConnectionHelper.ConfigureComfyClientHeaders(client, UsesComfyCloudApiKey, settings);

        var timeout = UsesComfyCloudApiKey ? TimeSpan.FromSeconds(10) : TimeSpan.FromSeconds(5);

        return await BackendConnectionHelper.ProbeConnectionAsync(
            client,
            baseUri,
            "api/system_stats",
            "api/object_info",
            Name,
            UsesComfyCloudApiKey,
            timeout,
            cancellationToken);
    }

    public async Task<bool> CheckServerAsync(CancellationToken cancellationToken = default)
    {
        if (_httpClient == null || _client == null) return false;

        try
        {
            // Use Kiota client to check system stats
            await _client.Api.System_stats.GetAsync(cancellationToken: cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public async IAsyncEnumerable<ApiResponse> SubmitImageRequestAsync(PromptSettings settings, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken = default)
    {
        if (!Initialized || _httpClient == null || _client == null || _baseUrl == null)
            throw new InvalidOperationException("ComfyUiService not initialized");

        var isDirectSourceRequest = IsDirectSourceRequest(settings);
        if (settings.EnableUpscaling)
        {
            ResolveUpscaler(settings);
        }

        if (!isDirectSourceRequest)
        {
            ResolveModelResources(settings);
            ResolveSamplingSettings(settings);
        }

        List<string> diffusionModelsSnapshot;
        lock (_resourcesSync)
        {
            diffusionModelsSnapshot = _diffusionModels;
        }

        string? imageFilename = null;
        string? maskFilename = null;
        string mode = "txt2img";

        // 1. Upload Init Image (and Mask in parallel when present)
        if (!string.IsNullOrWhiteSpace(settings.InitImage))
        {
            if (!isDirectSourceRequest && !string.IsNullOrWhiteSpace(settings.Mask))
            {
                mode = "inpaint";
                var imageUploadTask = UploadImageAsync(settings.InitImage, cancellationToken);
                var maskUploadTask = UploadImageAsync(settings.Mask, cancellationToken, settings.MaskBlur);
                await Task.WhenAll(imageUploadTask, maskUploadTask);
                imageFilename = imageUploadTask.Result;
                maskFilename = maskUploadTask.Result;
            }
            else
            {
                mode = "img2img";
                imageFilename = await UploadImageAsync(settings.InitImage, cancellationToken);
            }
        }

        // 2. Connect to WebSocket once and reuse across sequential batches
        var batchCount = isDirectSourceRequest ? 1 : Math.Max(1, settings.BatchCount);
        var clientId = Guid.NewGuid().ToString();
        await using var wsClient = new ComfyUiWebSocketClient(_baseUrl, clientId, _apiKey, _authHeaderName, _authHeaderValue);
        await wsClient.ConnectAsync(cancellationToken);

        var allImageBytes = new List<byte[]>();
        var allSeeds = new List<long>();
        var isInterrupted = false;

        // 3. Submit and monitor each sequential batch iteration
        for (var batchIndex = 0; batchIndex < batchCount; batchIndex++)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var iterationSettings = settings.Clone();
            if (!isDirectSourceRequest)
            {
                iterationSettings.Seed = ComfyUiWebSocketHelper.GetBatchIterationSeed(settings.Seed, batchIndex);
            }

            Dictionary<string, object> workflow;
            long seed;
            if (mode == "inpaint" && imageFilename != null && maskFilename != null)
            {
                (workflow, seed) = ComfyUiWorkflowBuilder.BuildInpaintingWorkflow(
                    iterationSettings,
                    imageFilename,
                    maskFilename,
                    diffusionModelsSnapshot);
            }
            else if (mode == "img2img" && imageFilename != null)
            {
                (workflow, seed) = ComfyUiWorkflowBuilder.BuildImageToImageWorkflow(
                    iterationSettings,
                    imageFilename,
                    diffusionModelsSnapshot);
            }
            else
            {
                (workflow, seed) = ComfyUiWorkflowBuilder.BuildTextToImageWorkflow(iterationSettings, diffusionModelsSnapshot);
            }

            var promptRequest = new PromptRequest
            {
                Prompt = new PromptRequest_prompt
                {
                    AdditionalData = workflow
                },
                AdditionalData = new Dictionary<string, object>
                {
                    { "client_id", clientId }
                }
            };

            string? promptId = null;
            try
            {
                var response = await _client.Api.Prompt.PostAsync(promptRequest, cancellationToken: cancellationToken);
                promptId = response?.PromptId?.ToString();
            }
            catch (Microsoft.Kiota.Abstractions.ApiException apiEx)
            {
                var errorContent = "ComfyUI API Error";
                if (apiEx.ResponseStatusCode == 400)
                {
                    errorContent = $"Invalid Workflow (400): {apiEx.Message}";
                }
                throw new Exception(errorContent, apiEx);
            }
            catch (Exception ex)
            {
                Debug.WriteLine($"Failed to submit workflow: {ex.Message}");
                throw new Exception($"Failed to submit workflow: {ex.Message}", ex);
            }

            if (string.IsNullOrEmpty(promptId))
            {
                throw new Exception("Failed to submit workflow: No prompt_id returned.");
            }

            // Note: We cannot use try-catch around yield return. Exceptions will bubble up to caller.
            var receivedBatchFinalResponse = false;

            await foreach (var progress in wsClient.ListenForPromptAsync(promptId, cancellationToken))
            {
                if (progress.ResponseObject is ProgressResponse progResponse)
                {
                    if (progResponse.IsInterrupted)
                    {
                        isInterrupted = true;
                        yield return progress;
                    }
                    else
                    {
                        var scaledProgress = ComfyUiWebSocketHelper.ScaleBatchProgress(batchIndex, batchCount, progResponse.Progress);
                        progResponse.Progress = scaledProgress;
                        progress.Progress = scaledProgress;
                        yield return progress;
                    }
                }
                else if (progress.ResponseObject is ComfyUiExecutionOutput executionOutput)
                {
                    receivedBatchFinalResponse = true;

                    var downloadedImages = await downloadBatchImagesAsync(executionOutput.Images, cancellationToken);
                    foreach (var bytes in downloadedImages)
                    {
                        if (bytes != null)
                        {
                            allImageBytes.Add(bytes);
                            allSeeds.Add(seed);
                        }
                    }
                }
            }

            if (!receivedBatchFinalResponse && !isInterrupted && !cancellationToken.IsCancellationRequested)
            {
                throw new Exception("Connection closed unexpectedly before generation completed.");
            }

            if (isInterrupted || cancellationToken.IsCancellationRequested)
            {
                break;
            }

            if (batchIndex < batchCount - 1)
            {
                var nextBatchProgress = ComfyUiWebSocketHelper.ScaleBatchProgress(batchIndex + 1, batchCount, 0.0);
                yield return new ApiResponse
                {
                    ResponseObject = new ProgressResponse { Progress = nextBatchProgress },
                    Progress = nextBatchProgress
                };
            }
        }

        if (cancellationToken.IsCancellationRequested && allImageBytes.Count == 0)
        {
            cancellationToken.ThrowIfCancellationRequested();
        }

        if (!isInterrupted || allImageBytes.Count > 0)
        {
            yield return new ApiResponse
            {
                ResponseObject = new GenerationResponse
                {
                    ImageBytes = allImageBytes,
                    Seeds = allSeeds
                },
                Progress = 1.0
            };
        }
    }

    private void ResolveUpscaler(PromptSettings settings)
    {
        if (string.IsNullOrWhiteSpace(settings.Upscaler))
        {
            throw new InvalidOperationException(
                "ComfyUI upscaling is enabled, but no upscaler model is selected. Select an upscaler before submitting.");
        }

        List<string> upscalers;
        lock (_resourcesSync)
        {
            upscalers = _upscalerModels;
        }

        var requestedUpscaler = settings.Upscaler;
        var resolvedUpscaler = ComfyUiResourceHelper.FindUpscalerModelName(upscalers, requestedUpscaler);
        if (resolvedUpscaler == null)
        {
            throw new InvalidOperationException(
                $"ComfyUI upscaler '{requestedUpscaler}' is not available. Refresh resources and verify the model is installed under the ComfyUI upscale_models folder or server configuration.");
        }

        settings.Upscaler = resolvedUpscaler;
    }

    private static bool IsDirectSourceRequest(PromptSettings settings)
    {
        return !string.IsNullOrWhiteSpace(settings.InitImage) && settings.DenoisingStrength <= 0;
    }

    private void ResolveModelResources(PromptSettings settings)
    {
        if (settings.ModelType is ModelType.SD15 or ModelType.SDXL)
        {
            settings.Vae = null;
            settings.TextEncoder = null;
            settings.TextEncoderSecondary = null;
            return;
        }

        List<string> vaes;
        List<string> textEncoders;
        List<string> checkpointModels;
        List<string> diffusionModels;
        lock (_resourcesSync)
        {
            vaes = _vaes;
            textEncoders = _textEncoders;
            checkpointModels = _checkpointModels;
            diffusionModels = _diffusionModels;
        }

        switch (settings.ModelType)
        {
            case ModelType.Krea2Turbo:
            case ModelType.Krea2Raw:
                ResolveKreaResources(settings, vaes, textEncoders, diffusionModels);
                return;
            case ModelType.ZImageTurbo:
                ResolveZImageResources(settings, vaes, textEncoders, checkpointModels, diffusionModels);
                return;
            case ModelType.Flux:
                ResolveFluxResources(settings, vaes, textEncoders, checkpointModels, diffusionModels);
                return;
        }

        if (HasConcreteResource(settings.Vae))
        {
            settings.Vae = ModelResourceHelper.FindMatch(vaes, settings.Vae)
                ?? throw new InvalidOperationException($"ComfyUI does not expose the selected VAE '{settings.Vae}'.");
        }
    }

    private void ResolveSamplingSettings(PromptSettings settings)
    {
        Dictionary<string, string> samplers;
        List<string> schedulers;
        lock (_resourcesSync)
        {
            samplers = _samplers;
            schedulers = _schedulers;
        }

        if (samplers.Count > 0)
        {
            settings.Sampler = ComfyUiSamplingHelper.FindSampler(samplers.Keys, settings.Sampler)
                ?? samplers.Keys.First();
        }
        else if (string.IsNullOrWhiteSpace(settings.Sampler))
        {
            settings.Sampler = "euler";
        }

        if (schedulers.Count > 0)
        {
            settings.Scheduler = ComfyUiSamplingHelper.FindScheduler(schedulers, settings.Scheduler)
                ?? schedulers.First();
        }
        else if (string.IsNullOrWhiteSpace(settings.Scheduler))
        {
            settings.Scheduler = "normal";
        }
    }

    private static void ResolveKreaResources(
        PromptSettings settings,
        List<string> vaes,
        List<string> textEncoders,
        List<string> diffusionModels)
    {
        EnsureStandaloneModelIfNeeded(settings, diffusionModels);

        var textEncoder = ModelResourceHelper.FindMatch(textEncoders, settings.TextEncoder);
        if (!ModelResourceHelper.IsKreaTextEncoder(textEncoder))
        {
            textEncoder = textEncoders.FirstOrDefault(ModelResourceHelper.IsKreaTextEncoder);
        }

        if (textEncoder == null)
        {
            throw new InvalidOperationException(
                "ComfyUI has no compatible Krea text encoder. Refresh the server resources and select a Qwen3-VL 4B encoder.");
        }

        var vae = vaes.FirstOrDefault(value =>
            string.Equals(value, "qwen_image_vae.safetensors", StringComparison.OrdinalIgnoreCase));
        if (vae == null)
        {
            throw new InvalidOperationException(
                "ComfyUI has no compatible Krea VAE. Install qwen_image_vae.safetensors and refresh the server resources.");
        }

        settings.TextEncoder = textEncoder;
        settings.Vae = vae;
    }

    private static void ResolveZImageResources(
        PromptSettings settings,
        List<string> vaes,
        List<string> textEncoders,
        List<string> checkpointModels,
        List<string> diffusionModels)
    {
        EnsureModelIsAvailable(settings, checkpointModels, diffusionModels);

        settings.TextEncoder = textEncoders.FirstOrDefault(ModelResourceHelper.IsZImageTextEncoder)
            ?? throw new InvalidOperationException(
                "ComfyUI has no compatible Z-Image Qwen3 4B text encoder. Refresh the server resources and select one.");
        settings.Vae = ModelResourceHelper.FindMatch(vaes, "ae.safetensors")
            ?? ModelResourceHelper.FindMatch(vaes, settings.Vae)
            ?? throw new InvalidOperationException(
                "ComfyUI has no compatible Z-Image VAE. Refresh the server resources and select ae.safetensors.");
    }

    private static void ResolveFluxResources(
        PromptSettings settings,
        List<string> vaes,
        List<string> textEncoders,
        List<string> checkpointModels,
        List<string> diffusionModels)
    {
        EnsureModelIsAvailable(settings, checkpointModels, diffusionModels);

        var profile = GenerationProfile.GetDefault(ModelType.Flux);

        var primaryTextEncoder = ModelResourceHelper.FindMatch(textEncoders, settings.TextEncoder);
        if (!ModelResourceHelper.IsFluxT5TextEncoder(primaryTextEncoder))
        {
            primaryTextEncoder = ModelResourceHelper.FindMatch(textEncoders, "t5xxl");
        }

        var secondaryTextEncoder = ModelResourceHelper.FindMatch(textEncoders, settings.TextEncoderSecondary);
        if (!ModelResourceHelper.IsFluxClipLTextEncoder(secondaryTextEncoder))
        {
            secondaryTextEncoder = ModelResourceHelper.FindMatch(textEncoders, profile.DefaultTextEncoderSecondary);
        }

        settings.TextEncoder = primaryTextEncoder
            ?? throw new InvalidOperationException(
                "ComfyUI has no compatible Flux T5 text encoder. Refresh the server resources and select one.");
        settings.TextEncoderSecondary = secondaryTextEncoder
            ?? throw new InvalidOperationException(
                "ComfyUI has no compatible Flux CLIP-L text encoder. Refresh the server resources and select one.");
        settings.Vae = ModelResourceHelper.FindMatch(vaes, "ae.safetensors")
            ?? throw new InvalidOperationException(
                "ComfyUI has no compatible Flux VAE. Refresh the server resources and select one.");
    }

    private static void EnsureStandaloneModelIfNeeded(PromptSettings settings, List<string> diffusionModels)
    {
        if (settings.ModelType is ModelType.Krea2Turbo or ModelType.Krea2Raw &&
            IsStandaloneKreaModel(settings.Model?.Key))
        {
            EnsureStandaloneModel(settings, diffusionModels);
        }
    }

    private static void EnsureModelIsAvailable(
        PromptSettings settings,
        List<string> checkpointModels,
        List<string> diffusionModels)
    {
        var modelKey = settings.Model?.Key;
        if (diffusionModels.Any(model => string.Equals(model, modelKey, StringComparison.OrdinalIgnoreCase)) ||
            checkpointModels.Any(model => string.Equals(model, modelKey, StringComparison.OrdinalIgnoreCase)))
        {
            return;
        }

        throw new InvalidOperationException(
            $"ComfyUI does not expose '{modelKey}' as a checkpoint or diffusion model. Refresh the server resources and verify the model path configuration.");
    }

    private static void EnsureStandaloneModel(PromptSettings settings, List<string> diffusionModels)
    {
        var modelKey = settings.Model?.Key;
        var diffusionModel = diffusionModels.FirstOrDefault(model =>
            string.Equals(model, modelKey, StringComparison.OrdinalIgnoreCase));

        if (diffusionModel == null)
        {
            throw new InvalidOperationException(
                $"ComfyUI does not expose '{modelKey}' through UNETLoader. Register the model under diffusion_models and refresh resources.");
        }

        settings.Model!.Key = diffusionModel;
    }

    private static bool IsStandaloneKreaModel(string? modelKey)
    {
        return !string.IsNullOrWhiteSpace(modelKey) &&
            (modelKey.Contains("krea2_turbo_", StringComparison.OrdinalIgnoreCase) ||
             modelKey.Contains("krea2turbo_", StringComparison.OrdinalIgnoreCase) ||
             modelKey.Contains("krea2_raw_", StringComparison.OrdinalIgnoreCase) ||
             modelKey.Contains("krea2raw_", StringComparison.OrdinalIgnoreCase));
    }

    private static bool HasConcreteResource(string? resource)
    {
        return !string.IsNullOrWhiteSpace(resource) &&
            !string.Equals(resource, "Automatic", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(resource, "None", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<string> UploadImageAsync(string base64Image, CancellationToken cancellationToken, int? maskBlurRadius = null)
    {
        string extension = "png";
        string mimeType = "image/png";

        // Handle data URI scheme
        if (base64Image.StartsWith("data:"))
        {
            var metaEnd = base64Image.IndexOf(";base64,");
            if (metaEnd > 0)
            {
                var mime = base64Image.Substring(5, metaEnd - 5);
                if (mime == "image/jpeg" || mime == "image/jpg")
                {
                    extension = "jpg";
                    mimeType = "image/jpeg";
                }
                else if (mime == "image/webp")
                {
                    extension = "webp";
                    mimeType = "image/webp";
                }

                base64Image = base64Image.Substring(metaEnd + 8);
            }
            else if (base64Image.Contains(","))
            {
                // Fallback for malformed data headers
                base64Image = base64Image.Substring(base64Image.IndexOf(",") + 1);
            }
        }

        byte[] bytes;
        try
        {
            bytes = Convert.FromBase64String(base64Image);
        }
        catch (FormatException ex)
        {
            Debug.WriteLine($"Invalid Base64 image data: {ex.Message}");
            throw new Exception("Invalid Base64 image data.");
        }

        if (maskBlurRadius is > 0)
        {
            var softenedMaskBytes = await GetSoftMaskBytesAsync(
                bytes,
                maskBlurRadius.Value,
                cancellationToken);
            if (softenedMaskBytes != null)
            {
                bytes = softenedMaskBytes;
                extension = "png";
                mimeType = "image/png";
            }
        }

        using var content = new MultipartFormDataContent();
        using var imageContent = new ByteArrayContent(bytes);
        using var typeContent = new StringContent("input");
        imageContent.Headers.ContentType = new MediaTypeHeaderValue(mimeType);

        // API expects "image" field
        var filename = $"upload_{Guid.NewGuid()}.{extension}";
        content.Add(imageContent, "image", filename);
        // ComfyUI's upload endpoint accepts input/temp/output directories; the workflow
        // determines whether an uploaded image is used as a source image or a mask.
        content.Add(typeContent, "type");

        using var uploadResponse = await _httpClient!.PostAsync("/api/upload/image", content, cancellationToken);

        if (!uploadResponse.IsSuccessStatusCode)
        {
            throw new Exception($"Image upload failed: {uploadResponse.ReasonPhrase}");
        }

        var json = await uploadResponse.Content.ReadAsStringAsync(cancellationToken);
        return ComfyUiResourceHelper.TryExtractUploadedImageName(json)
            ?? throw new Exception("Upload failed: no filename returned");
    }

    private async Task<byte[]?> GetSoftMaskBytesAsync(
        byte[] imageBytes,
        int blurRadius,
        CancellationToken cancellationToken)
    {
        var imageHash = SHA256.HashData(imageBytes);

        lock (_softMaskCacheSync)
        {
            if (_softMaskCacheHash != null &&
                _softMaskCacheBlurRadius == blurRadius &&
                _softMaskCacheHash.AsSpan().SequenceEqual(imageHash))
            {
                return _softMaskCacheBytes;
            }
        }

        await _softMaskProcessingGate.WaitAsync(cancellationToken);
        try
        {
            lock (_softMaskCacheSync)
            {
                if (_softMaskCacheHash != null &&
                    _softMaskCacheBlurRadius == blurRadius &&
                    _softMaskCacheHash.AsSpan().SequenceEqual(imageHash))
                {
                    return _softMaskCacheBytes;
                }
            }

            var softenedMaskBytes = await Task.Run(
                () => ComfyUiMaskHelper.CreateSoftMaskPng(imageBytes, blurRadius),
                cancellationToken);

            if (softenedMaskBytes != null)
            {
                lock (_softMaskCacheSync)
                {
                    _softMaskCacheHash = imageHash;
                    _softMaskCacheBlurRadius = blurRadius;
                    _softMaskCacheBytes = softenedMaskBytes;
                }
            }

            return softenedMaskBytes;
        }
        finally
        {
            _softMaskProcessingGate.Release();
        }
    }

    private async Task<byte[]?[]> downloadBatchImagesAsync(
        IReadOnlyList<ComfyUiOutputImage> outputImages,
        CancellationToken cancellationToken)
    {
        if (outputImages.Count == 0)
        {
            return Array.Empty<byte[]?>();
        }

        if (outputImages.Count == 1)
        {
            return [await DownloadImageBytesAsync(outputImages[0], cancellationToken)];
        }

        using var semaphore = outputImages.Count > MaxConcurrentOutputDownloads
            ? new SemaphoreSlim(MaxConcurrentOutputDownloads, MaxConcurrentOutputDownloads)
            : null;

        var tasks = outputImages.Select(async outputImage =>
        {
            if (semaphore != null)
            {
                await semaphore.WaitAsync(cancellationToken);
            }

            try
            {
                return await DownloadImageBytesAsync(outputImage, cancellationToken);
            }
            finally
            {
                semaphore?.Release();
            }
        });

        return await Task.WhenAll(tasks);
    }

    private async Task<byte[]?> DownloadImageBytesAsync(ComfyUiOutputImage outputImage, CancellationToken cancellationToken)
    {
        try
        {
            var endpoint = ComfyUiResourceHelper.BuildViewImageEndpoint(outputImage);
            using var response = await _httpClient!.GetAsync(endpoint, cancellationToken);

            if (response.IsSuccessStatusCode)
            {
                return await response.Content.ReadAsByteArrayAsync(cancellationToken);
            }

            Console.WriteLine($"Image download failed for {outputImage.Filename}: {response.ReasonPhrase}");
            return null;
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            Debug.WriteLine($"Failed to download image: {outputImage.Filename}, {ex.Message}");
            Console.WriteLine($"Failed to download image: {outputImage.Filename}, {ex.Message}");
            return null; // Return null to skip this image but continue processing if others succeeded
        }
    }

    public async Task<byte[]> GetImageBytesAsync(string url, CancellationToken cancellationToken = default)
    {
        // If url is base64
        if (!url.StartsWith("http") && !url.StartsWith("/"))
        {
            return Convert.FromBase64String(url);
        }

        if (url.StartsWith("/") && _httpClient != null)
        {
            return await _httpClient.GetByteArrayAsync(url, cancellationToken);
        }

        using var client = _httpClientFactory.CreateClient();
        return await client.GetByteArrayAsync(url, cancellationToken);
    }

    public async Task<PromptSettings?> GetImageInfoAsync(string base64EncodedImage, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(base64EncodedImage)) return null;

        try
        {
            var base64Data = base64EncodedImage.Contains(',')
                ? base64EncodedImage.Split(',')[1]
                : base64EncodedImage;
            
            var bytes = Convert.FromBase64String(base64Data);
            using var stream = new MemoryStream(bytes);
            return await GetImageInfoAsync(stream, cancellationToken);
        }
        catch
        {
            return null;
        }
    }

    public async Task<PromptSettings?> GetImageInfoAsync(Stream imageStream, CancellationToken cancellationToken = default)
    {
        if (imageStream == null)
        {
            return null;
        }

        try
        {
            if (imageStream.CanSeek)
            {
                imageStream.Position = 0;
            }

            return await PngMetadataHelper.ReadSettingsFromStreamAsync(imageStream);
        }
        catch
        {
            return null;
        }
    }
    
    // Resource Getters
    public Task<Dictionary<string, string>> GetSamplersAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            return Task.FromResult(new Dictionary<string, string>(_samplers));
        }
    }

    public Task<List<string>> GetSchedulersAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            return Task.FromResult(new List<string>(_schedulers));
        }
    }

    public Task<List<string>> GetVaesAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            return Task.FromResult(new List<string>(_vaes));
        }
    }

    public Task<List<string>> GetTextEncodersAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            return Task.FromResult(new List<string>(_textEncoders));
        }
    }

    public Task<List<IModelViewModel>> GetModelsAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            var snapshot = _models
                .Select(m => (IModelViewModel)new ModelViewModel
                {
                    DisplayName = m.DisplayName,
                    Key = m.Key,
                    DetectedModelType = m.DetectedModelType
                })
                .ToList();

            return Task.FromResult(snapshot);
        }
    }

    public Task<List<ILoraViewModel>> GetLorasAsync(CancellationToken cancellationToken = default)
    {
        lock (_loraMetadataSync)
        {
            var snapshot = _loras
                .Select(l => (ILoraViewModel)new LoraViewModel
                {
                    Name = l.Name,
                    Alias = l.Alias,
                    BaseModel = l.BaseModel
                })
                .ToList();

            return Task.FromResult(snapshot);
        }
    }

    private void resetLoraMetadataState()
    {
        CancellationTokenSource? previousCts;

        lock (_loraMetadataSync)
        {
            _loraSnapshotVersion++;
            previousCts = _loraMetadataCts;
            _loraMetadataCts = null;
            _loras = new List<CachedLora>();
            _cachedLoraBaseModels.Clear();
            _cachedLoraServerUrl = null;
        }

        cancelCtsSafely(previousCts);
    }

    private void cancelLoraMetadataPrefetch()
    {
        CancellationTokenSource? previousCts;

        lock (_loraMetadataSync)
        {
            _loraSnapshotVersion++;
            previousCts = _loraMetadataCts;
            _loraMetadataCts = null;
        }

        cancelCtsSafely(previousCts);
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
            // Background prefetch already completed and disposed the CTS.
        }
    }

    private void scheduleLoraMetadataPrefetch(List<string> discoveredLoraNames)
    {
        var refreshedLoras = new List<CachedLora>(discoveredLoraNames.Count);
        var uncachedLoras = new List<(int Index, string Name)>();
        var currentNames = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, LoraBaseModel>? prunedCacheSnapshot = null;
        CancellationTokenSource? previousCts;
        CancellationTokenSource? newCts = null;
        CancellationToken snapshotToken = default;
        HttpClient? httpClient = null;
        string? serverUrl;
        int snapshotVersion;
        bool cachePruned;

        lock (_loraMetadataSync)
        {
            for (var i = 0; i < discoveredLoraNames.Count; i++)
            {
                var name = discoveredLoraNames[i];
                currentNames.Add(name);

                LoraBaseModel initialBaseModel;
                if (_cachedLoraBaseModels.TryGetValue(name, out var cachedBaseModel))
                {
                    initialBaseModel = cachedBaseModel;
                }
                else
                {
                    initialBaseModel = LoraBaseModelHelper.DetectFromPathOrName(name);
                    if (!string.IsNullOrWhiteSpace(name))
                    {
                        uncachedLoras.Add((i, name));
                    }
                }

                refreshedLoras.Add(new CachedLora
                {
                    Name = name,
                    Alias = name,
                    BaseModel = initialBaseModel
                });
            }

            var removedKeys = _cachedLoraBaseModels.Keys
                .Where(key => !currentNames.Contains(key))
                .ToList();
            cachePruned = removedKeys.Count > 0;
            foreach (var removedKey in removedKeys)
            {
                _cachedLoraBaseModels.Remove(removedKey);
            }

            _loraSnapshotVersion++;
            snapshotVersion = _loraSnapshotVersion;
            previousCts = _loraMetadataCts;
            _loraMetadataCts = null;
            _loras = refreshedLoras;
            serverUrl = _cachedLoraServerUrl ?? _baseUrl;

            if (SupportsLoraMetadataEndpoint && uncachedLoras.Count > 0 && _httpClient != null)
            {
                newCts = new CancellationTokenSource();
                snapshotToken = newCts.Token;
                _loraMetadataCts = newCts;
                httpClient = _httpClient;
            }
            else if (cachePruned && !string.IsNullOrWhiteSpace(serverUrl))
            {
                prunedCacheSnapshot = new Dictionary<string, LoraBaseModel>(_cachedLoraBaseModels, StringComparer.OrdinalIgnoreCase);
            }
        }

        cancelCtsSafely(previousCts);

        if (newCts != null && httpClient != null)
        {
            _ = prefetchLoraMetadataAsync(httpClient, serverUrl, uncachedLoras, snapshotVersion, cachePruned, newCts, snapshotToken);
        }
        else if (prunedCacheSnapshot != null && !string.IsNullOrWhiteSpace(serverUrl))
        {
            _ = saveLoraMetadataCacheSafelyAsync(serverUrl, prunedCacheSnapshot);
        }
    }

    private async Task prefetchLoraMetadataAsync(
        HttpClient httpClient,
        string? serverUrl,
        List<(int Index, string Name)> uncachedLoras,
        int snapshotVersion,
        bool cachePruned,
        CancellationTokenSource snapshotCts,
        CancellationToken snapshotToken)
    {
        var resolvedModels = new LoraBaseModel?[uncachedLoras.Count];
        var endpointUnsupported = 0;

        try
        {
            using var semaphore = new SemaphoreSlim(MaxConcurrentLoraMetadataRequests, MaxConcurrentLoraMetadataRequests);
            var tasks = new Task[uncachedLoras.Count];

            for (var i = 0; i < uncachedLoras.Count; i++)
            {
                var resultIndex = i;
                var loraName = uncachedLoras[i].Name;
                tasks[i] = fetchSingleLoraMetadataAsync(
                    httpClient,
                    loraName,
                    resultIndex,
                    resolvedModels,
                    semaphore,
                    snapshotToken,
                    () => Volatile.Read(ref endpointUnsupported) != 0,
                    () => Interlocked.Exchange(ref endpointUnsupported, 1));
            }

            await Task.WhenAll(tasks);
        }
        catch
        {
            // Keep existing fallback classifications when background prefetching fails unexpectedly.
        }
        finally
        {
            var anyBaseModelChanged = false;
            Dictionary<string, LoraBaseModel>? snapshotToPersist = null;

            lock (_loraMetadataSync)
            {
                if (snapshotVersion == _loraSnapshotVersion && !snapshotToken.IsCancellationRequested)
                {
                    var hasResolvedEntries = false;
                    for (var i = 0; i < uncachedLoras.Count; i++)
                    {
                        if (!resolvedModels[i].HasValue)
                        {
                            continue;
                        }

                        var (loraIndex, loraName) = uncachedLoras[i];
                        var resolvedBaseModel = resolvedModels[i]!.Value;
                        _cachedLoraBaseModels[loraName] = resolvedBaseModel;
                        hasResolvedEntries = true;

                        if (loraIndex < _loras.Count &&
                            string.Equals(_loras[loraIndex].Name, loraName, StringComparison.OrdinalIgnoreCase) &&
                            _loras[loraIndex].BaseModel != resolvedBaseModel)
                        {
                            _loras[loraIndex].BaseModel = resolvedBaseModel;
                            anyBaseModelChanged = true;
                        }
                    }

                    if ((hasResolvedEntries || cachePruned) && !string.IsNullOrWhiteSpace(serverUrl))
                    {
                        snapshotToPersist = new Dictionary<string, LoraBaseModel>(_cachedLoraBaseModels, StringComparer.OrdinalIgnoreCase);
                    }
                }

                if (ReferenceEquals(_loraMetadataCts, snapshotCts))
                {
                    _loraMetadataCts = null;
                }
            }

            snapshotCts.Dispose();

            if (snapshotToPersist != null && !string.IsNullOrWhiteSpace(serverUrl))
            {
                await saveLoraMetadataCacheSafelyAsync(serverUrl, snapshotToPersist);
            }

            if (anyBaseModelChanged)
            {
                try
                {
                    WeakReferenceMessenger.Default.Send(new LoraMetadataUpdatedMessage(Name));
                }
                catch
                {
                    // Messenger subscriber exceptions must not fault background prefetching.
                }
            }
        }
    }

    private async Task saveLoraMetadataCacheSafelyAsync(
        string serverUrl,
        IReadOnlyDictionary<string, LoraBaseModel> snapshot)
    {
        try
        {
            await _loraMetadataCacheService.SaveAsync(serverUrl, snapshot);
        }
        catch
        {
            // Cache persistence failures should not disrupt active resource loading.
        }
    }

    private static async Task fetchSingleLoraMetadataAsync(
        HttpClient httpClient,
        string loraName,
        int index,
        LoraBaseModel?[] resolvedModels,
        SemaphoreSlim semaphore,
        CancellationToken snapshotToken,
        Func<bool> isEndpointUnsupported,
        Action markEndpointUnsupported)
    {
        if (string.IsNullOrWhiteSpace(loraName) || isEndpointUnsupported() || snapshotToken.IsCancellationRequested)
        {
            return;
        }

        var acquired = false;
        try
        {
            await semaphore.WaitAsync(snapshotToken);
            acquired = true;

            if (isEndpointUnsupported() || snapshotToken.IsCancellationRequested)
            {
                return;
            }

            using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(snapshotToken);
            requestCts.CancelAfter(LoraMetadataRequestTimeout);

            var endpoint = ComfyUiResourceHelper.BuildLoraMetadataEndpoint(loraName);
            using var response = await httpClient.GetAsync(endpoint, requestCts.Token);

            if (isUnsupportedMetadataStatus(response.StatusCode))
            {
                markEndpointUnsupported();
                return;
            }

            if (!response.IsSuccessStatusCode)
            {
                return;
            }

            var metadataJson = await response.Content.ReadAsStringAsync(requestCts.Token);
            if (ComfyUiResourceHelper.TryParseLoraBaseModel(metadataJson, loraName, out var baseModel))
            {
                resolvedModels[index] = baseModel;
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or ObjectDisposedException)
        {
            // Keep existing path/filename fallback on per-file errors or cancellation.
        }
        finally
        {
            if (acquired)
            {
                semaphore.Release();
            }
        }
    }

    private static bool isUnsupportedMetadataStatus(HttpStatusCode statusCode)
    {
        return statusCode is HttpStatusCode.Unauthorized
            or HttpStatusCode.Forbidden
            or HttpStatusCode.MethodNotAllowed
            or HttpStatusCode.NotImplemented;
    }

    private void resetModelMetadataState()
    {
        CancellationTokenSource? previousCts;

        lock (_modelMetadataSync)
        {
            _modelSnapshotVersion++;
            previousCts = _modelMetadataCts;
            _modelMetadataCts = null;
            _cachedModelTypes.Clear();
            _modelSources.Clear();
            _cachedModelServerUrl = null;
        }

        cancelCtsSafely(previousCts);
    }

    private void cancelModelMetadataPrefetch()
    {
        CancellationTokenSource? previousCts;

        lock (_modelMetadataSync)
        {
            _modelSnapshotVersion++;
            previousCts = _modelMetadataCts;
            _modelMetadataCts = null;
        }

        cancelCtsSafely(previousCts);
    }

    private (
        List<(string Key, bool IsCheckpoint, bool IsDiffusionModel)> UncachedModels,
        Dictionary<string, ModelType?>? PrunedCacheSnapshot,
        CancellationTokenSource? PreviousCts,
        CancellationTokenSource? NewCts,
        CancellationToken SnapshotToken,
        HttpClient? HttpClient,
        string? ServerUrl,
        int SnapshotVersion,
        bool CachePruned) prepareModelMetadataPrefetch(
        List<IModelViewModel> discoveredModels,
        Dictionary<string, (bool IsCheckpoint, bool IsDiffusionModel)> modelSources)
    {
        var uncachedModels = new List<(string Key, bool IsCheckpoint, bool IsDiffusionModel)>();
        var currentKeys = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        Dictionary<string, ModelType?>? prunedCacheSnapshot = null;
        CancellationTokenSource? previousCts;
        CancellationTokenSource? newCts = null;
        CancellationToken snapshotToken = default;
        HttpClient? httpClient = null;
        string? serverUrl;
        int snapshotVersion;
        bool cachePruned;

        lock (_modelMetadataSync)
        {
            _modelSources = modelSources;

            foreach (var model in discoveredModels)
            {
                var key = model.Key;
                currentKeys.Add(key);

                if (_cachedModelTypes.TryGetValue(key, out var cachedModelType))
                {
                    model.DetectedModelType = cachedModelType;
                }
                else
                {
                    model.DetectedModelType = ModelTypeHelper.TryInferFromModelIdentity(model.Key, model.DisplayName, out var inferred)
                        ? inferred
                        : null;

                    if (!string.IsNullOrWhiteSpace(key))
                    {
                        var source = modelSources.TryGetValue(key, out var entry)
                            ? entry
                            : (IsCheckpoint: true, IsDiffusionModel: false);
                        uncachedModels.Add((key, source.IsCheckpoint, source.IsDiffusionModel));
                    }
                }
            }

            var removedKeys = _cachedModelTypes.Keys
                .Where(key => !currentKeys.Contains(key))
                .ToList();
            cachePruned = removedKeys.Count > 0;
            foreach (var removedKey in removedKeys)
            {
                _cachedModelTypes.Remove(removedKey);
            }

            _modelSnapshotVersion++;
            snapshotVersion = _modelSnapshotVersion;
            previousCts = _modelMetadataCts;
            _modelMetadataCts = null;
            serverUrl = _cachedModelServerUrl ?? _baseUrl;

            if (SupportsModelMetadataEndpoint && uncachedModels.Count > 0 && _httpClient != null)
            {
                newCts = new CancellationTokenSource();
                snapshotToken = newCts.Token;
                _modelMetadataCts = newCts;
                httpClient = _httpClient;
            }
            else if (cachePruned && !string.IsNullOrWhiteSpace(serverUrl))
            {
                prunedCacheSnapshot = new Dictionary<string, ModelType?>(_cachedModelTypes, StringComparer.OrdinalIgnoreCase);
            }
        }

        return (uncachedModels, prunedCacheSnapshot, previousCts, newCts, snapshotToken, httpClient, serverUrl, snapshotVersion, cachePruned);
    }

    private void launchPreparedModelMetadataPrefetch(
        (
            List<(string Key, bool IsCheckpoint, bool IsDiffusionModel)> UncachedModels,
            Dictionary<string, ModelType?>? PrunedCacheSnapshot,
            CancellationTokenSource? PreviousCts,
            CancellationTokenSource? NewCts,
            CancellationToken SnapshotToken,
            HttpClient? HttpClient,
            string? ServerUrl,
            int SnapshotVersion,
            bool CachePruned) plan)
    {
        cancelCtsSafely(plan.PreviousCts);

        if (plan.NewCts != null && plan.HttpClient != null)
        {
            _ = prefetchModelMetadataAsync(
                plan.HttpClient,
                plan.ServerUrl,
                plan.UncachedModels,
                plan.SnapshotVersion,
                plan.CachePruned,
                plan.NewCts,
                plan.SnapshotToken);
        }
        else if (plan.PrunedCacheSnapshot != null && !string.IsNullOrWhiteSpace(plan.ServerUrl))
        {
            _ = saveModelMetadataCacheSafelyAsync(plan.ServerUrl, plan.PrunedCacheSnapshot);
        }
    }

    private async Task prefetchModelMetadataAsync(
        HttpClient httpClient,
        string? serverUrl,
        List<(string Key, bool IsCheckpoint, bool IsDiffusionModel)> uncachedModels,
        int snapshotVersion,
        bool cachePruned,
        CancellationTokenSource snapshotCts,
        CancellationToken snapshotToken)
    {
        var resolvedResults = new (bool HasResolved, ModelType? ModelType)[uncachedModels.Count];
        var endpointUnsupported = 0;

        try
        {
            using var semaphore = new SemaphoreSlim(MaxConcurrentModelMetadataRequests, MaxConcurrentModelMetadataRequests);
            var tasks = new Task[uncachedModels.Count];

            for (var i = 0; i < uncachedModels.Count; i++)
            {
                var resultIndex = i;
                var modelEntry = uncachedModels[i];
                tasks[i] = fetchSingleModelMetadataAsync(
                    httpClient,
                    modelEntry.Key,
                    modelEntry.IsCheckpoint,
                    modelEntry.IsDiffusionModel,
                    resultIndex,
                    resolvedResults,
                    semaphore,
                    snapshotToken,
                    () => Volatile.Read(ref endpointUnsupported) != 0,
                    () => Interlocked.Exchange(ref endpointUnsupported, 1));
            }

            await Task.WhenAll(tasks);
        }
        catch
        {
            // Keep existing fallback classifications when background prefetching fails unexpectedly.
        }
        finally
        {
            var updatedTypes = new List<(string Key, ModelType? ModelType)>();
            Dictionary<string, ModelType?>? snapshotToPersist = null;

            lock (_modelMetadataSync)
            {
                if (snapshotVersion == _modelSnapshotVersion && !snapshotToken.IsCancellationRequested)
                {
                    var hasResolvedEntries = false;
                    for (var i = 0; i < uncachedModels.Count; i++)
                    {
                        if (!resolvedResults[i].HasResolved)
                        {
                            continue;
                        }

                        var modelKey = uncachedModels[i].Key;
                        var resolvedType = resolvedResults[i].ModelType;
                        _cachedModelTypes[modelKey] = resolvedType;
                        updatedTypes.Add((modelKey, resolvedType));
                        hasResolvedEntries = true;
                    }

                    if ((hasResolvedEntries || cachePruned) && !string.IsNullOrWhiteSpace(serverUrl))
                    {
                        snapshotToPersist = new Dictionary<string, ModelType?>(_cachedModelTypes, StringComparer.OrdinalIgnoreCase);
                    }
                }

                if (ReferenceEquals(_modelMetadataCts, snapshotCts))
                {
                    _modelMetadataCts = null;
                }
            }

            snapshotCts.Dispose();

            var anyModelTypeChanged = false;
            if (updatedTypes.Count > 0)
            {
                lock (_resourcesSync)
                {
                    foreach (var (modelKey, resolvedType) in updatedTypes)
                    {
                        var existing = _models.FirstOrDefault(m => string.Equals(m.Key, modelKey, StringComparison.OrdinalIgnoreCase));
                        if (existing != null && existing.DetectedModelType != resolvedType)
                        {
                            existing.DetectedModelType = resolvedType;
                            anyModelTypeChanged = true;
                        }
                    }
                }
            }

            if (snapshotToPersist != null && !string.IsNullOrWhiteSpace(serverUrl))
            {
                await saveModelMetadataCacheSafelyAsync(serverUrl, snapshotToPersist);
            }

            if (anyModelTypeChanged)
            {
                try
                {
                    WeakReferenceMessenger.Default.Send(new ModelMetadataUpdatedMessage(Name));
                }
                catch
                {
                    // Messenger subscriber exceptions must not fault background prefetching.
                }
            }
        }
    }

    private async Task saveModelMetadataCacheSafelyAsync(
        string serverUrl,
        IReadOnlyDictionary<string, ModelType?> snapshot)
    {
        try
        {
            await _modelMetadataCacheService.SaveAsync(serverUrl, snapshot);
        }
        catch
        {
            // Cache persistence failures should not disrupt active resource loading.
        }
    }

    private static async Task fetchSingleModelMetadataAsync(
        HttpClient httpClient,
        string modelKey,
        bool isCheckpoint,
        bool isDiffusionModel,
        int index,
        (bool HasResolved, ModelType? ModelType)[] resolvedResults,
        SemaphoreSlim semaphore,
        CancellationToken snapshotToken,
        Func<bool> isEndpointUnsupported,
        Action markEndpointUnsupported)
    {
        if (string.IsNullOrWhiteSpace(modelKey) || isEndpointUnsupported() || snapshotToken.IsCancellationRequested)
        {
            return;
        }

        var acquired = false;
        try
        {
            await semaphore.WaitAsync(snapshotToken);
            acquired = true;

            if (isEndpointUnsupported() || snapshotToken.IsCancellationRequested)
            {
                return;
            }

            var outcome = await queryModelMetadataAsync(httpClient, modelKey, isCheckpoint, isDiffusionModel, snapshotToken);
            if (outcome.EndpointUnsupported)
            {
                markEndpointUnsupported();
                return;
            }

            if (outcome.HasResolved)
            {
                resolvedResults[index] = (true, outcome.ModelType);
            }
        }
        catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or ObjectDisposedException)
        {
            // Keep existing filename fallback on per-file errors or cancellation.
        }
        finally
        {
            if (acquired)
            {
                semaphore.Release();
            }
        }
    }

    private static async Task<(bool HasResolved, ModelType? ModelType, bool EndpointUnsupported)> queryModelMetadataAsync(
        HttpClient httpClient,
        string modelKey,
        bool isCheckpoint,
        bool isDiffusionModel,
        CancellationToken cancellationToken)
    {
        var folders = new List<string>(2);
        if (isCheckpoint)
        {
            folders.Add("checkpoints");
        }

        if (isDiffusionModel)
        {
            folders.Add("diffusion_models");
        }

        if (folders.Count == 0)
        {
            folders.Add("checkpoints");
        }

        var sawNotFound = false;

        foreach (var folder in folders)
        {
            using var requestCts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            requestCts.CancelAfter(ModelMetadataRequestTimeout);

            var endpoint = ComfyUiResourceHelper.BuildModelMetadataEndpoint(folder, modelKey);
            using var response = await httpClient.GetAsync(endpoint, requestCts.Token);

            if (isUnsupportedMetadataStatus(response.StatusCode))
            {
                return (false, null, true);
            }

            if (response.StatusCode == HttpStatusCode.NotFound)
            {
                sawNotFound = true;
                continue;
            }

            if (!response.IsSuccessStatusCode)
            {
                return (false, null, false);
            }

            var metadataJson = await response.Content.ReadAsStringAsync(requestCts.Token);
            if (ComfyUiResourceHelper.TryParseModelType(metadataJson, modelKey, out var parsedType))
            {
                return (true, parsedType, false);
            }
        }

        if (sawNotFound)
        {
            // File has no safetensors __metadata__ header; cache filename fallback so it isn't re-queried on every launch.
            ModelType? fallbackType = ModelTypeHelper.TryInferFromModelIdentity(modelKey, modelKey, out var inferred)
                ? inferred
                : null;
            return (true, fallbackType, false);
        }

        return (false, null, false);
    }

    public Task<List<IUpscalerViewModel>> GetUpscalersAsync(CancellationToken cancellationToken = default)
    {
        lock (_resourcesSync)
        {
            return Task.FromResult(_upscalerModels
                .Select(name => (IUpscalerViewModel)new UpscalerViewModel
                {
                    Name = name,
                    ModelName = name,
                    Scale = 1.0
                })
                .ToList());
        }
    }

    public Task<IModelViewModel?> GetSelectedModelAsync(CancellationToken cancellationToken = default)
    {
        List<IModelViewModel> models;
        lock (_resourcesSync)
        {
            models = _models;
        }

        if (models.Count == 0)
        {
            return Task.FromResult<IModelViewModel?>(null);
        }

        IModelViewModel? selectedModel = null;
        var selectedModelKey = _preferences.Get(GetSelectedModelPreferenceKey(), string.Empty);
        if (!string.IsNullOrWhiteSpace(selectedModelKey))
        {
            selectedModel = models.FirstOrDefault(m => string.Equals(m.Key, selectedModelKey, StringComparison.OrdinalIgnoreCase));
        }

        // Comfy backends do not expose an active server-side model selection endpoint.
        // Fall back to first known model when no persisted local selection exists.
        selectedModel ??= models.FirstOrDefault();
        if (selectedModel == null)
        {
            return Task.FromResult<IModelViewModel?>(null);
        }

        return Task.FromResult<IModelViewModel?>(new ModelViewModel
        {
            DisplayName = selectedModel.DisplayName,
            Key = selectedModel.Key,
            DetectedModelType = selectedModel.DetectedModelType
        });
    }

    public async Task<ModelType> GetCurrentModelTypeAsync(CancellationToken cancellationToken = default)
    {
        var selectedModel = await GetSelectedModelAsync(cancellationToken);
        var savedModelKey = _preferences.Get(GetSelectedModelPreferenceKey(), string.Empty);

        if (_preferences.ContainsKey(GetModelTypePreferenceKey()) &&
            !string.IsNullOrWhiteSpace(savedModelKey) &&
            selectedModel != null &&
            string.Equals(savedModelKey, selectedModel.Key, StringComparison.OrdinalIgnoreCase))
        {
            return (ModelType)_preferences.Get(GetModelTypePreferenceKey(), (int)ModelType.SDXL);
        }

        if (selectedModel != null)
        {
            var detected = selectedModel.DetectedModelType ?? await DetectModelTypeAsync(selectedModel, cancellationToken);
            if (detected.HasValue)
            {
                return detected.Value;
            }
        }

        return ModelType.SDXL;
    }

    public async Task<ModelType?> DetectModelTypeAsync(IModelViewModel model, CancellationToken cancellationToken = default)
    {
        if (model == null || string.IsNullOrWhiteSpace(model.Key))
        {
            return null;
        }

        HttpClient? httpClient;
        string? serverUrl;
        int snapshotVersion;
        bool isCheckpoint;
        bool isDiffusionModel;

        lock (_modelMetadataSync)
        {
            if (_cachedModelTypes.TryGetValue(model.Key, out var cached))
            {
                model.DetectedModelType = cached;
                return cached;
            }

            if (_modelSources.TryGetValue(model.Key, out var source))
            {
                isCheckpoint = source.IsCheckpoint;
                isDiffusionModel = source.IsDiffusionModel;
            }
            else
            {
                isCheckpoint = true;
                isDiffusionModel = true;
            }

            snapshotVersion = _modelSnapshotVersion;
            httpClient = _httpClient;
            serverUrl = _cachedModelServerUrl ?? _baseUrl;
        }

        if (SupportsModelMetadataEndpoint && httpClient != null)
        {
            try
            {
                var outcome = await queryModelMetadataAsync(httpClient, model.Key, isCheckpoint, isDiffusionModel, cancellationToken);
                if (outcome.HasResolved)
                {
                    Dictionary<string, ModelType?>? snapshotToPersist = null;
                    bool snapshotStillCurrent;
                    lock (_modelMetadataSync)
                    {
                        snapshotStillCurrent = snapshotVersion == _modelSnapshotVersion &&
                            string.Equals(serverUrl, _cachedModelServerUrl ?? _baseUrl, StringComparison.OrdinalIgnoreCase);

                        if (snapshotStillCurrent)
                        {
                            _cachedModelTypes[model.Key] = outcome.ModelType;
                            if (!string.IsNullOrWhiteSpace(serverUrl))
                            {
                                snapshotToPersist = new Dictionary<string, ModelType?>(_cachedModelTypes, StringComparer.OrdinalIgnoreCase);
                            }
                        }
                    }

                    if (snapshotStillCurrent)
                    {
                        lock (_resourcesSync)
                        {
                            var existing = _models.FirstOrDefault(m => string.Equals(m.Key, model.Key, StringComparison.OrdinalIgnoreCase));
                            if (existing != null)
                            {
                                existing.DetectedModelType = outcome.ModelType;
                            }
                        }

                        model.DetectedModelType = outcome.ModelType;

                        if (snapshotToPersist != null && !string.IsNullOrWhiteSpace(serverUrl))
                        {
                            _ = saveModelMetadataCacheSafelyAsync(serverUrl, snapshotToPersist);
                        }
                    }

                    return outcome.ModelType;
                }
            }
            catch (Exception ex) when (ex is OperationCanceledException or HttpRequestException or ObjectDisposedException)
            {
                // Fall back to filename/identity inference below.
            }
        }

        ModelType? inferredType = ModelTypeHelper.TryInferFromModelIdentity(model.Key, model.DisplayName, out var inferred)
            ? inferred
            : null;
        model.DetectedModelType = inferredType;
        return inferredType;
    }

    public Task SaveSettingsAsync(PromptSettings settings, CancellationToken cancellationToken = default)
    {
        _preferences.Set(GetModelTypePreferenceKey(), (int)settings.ModelType);

        if (settings.Model != null && !string.IsNullOrWhiteSpace(settings.Model.Key))
        {
            _preferences.Set(GetSelectedModelPreferenceKey(), settings.Model.Key);
        }

        return Task.CompletedTask;
    }

    private string GetModelTypePreferenceKey()
    {
        return ComfyUiResourceHelper.GetModelTypePreferenceKey(UsesComfyCloudApiKey);
    }

    private string GetSelectedModelPreferenceKey()
    {
        return ComfyUiResourceHelper.GetSelectedModelPreferenceKey(UsesComfyCloudApiKey);
    }

    public async Task<bool> CancelAsync(CancellationToken cancellationToken = default)
    {
        if (_client == null) return false;
        try
        {
            await _client.Api.Interrupt.PostAsync(cancellationToken: cancellationToken);
            return true;
        }
        catch
        {
            return false;
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        resetLoraMetadataState();
        resetModelMetadataState();
        disposeClients();
        _softMaskProcessingGate.Dispose();
    }

    private void disposeClients()
    {
        var adapter = Interlocked.Exchange(ref _requestAdapter, null);
        var httpClient = Interlocked.Exchange(ref _httpClient, null);
        adapter?.Dispose();
        httpClient?.Dispose();
    }
}

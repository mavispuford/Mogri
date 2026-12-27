using System.Buffers;
using System.Net.WebSockets;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Mogri.Helpers;
using Mogri.Models;

namespace Mogri.Services.ComfyUi;

/// <summary>
/// Manages WebSocket connections to ComfyUI / Comfy Cloud and streams prompt progress, previews, and execution outputs.
/// </summary>
public class ComfyUiWebSocketClient : IAsyncDisposable, IDisposable
{
    private const int ReceiveBufferSize = 16 * 1024;
    private static readonly TimeSpan CloseTimeout = TimeSpan.FromSeconds(2);

    private readonly string _baseUrl;
    private readonly string _clientId;
    private readonly string? _apiKey;
    private readonly string? _authHeaderName;
    private readonly string? _authHeaderValue;
    private ClientWebSocket? _ws;
    private int _disposed;

    public ComfyUiWebSocketClient(
        string baseUrl,
        string clientId,
        string? apiKey = null,
        string? authHeaderName = null,
        string? authHeaderValue = null)
    {
        _baseUrl = baseUrl;
        _clientId = clientId;
        _apiKey = apiKey;
        _authHeaderName = authHeaderName;
        _authHeaderValue = authHeaderValue;
    }

    public async Task ConnectAsync(CancellationToken cancellationToken)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (_ws != null && _ws.State == WebSocketState.Open) return;

        _ws?.Dispose();
        _ws = new ClientWebSocket();

        var authHeader = ComfyUiWebSocketHelper.GetWebSocketAuthHeader(_apiKey, _authHeaderName, _authHeaderValue);
        if (authHeader.HasValue)
        {
            _ws.Options.SetRequestHeader(authHeader.Value.Name, authHeader.Value.Value);
        }

        var wsUri = ComfyUiWebSocketHelper.BuildWebSocketUri(_baseUrl, _clientId);
        await _ws.ConnectAsync(wsUri, cancellationToken);
    }

    public async IAsyncEnumerable<ApiResponse> ListenForPromptAsync(
        string promptId,
        [EnumeratorCancellation] CancellationToken cancellationToken,
        bool includeBinaryPreviews = false)
    {
        ObjectDisposedException.ThrowIf(Volatile.Read(ref _disposed) != 0, this);

        if (_ws == null || _ws.State != WebSocketState.Open)
        {
            // Try to connect if not already connected (fallback)
            await ConnectAsync(cancellationToken);
        }

        var buffer = ArrayPool<byte>.Shared.Rent(ReceiveBufferSize);
        var outputImages = new List<ComfyUiOutputImage>();
        var lastProgress = 0.0;

        try
        {
            using var memoryStream = new MemoryStream();

            while (_ws != null && _ws.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
            {
                WebSocketReceiveResult result;
                memoryStream.SetLength(0);
                var messageType = WebSocketMessageType.Close;
                var bufferMessage = false;

                try
                {
                    do
                    {
                        result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                        if (result.MessageType == WebSocketMessageType.Close)
                        {
                            messageType = WebSocketMessageType.Close;
                            break;
                        }

                        if (memoryStream.Length == 0 && !bufferMessage)
                        {
                            messageType = result.MessageType;
                            bufferMessage = result.MessageType == WebSocketMessageType.Text ||
                                (result.MessageType == WebSocketMessageType.Binary && includeBinaryPreviews);
                        }

                        if (bufferMessage && result.Count > 0)
                        {
                            memoryStream.Write(buffer, 0, result.Count);
                        }
                    } while (!result.EndOfMessage);
                }
                catch (OperationCanceledException)
                {
                    break;
                }

                if (messageType == WebSocketMessageType.Close)
                {
                    await closeGracefullyAsync(_ws);
                    yield break;
                }

                if (messageType == WebSocketMessageType.Text)
                {
                    if (!memoryStream.TryGetBuffer(out var textSegment) || textSegment.Count == 0)
                    {
                        continue;
                    }

                    JsonDocument? document = null;
                    try
                    {
                        document = JsonDocument.Parse(textSegment.AsMemory());
                    }
                    catch (JsonException)
                    {
                        continue; // Skip invalid JSON
                    }

                    using (document)
                    {
                        var root = document.RootElement;
                        if (root.ValueKind != JsonValueKind.Object)
                        {
                            continue;
                        }

                        var type = getStringProperty(root, "type");
                        var hasData = root.TryGetProperty("data", out var data) && data.ValueKind == JsonValueKind.Object;

                        if (type == "status")
                        {
                            // Global status, containing queue size etc. Not specific to prompt.
                            var queueRemaining = 0;
                            if (hasData &&
                                data.TryGetProperty("status", out var status) &&
                                status.ValueKind == JsonValueKind.Object &&
                                status.TryGetProperty("exec_info", out var execInfo) &&
                                execInfo.ValueKind == JsonValueKind.Object &&
                                execInfo.TryGetProperty("queue_remaining", out var queueRemainingEl) &&
                                queueRemainingEl.ValueKind == JsonValueKind.Number &&
                                queueRemainingEl.TryGetInt32(out var parsedQueueRemaining))
                            {
                                queueRemaining = parsedQueueRemaining;
                            }

                            yield return new ApiResponse
                            {
                                ResponseObject = new ProgressResponse { Progress = lastProgress, EtaRelative = queueRemaining },
                                Progress = lastProgress
                            };
                            continue;
                        }

                        if (!hasData)
                        {
                            continue;
                        }

                        if (type == "execution_start")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId)
                            {
                                lastProgress = Math.Max(lastProgress, 0.01);
                                yield return new ApiResponse
                                {
                                    ResponseObject = new ProgressResponse { Progress = lastProgress },
                                    Progress = lastProgress
                                };
                            }
                        }
                        else if (type == "progress")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId)
                            {
                                var value = getDoubleProperty(data, "value");
                                var max = getDoubleProperty(data, "max");
                                if (ComfyUiWebSocketHelper.TryCalculateProgress(value, max, out var progress))
                                {
                                    lastProgress = progress;
                                    yield return new ApiResponse
                                    {
                                        ResponseObject = new ProgressResponse { Progress = progress },
                                        Progress = progress
                                    };
                                }
                            }
                        }
                        else if (type == "executing")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId)
                            {
                                var isFinished = !data.TryGetProperty("node", out var nodeElement) ||
                                    nodeElement.ValueKind == JsonValueKind.Null ||
                                    (nodeElement.ValueKind == JsonValueKind.String && string.IsNullOrEmpty(nodeElement.GetString()));

                                if (isFinished)
                                {
                                    lastProgress = 1.0;
                                    yield return new ApiResponse
                                    {
                                        ResponseObject = new ComfyUiExecutionOutput(outputImages),
                                        Progress = 1.0
                                    };
                                    yield break;
                                }
                            }
                        }
                        else if (type == "executed")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId &&
                                data.TryGetProperty("output", out var outputObj) &&
                                outputObj.ValueKind == JsonValueKind.Object &&
                                outputObj.TryGetProperty("images", out var images) &&
                                images.ValueKind == JsonValueKind.Array)
                            {
                                foreach (var img in images.EnumerateArray())
                                {
                                    if (img.ValueKind != JsonValueKind.Object)
                                    {
                                        continue;
                                    }

                                    var filename = getStringProperty(img, "filename");
                                    if (!string.IsNullOrEmpty(filename))
                                    {
                                        var subfolder = getStringProperty(img, "subfolder") ?? string.Empty;
                                        var imageType = getStringProperty(img, "type") ?? "output";
                                        outputImages.Add(new ComfyUiOutputImage(filename, subfolder, imageType));
                                    }
                                }
                            }
                        }
                        else if (type == "execution_error")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId)
                            {
                                var exMsg = getStringProperty(data, "exception_message") ?? "Unknown error";
                                throw new Exception($"ComfyUI Error: {exMsg}");
                            }
                        }
                        else if (type == "execution_interrupted")
                        {
                            if (getStringProperty(data, "prompt_id") == promptId)
                            {
                                yield return new ApiResponse
                                {
                                    ResponseObject = new ProgressResponse { IsInterrupted = true, Progress = lastProgress },
                                    Progress = lastProgress
                                };
                                if (outputImages.Count > 0)
                                {
                                    yield return new ApiResponse
                                    {
                                        ResponseObject = new ComfyUiExecutionOutput(outputImages),
                                        Progress = 1.0
                                    };
                                }
                                yield break;
                            }
                        }
                    }
                }
                else if (messageType == WebSocketMessageType.Binary && includeBinaryPreviews)
                {
                    if (memoryStream.TryGetBuffer(out var binarySegment) &&
                        ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(binarySegment.AsSpan(), out var base64))
                    {
                        yield return new ApiResponse
                        {
                            ResponseObject = new ProgressResponse
                            {
                                Progress = lastProgress,
                                CurrentImage = base64
                            },
                            Progress = lastProgress
                        };
                    }
                }
            }
        }
        finally
        {
            ArrayPool<byte>.Shared.Return(buffer);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var ws = Interlocked.Exchange(ref _ws, null);
        if (ws == null)
        {
            return;
        }

        try
        {
            await closeGracefullyAsync(ws);
        }
        finally
        {
            ws.Dispose();
        }
    }

    public void Dispose()
    {
        if (Interlocked.Exchange(ref _disposed, 1) != 0)
        {
            return;
        }

        var ws = Interlocked.Exchange(ref _ws, null);
        if (ws == null)
        {
            return;
        }

        try
        {
            ws.Abort();
        }
        catch
        {
            // Ignore abort failures during synchronous teardown.
        }
        finally
        {
            ws.Dispose();
        }
    }

    private static async Task closeGracefullyAsync(ClientWebSocket ws)
    {
        if (ws.State is not (WebSocketState.Open or WebSocketState.CloseReceived))
        {
            return;
        }

        try
        {
            using var closeCts = new CancellationTokenSource(CloseTimeout);
            await ws.CloseOutputAsync(WebSocketCloseStatus.NormalClosure, "Closing", closeCts.Token);
        }
        catch
        {
            // Best-effort close handshake before socket disposal.
        }
    }

    private static string? getStringProperty(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var element))
        {
            return null;
        }

        return element.ValueKind switch
        {
            JsonValueKind.String => element.GetString(),
            JsonValueKind.Null or JsonValueKind.Undefined => null,
            _ => element.GetRawText()
        };
    }

    private static double getDoubleProperty(JsonElement obj, string propertyName)
    {
        if (!obj.TryGetProperty(propertyName, out var element) || element.ValueKind != JsonValueKind.Number)
        {
            return 0;
        }

        return element.TryGetDouble(out var value) ? value : 0;
    }
}

using System.Net.WebSockets;
using System.Text;
using Mogri.Helpers;
using Mogri.Models;
using Newtonsoft.Json.Linq;

namespace Mogri.Services.ComfyUi;

/// <summary>
/// Manages WebSocket connections to ComfyUI / Comfy Cloud and streams prompt progress, previews, and execution outputs.
/// </summary>
public class ComfyUiWebSocketClient
{
    private readonly string _baseUrl;
    private readonly string _clientId;
    private readonly string? _apiKey;
    private readonly string? _authHeaderName;
    private readonly string? _authHeaderValue;
    private ClientWebSocket? _ws;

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

    public async IAsyncEnumerable<ApiResponse> ListenForPromptAsync(string promptId, [System.Runtime.CompilerServices.EnumeratorCancellation] CancellationToken cancellationToken)
    {
        if (_ws == null || _ws.State != WebSocketState.Open)
        {
             // Try to connect if not already connected (fallback)
             await ConnectAsync(cancellationToken);
        }

        var buffer = new byte[1024 * 1024]; // 1MB buffer
        var outputImages = new List<ComfyUiOutputImage>();
        var lastProgress = 0.0;

        while (_ws != null && _ws.State == WebSocketState.Open && !cancellationToken.IsCancellationRequested)
        {
            WebSocketReceiveResult result;
            var memoryStream = new MemoryStream();

            try
            {
                do
                {
                    result = await _ws.ReceiveAsync(new ArraySegment<byte>(buffer), cancellationToken);
                    memoryStream.Write(buffer, 0, result.Count);
                } while (!result.EndOfMessage);
            }
            catch (OperationCanceledException)
            {
                break;
            }

            if (result.MessageType == WebSocketMessageType.Close)
            {
                await _ws.CloseAsync(WebSocketCloseStatus.NormalClosure, "Closing", CancellationToken.None);
                yield break;
            }

            if (result.MessageType == WebSocketMessageType.Text)
            {
                var message = Encoding.UTF8.GetString(memoryStream.ToArray());
                
                JObject? json = null;
                try
                {
                    json = JObject.Parse(message);
                }
                catch
                {
                    continue; // Skip invalid JSON
                }

                var type = json["type"]?.ToString();
                var data = json["data"] as JObject;

                // Only process messages for our promptId
                // Note: 'status' message doesn't have prompt_id, it's global.
                // 'execution_start' has prompt_id
                // 'executing' doesn't always have prompt_id in data, check carefully
                // 'progress' has prompt_id
                
                // Common pattern check
                // data might be null for some messages
                
                if (type == "status")
                {
                    // Global status, containing queue size etc. Not specific to prompt.
                    var status = data?["status"] as JObject;
                    var execInfo = status?["exec_info"] as JObject;
                    var queueRemaining = execInfo?["queue_remaining"]?.Value<int>() ?? 0;
                    
                    yield return new ApiResponse 
                    { 
                        ResponseObject = new ProgressResponse { Progress = lastProgress, EtaRelative = queueRemaining },
                        Progress = lastProgress
                    };
                    continue;
                }
                
                // Messages usually have { "type": "...", "data": { ... } }
                
                if (type == "execution_start")
                {
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    if (msgPromptId == promptId)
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
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    if (msgPromptId == promptId)
                    {
                        var value = data?["value"]?.Value<double>() ?? 0;
                        var max = data?["max"]?.Value<double>() ?? 0;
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
                    var node = data?["node"]?.ToString();
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    
                    if (msgPromptId == promptId)
                    {
                        if (string.IsNullOrEmpty(node))
                        {
                            // Execution finished!
                            lastProgress = 1.0;
                            yield return new ApiResponse 
                            { 
                                ResponseObject = new ComfyUiExecutionOutput(outputImages),
                                Progress = 1.0 
                            };
                            yield break; // Done
                        }
                    }
                }
                else if (type == "executed")
                {
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    if (msgPromptId == promptId)
                    {
                        var outputStr = data?["output"]?.ToString(); // "output": { "images": [ ... ] }
                        if (!string.IsNullOrEmpty(outputStr))
                        {
                            var outputObj = data?["output"] as JObject;
                            var images = outputObj?["images"] as JArray;
                            if (images != null)
                            {
                                foreach (var img in images)
                                {
                                    var filename = img["filename"]?.ToString();
                                    if (!string.IsNullOrEmpty(filename))
                                    {
                                        var subfolder = img["subfolder"]?.ToString() ?? string.Empty;
                                        var imageType = img["type"]?.ToString() ?? "output";
                                        outputImages.Add(new ComfyUiOutputImage(filename, subfolder, imageType));
                                    }
                                }
                            }
                        }
                    }
                }
                else if (type == "execution_error")
                {
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    if (msgPromptId == promptId)
                    {
                         // Throw or handle error
                         var exMsg = data?["exception_message"]?.ToString() ?? "Unknown error";
                         throw new Exception($"ComfyUI Error: {exMsg}");
                    }
                }
                else if (type == "execution_interrupted")
                {
                    var msgPromptId = data?["prompt_id"]?.ToString();
                    if (msgPromptId == promptId)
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
            else if (result.MessageType == WebSocketMessageType.Binary)
            {
                var bytes = memoryStream.ToArray();
                if (ComfyUiWebSocketHelper.TryExtractBinaryPreviewImage(bytes, out var base64))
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
}

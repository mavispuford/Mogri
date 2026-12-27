namespace Mogri.Helpers;

/// <summary>
/// Helpers for ComfyUI WebSocket URI construction, authentication headers, progress scaling, and binary preview decoding.
/// </summary>
public static class ComfyUiWebSocketHelper
{
    private const string ApiKeyHeaderName = "X-API-Key";
    private const int PreviewImageEventType = 1;
    private const int BinaryPreviewHeaderLength = 8;

    /// <summary>
    /// Converts a ComfyUI HTTP/HTTPS/WS/WSS base URL into a WebSocket <c>/ws</c> endpoint URI.
    /// </summary>
    public static Uri BuildWebSocketUri(string baseUrl, string clientId)
    {
        if (string.IsNullOrWhiteSpace(baseUrl))
        {
            throw new ArgumentException("Base URL cannot be null or whitespace.", nameof(baseUrl));
        }

        var trimmed = baseUrl.Trim();
        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var baseUri))
        {
            throw new ArgumentException($"Invalid ComfyUI base URL: '{baseUrl}'.", nameof(baseUrl));
        }

        var wsScheme = baseUri.Scheme.ToLowerInvariant() switch
        {
            "https" or "wss" => "wss",
            "http" or "ws" => "ws",
            _ => throw new ArgumentException($"Unsupported URL scheme '{baseUri.Scheme}' for ComfyUI WebSocket.", nameof(baseUrl))
        };

        var uriBuilder = new UriBuilder(baseUri)
        {
            Scheme = wsScheme,
            Port = baseUri.IsDefaultPort ? -1 : baseUri.Port,
            Path = $"{baseUri.AbsolutePath.TrimEnd('/')}/ws",
            Query = $"clientId={Uri.EscapeDataString(clientId ?? string.Empty)}"
        };

        return uriBuilder.Uri;
    }

    /// <summary>
    /// Resolves the single authentication header to attach to a ComfyUI WebSocket connection,
    /// isolating Comfy Cloud API keys from self-hosted custom auth headers.
    /// </summary>
    public static (string Name, string Value)? GetWebSocketAuthHeader(
        string? apiKey,
        string? authHeaderName,
        string? authHeaderValue)
    {
        if (!string.IsNullOrWhiteSpace(apiKey))
        {
            return (ApiKeyHeaderName, apiKey.Trim());
        }

        if (!string.IsNullOrWhiteSpace(authHeaderName) && !string.IsNullOrWhiteSpace(authHeaderValue))
        {
            return (authHeaderName.Trim(), authHeaderValue.Trim());
        }

        return null;
    }

    /// <summary>
    /// Safely computes a clamped progress value in <c>[0, 0.99]</c> when <paramref name="value"/> and
    /// <paramref name="max"/> are finite and <paramref name="max"/> is positive.
    /// </summary>
    public static bool TryCalculateProgress(double value, double max, out double progress)
    {
        if (!double.IsFinite(value) || !double.IsFinite(max) || max <= 0)
        {
            progress = 0;
            return false;
        }

        progress = Math.Clamp(value / max, 0.0, 0.99);
        return true;
    }

    /// <summary>
    /// Maps a single batch iteration's progress into aggregate multi-batch progress in <c>[0, 0.99]</c>.
    /// </summary>
    public static double ScaleBatchProgress(int batchIndex, int batchCount, double batchProgress)
    {
        var safeBatchCount = Math.Max(1, batchCount);
        var safeBatchIndex = Math.Clamp(batchIndex, 0, safeBatchCount - 1);
        var clampedProgress = double.IsFinite(batchProgress) ? Math.Clamp(batchProgress, 0.0, 1.0) : 0.0;

        return Math.Clamp((safeBatchIndex + clampedProgress) / safeBatchCount, 0.0, 0.99);
    }

    /// <summary>
    /// Computes the seed to pass for a sequential batch iteration, preserving <c>-1</c> for random seeds
    /// and avoiding overflow at <see cref="long.MaxValue"/>.
    /// </summary>
    public static long GetBatchIterationSeed(long baseSeed, int batchIndex)
    {
        if (baseSeed < 0)
        {
            return -1;
        }

        return baseSeed <= long.MaxValue - batchIndex ? baseSeed + batchIndex : baseSeed;
    }

    /// <summary>
    /// Extracts a base64-encoded preview image from a ComfyUI binary WebSocket frame when the event type is <c>PREVIEW_IMAGE</c>.
    /// </summary>
    public static bool TryExtractBinaryPreviewImage(byte[]? payload, out string? base64Image)
    {
        if (payload == null)
        {
            base64Image = null;
            return false;
        }

        return TryExtractBinaryPreviewImage(payload.AsSpan(), out base64Image);
    }

    /// <summary>
    /// Extracts a base64-encoded preview image from a ComfyUI binary WebSocket frame span when the event type is <c>PREVIEW_IMAGE</c>.
    /// </summary>
    public static bool TryExtractBinaryPreviewImage(ReadOnlySpan<byte> payload, out string? base64Image)
    {
        base64Image = null;
        if (payload.Length <= BinaryPreviewHeaderLength)
        {
            return false;
        }

        var eventType = (payload[0] << 24) | (payload[1] << 16) | (payload[2] << 8) | payload[3];
        if (eventType != PreviewImageEventType)
        {
            return false;
        }

        base64Image = Convert.ToBase64String(payload[BinaryPreviewHeaderLength..]);
        return true;
    }
}

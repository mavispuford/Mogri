using System.Net;
using System.Net.Http;
using System.Text;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Validation, key normalization, and HTTP header helpers for backend connections.
/// </summary>
public static class BackendConnectionHelper
{
    public const string ConnectionTestHttpClientName = "ConnectionTest";

    private const string ApiKeyHeaderName = "X-API-Key";

    public static string NormalizeBackendKey(string backendName)
    {
        if (string.IsNullOrWhiteSpace(backendName))
        {
            throw new ArgumentException("Backend name cannot be null or whitespace.", nameof(backendName));
        }

        var trimmed = backendName.Trim().ToLowerInvariant();
        var builder = new StringBuilder(trimmed.Length);
        var lastWasUnderscore = false;

        foreach (var ch in trimmed)
        {
            if (char.IsAsciiLetterOrDigit(ch))
            {
                builder.Append(ch);
                lastWasUnderscore = false;
            }
            else if (builder.Length > 0 && !lastWasUnderscore)
            {
                builder.Append('_');
                lastWasUnderscore = true;
            }
        }

        var result = builder.ToString().TrimEnd('_');
        if (string.IsNullOrEmpty(result))
        {
            throw new ArgumentException("Backend name must contain at least one ASCII letter or digit.", nameof(backendName));
        }

        return result;
    }

    public static bool IsComfyCloudBackend(string? backendName)
    {
        return string.Equals(backendName, Constants.BackendNames.ComfyCloud, StringComparison.Ordinal);
    }

    public static bool TryValidateServerUrl(string? serverUrl, out Uri? uri, out string? errorMessage)
    {
        uri = null;
        errorMessage = null;

        var trimmed = (serverUrl ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            errorMessage = "Server URL cannot be empty.";
            return false;
        }

        if (!Uri.TryCreate(trimmed, UriKind.Absolute, out var parsedUri)
            || (parsedUri.Scheme != Uri.UriSchemeHttp && parsedUri.Scheme != Uri.UriSchemeHttps)
            || string.IsNullOrWhiteSpace(parsedUri.Host)
            || parsedUri.HostNameType == UriHostNameType.Unknown)
        {
            errorMessage = "Server URL must be a valid http:// or https:// URL.";
            return false;
        }

        uri = parsedUri;
        return true;
    }

    public static bool TryValidateCustomAuthHeader(string? headerName, string? headerValue, out string? errorMessage)
    {
        errorMessage = null;

        var trimmedName = (headerName ?? string.Empty).Trim();
        var trimmedValue = (headerValue ?? string.Empty).Trim();

        if (string.IsNullOrEmpty(trimmedName) && string.IsNullOrEmpty(trimmedValue))
        {
            return true;
        }

        if (string.IsNullOrEmpty(trimmedName) || string.IsNullOrEmpty(trimmedValue))
        {
            errorMessage = "Both Auth Header Name and Auth Header Value must be provided, or leave both empty.";
            return false;
        }

        if (containsControlCharacters(trimmedName) || containsControlCharacters(trimmedValue))
        {
            errorMessage = "Custom auth header name and value cannot contain newline or null characters.";
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage();
            request.Headers.Add(trimmedName, trimmedValue);
            return true;
        }
        catch (FormatException)
        {
            errorMessage = $"Auth header '{trimmedName}' has an invalid name or value format.";
            return false;
        }
        catch (InvalidOperationException)
        {
            errorMessage = $"Auth header '{trimmedName}' is not allowed as a request header.";
            return false;
        }
    }

    public static bool TryValidateApiKey(string? apiKey, out string? errorMessage)
    {
        errorMessage = null;

        var trimmed = (apiKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return true;
        }

        if (containsControlCharacters(trimmed))
        {
            errorMessage = "Comfy Cloud API key cannot contain newline or null characters.";
            return false;
        }

        try
        {
            using var request = new HttpRequestMessage();
            request.Headers.Add(ApiKeyHeaderName, trimmed);
            return true;
        }
        catch (FormatException)
        {
            errorMessage = "Comfy Cloud API key contains invalid header characters.";
            return false;
        }
    }

    public static bool TryValidateConnectionSettings(string backendName, BackendConnectionSettings settings, out string? errorMessage)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (IsComfyCloudBackend(backendName))
        {
            return TryValidateApiKey(settings.ComfyCloudApiKey, out errorMessage);
        }

        if (!string.IsNullOrWhiteSpace(settings.ServerUrl)
            && !TryValidateServerUrl(settings.ServerUrl, out _, out errorMessage))
        {
            return false;
        }

        return TryValidateCustomAuthHeader(settings.AuthHeaderName, settings.AuthHeaderValue, out errorMessage);
    }

    public static void ApplyCustomAuthHeader(HttpClient client, string? headerName, string? headerValue)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (!TryValidateCustomAuthHeader(headerName, headerValue, out var errorMessage))
        {
            throw new InvalidOperationException(errorMessage);
        }

        var trimmedName = (headerName ?? string.Empty).Trim();
        var trimmedValue = (headerValue ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmedName) || string.IsNullOrEmpty(trimmedValue))
        {
            return;
        }

        client.DefaultRequestHeaders.Remove(trimmedName);
        client.DefaultRequestHeaders.Add(trimmedName, trimmedValue);
    }

    public static void ApplyComfyCloudApiKey(HttpClient client, string? apiKey)
    {
        ArgumentNullException.ThrowIfNull(client);

        if (!TryValidateApiKey(apiKey, out var errorMessage))
        {
            throw new InvalidOperationException(errorMessage);
        }

        var trimmed = (apiKey ?? string.Empty).Trim();
        if (string.IsNullOrEmpty(trimmed))
        {
            return;
        }

        client.DefaultRequestHeaders.Remove(ApiKeyHeaderName);
        client.DefaultRequestHeaders.Add(ApiKeyHeaderName, trimmed);
    }

    public static void ConfigureComfyClientHeaders(HttpClient client, bool isComfyCloud, BackendConnectionSettings settings)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(settings);

        if (isComfyCloud)
        {
            ApplyComfyCloudApiKey(client, settings.ComfyCloudApiKey);
            return;
        }

        ApplyCustomAuthHeader(client, settings.AuthHeaderName, settings.AuthHeaderValue);
    }

    public static bool IsSameOrigin(Uri? baseUri, Uri? targetUri)
    {
        if (baseUri == null || targetUri == null)
        {
            return false;
        }

        return string.Equals(baseUri.Scheme, targetUri.Scheme, StringComparison.OrdinalIgnoreCase)
            && string.Equals(baseUri.Host, targetUri.Host, StringComparison.OrdinalIgnoreCase)
            && baseUri.Port == targetUri.Port;
    }

    public static Uri BuildNormalizedBaseUri(Uri baseUri)
    {
        ArgumentNullException.ThrowIfNull(baseUri);

        return new Uri(baseUri.AbsoluteUri.TrimEnd('/') + "/");
    }

    public static async Task<BackendConnectionTestResult> ProbeConnectionAsync(
        HttpClient client,
        Uri baseUri,
        string primaryRelativePath,
        string? fallbackOn404RelativePath,
        string backendName,
        bool isComfyCloud,
        TimeSpan timeout,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(client);
        ArgumentNullException.ThrowIfNull(baseUri);
        ArgumentException.ThrowIfNullOrWhiteSpace(primaryRelativePath);

        try
        {
            client.BaseAddress = BuildNormalizedBaseUri(baseUri);
            client.Timeout = timeout;

            if (client.DefaultRequestHeaders.UserAgent.Count == 0)
            {
                client.DefaultRequestHeaders.UserAgent.ParseAdd("MogriApp/1.0");
            }

            if (client.DefaultRequestHeaders.Accept.Count == 0)
            {
                client.DefaultRequestHeaders.Accept.ParseAdd("application/json");
            }

            using var cts = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
            cts.CancelAfter(timeout);

            using var primaryResponse = await client.GetAsync(
                primaryRelativePath.TrimStart('/'),
                HttpCompletionOption.ResponseHeadersRead,
                cts.Token);

            var finalResponse = primaryResponse;
            HttpResponseMessage? fallbackResponse = null;

            try
            {
                if (fallbackOn404RelativePath != null &&
                    primaryResponse.StatusCode is HttpStatusCode.NotFound
                        or HttpStatusCode.MethodNotAllowed
                        or HttpStatusCode.NotImplemented)
                {
                    fallbackResponse = await client.GetAsync(
                        fallbackOn404RelativePath.TrimStart('/'),
                        HttpCompletionOption.ResponseHeadersRead,
                        cts.Token);
                    finalResponse = fallbackResponse;
                }

                if ((int)finalResponse.StatusCode is >= 300 and < 400)
                {
                    return BackendConnectionTestResult.Failure(
                        "Server redirected the request. Verify the exact server URL in App Settings.");
                }

                if (finalResponse.IsSuccessStatusCode)
                {
                    var mediaType = finalResponse.Content.Headers.ContentType?.MediaType;
                    if (!string.IsNullOrWhiteSpace(mediaType) &&
                        !string.Equals(mediaType, "application/json", StringComparison.OrdinalIgnoreCase) &&
                        !mediaType.EndsWith("+json", StringComparison.OrdinalIgnoreCase))
                    {
                        return BackendConnectionTestResult.Failure(
                            "Server returned an unexpected web page instead of the API. Check your server URL or proxy authentication.");
                    }

                    return BackendConnectionTestResult.Success($"Connected to {backendName}.");
                }

                return BackendConnectionTestResult.Failure(
                    FormatConnectionTestHttpFailure(
                        finalResponse.StatusCode,
                        finalResponse.ReasonPhrase,
                        isComfyCloud));
            }
            finally
            {
                fallbackResponse?.Dispose();
            }
        }
        catch (OperationCanceledException) when (!cancellationToken.IsCancellationRequested)
        {
            return BackendConnectionTestResult.Failure(isComfyCloud
                ? "Connection to Comfy Cloud timed out. Check your network connection and try again."
                : "Connection timed out. Check the server URL and network.");
        }
        catch (HttpRequestException ex)
        {
            return BackendConnectionTestResult.Failure(
                UserErrorMessageHelper.FromException(
                    ex,
                    "Unable to reach the server. Check your URL and network connection in App Settings.").Message);
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return BackendConnectionTestResult.Failure(
                UserErrorMessageHelper.FromException(ex, "Connection test failed.").Message);
        }
    }

    public static string FormatConnectionTestHttpFailure(HttpStatusCode statusCode, string? reasonPhrase, bool isComfyCloud)
    {
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return isComfyCloud
                ? "Authentication failed. Check your Comfy Cloud API key."
                : "Authentication failed. Check your auth header settings.";
        }

        if (statusCode == HttpStatusCode.NotFound)
        {
            return "Server reachable, but the expected API endpoint was not found (404). Verify the selected backend and URL.";
        }

        return string.IsNullOrWhiteSpace(reasonPhrase)
            ? $"Server responded with HTTP {(int)statusCode}."
            : $"Server responded with HTTP {(int)statusCode} ({reasonPhrase}).";
    }

    private static bool containsControlCharacters(string value)
    {
        return value.Contains('\r') || value.Contains('\n') || value.Contains('\0');
    }
}

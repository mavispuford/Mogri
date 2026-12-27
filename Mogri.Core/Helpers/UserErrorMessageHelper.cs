using System.Net;
using System.Net.Sockets;
using System.Net.WebSockets;
using System.Text.RegularExpressions;
using Mogri.Models;

namespace Mogri.Helpers;

/// <summary>
/// Maps exceptions and raw backend error strings to plain-language user-facing error messages.
/// </summary>
public static partial class UserErrorMessageHelper
{
    private const string DefaultFallbackMessage = "Something went wrong. Please try again.";

    /// <summary>
    /// Converts an exception into a user-friendly title, message, and optional technical details string.
    /// </summary>
    public static UserErrorMessage FromException(
        Exception exception,
        string? fallbackMessage = null,
        string fallbackTitle = "Error")
    {
        ArgumentNullException.ThrowIfNull(exception);

        var unwrapped = unwrapPrimaryException(exception);
        var chain = enumerateInnerExceptions(unwrapped).ToList();
        var statusCode = extractHttpStatusCode(chain);
        var rawDetails = buildTechnicalDetails(chain, statusCode);

        if (chain.Any(isOutOfMemoryMessage))
        {
            return createMessage(
                "Server Out of Memory",
                "The server ran out of memory for this request. Try a smaller resolution or batch size.",
                rawDetails);
        }

        if (statusCode.HasValue)
        {
            var statusMapped = mapHttpStatusCode(statusCode.Value);
            if (statusMapped != null)
            {
                return createMessage(statusMapped.Value.Title, statusMapped.Value.Message, rawDetails);
            }
        }

        if (chain.Any(isTimeoutException))
        {
            return createMessage(
                "Request Timed Out",
                "The server took too long to respond. Please try again.",
                rawDetails);
        }

        if (chain.Any(ex => ex is OperationCanceledException oce && oce.CancellationToken.IsCancellationRequested))
        {
            return createMessage(
                "Operation Cancelled",
                "The operation was cancelled.",
                null);
        }

        if (chain.Any(ex => ex is WebSocketException) ||
            chain.Any(ex => containsIgnoreCase(ex.Message, "Connection closed unexpectedly")))
        {
            return createMessage(
                "Connection Interrupted",
                "The connection to the server was lost before the request completed. Please try again.",
                rawDetails);
        }

        if (chain.Any(ex => ex is SocketException || ex is HttpRequestException) ||
            chain.Any(ex => containsIgnoreCase(ex.Message, "network error")) ||
            chain.Any(ex => containsIgnoreCase(ex.Message, "SocketException")) ||
            chain.Any(ex => containsIgnoreCase(ex.Message, "WebException")) ||
            chain.Any(ex => containsIgnoreCase(ex.Message, "web error")))
        {
            return createMessage(
                "Connection Error",
                "Unable to reach the server. Make sure it is running and check your URL and network connection in App Settings.",
                rawDetails);
        }

        if (chain.Any(ex => ex is FileNotFoundException || ex is DirectoryNotFoundException))
        {
            return createMessage(
                "File Not Found",
                "A required file could not be found on this device. Please try again.",
                rawDetails);
        }

        if (chain.Any(ex => ex is IOException || ex is UnauthorizedAccessException))
        {
            return createMessage(
                "Storage Error",
                "Could not access local app storage. Check available device storage and try again.",
                rawDetails);
        }

        var message = string.IsNullOrWhiteSpace(fallbackMessage)
            ? DefaultFallbackMessage
            : fallbackMessage.Trim();

        return createMessage(fallbackTitle, message, rawDetails);
    }

    /// <summary>
    /// Converts a raw error string into a user-friendly title, message, and optional technical details string.
    /// </summary>
    public static UserErrorMessage FromErrorMessage(
        string? rawErrorMessage,
        string? fallbackMessage = null,
        string fallbackTitle = "Error")
    {
        var details = string.IsNullOrWhiteSpace(rawErrorMessage) ? null : rawErrorMessage.Trim();

        if (details != null)
        {
            if (containsIgnoreCase(details, "OutOfMemory") ||
                containsIgnoreCase(details, "CUDA out of memory") ||
                containsIgnoreCase(details, "Allocation on device"))
            {
                return createMessage(
                    "Server Out of Memory",
                    "The server ran out of memory for this request. Try a smaller resolution or batch size.",
                    details);
            }

            var statusCode = extractStatusCodeFromText(details);
            if (statusCode.HasValue)
            {
                var statusMapped = mapHttpStatusCode(statusCode.Value);
                if (statusMapped != null)
                {
                    return createMessage(statusMapped.Value.Title, statusMapped.Value.Message, details);
                }
            }

            if (containsIgnoreCase(details, "timeout") || containsIgnoreCase(details, "timed out"))
            {
                return createMessage(
                    "Request Timed Out",
                    "The server took too long to respond. Please try again.",
                    details);
            }

            if (containsIgnoreCase(details, "Connection closed unexpectedly"))
            {
                return createMessage(
                    "Connection Interrupted",
                    "The connection to the server was lost before the request completed. Please try again.",
                    details);
            }

            if (containsIgnoreCase(details, "network error") ||
                containsIgnoreCase(details, "SocketException") ||
                containsIgnoreCase(details, "web error") ||
                containsIgnoreCase(details, "WebException"))
            {
                return createMessage(
                    "Connection Error",
                    "Unable to reach the server. Make sure it is running and check your URL and network connection in App Settings.",
                    details);
            }
        }

        var message = string.IsNullOrWhiteSpace(fallbackMessage)
            ? DefaultFallbackMessage
            : fallbackMessage.Trim();

        return createMessage(fallbackTitle, message, details);
    }

    private static Exception unwrapPrimaryException(Exception exception)
    {
        if (exception is AggregateException aggregateException)
        {
            var flattened = aggregateException.Flatten();
            if (flattened.InnerExceptions.Count > 0)
            {
                return flattened.InnerExceptions[0];
            }
        }

        return exception;
    }

    private static IEnumerable<Exception> enumerateInnerExceptions(Exception root)
    {
        var current = root;
        var depth = 0;

        while (current != null && depth < 16)
        {
            yield return current;
            current = current.InnerException;
            depth++;
        }
    }

    private static int? extractHttpStatusCode(IReadOnlyList<Exception> chain)
    {
        foreach (var ex in chain)
        {
            if (ex is HttpRequestException { StatusCode: HttpStatusCode httpStatusCode })
            {
                return (int)httpStatusCode;
            }

            var responseStatusProp = ex.GetType().GetProperty("ResponseStatusCode");
            if (responseStatusProp != null &&
                responseStatusProp.PropertyType == typeof(int) &&
                responseStatusProp.GetValue(ex) is int apiStatusCode &&
                apiStatusCode > 0)
            {
                return apiStatusCode;
            }
        }

        foreach (var ex in chain)
        {
            var parsed = extractStatusCodeFromText(ex.Message);
            if (parsed.HasValue)
            {
                return parsed.Value;
            }
        }

        return null;
    }

    private static int? extractStatusCodeFromText(string text)
    {
        if (string.IsNullOrWhiteSpace(text))
        {
            return null;
        }

        var match = HttpStatusCodeRegex().Match(text);
        if (match.Success && int.TryParse(match.Groups["code"].Value, out var code))
        {
            return code;
        }

        if (containsIgnoreCase(text, "Invalid Workflow (400)"))
        {
            return 400;
        }

        return null;
    }

    private static (string Title, string Message)? mapHttpStatusCode(int statusCode)
    {
        return statusCode switch
        {
            401 => (
                "Authentication Failed",
                "The server rejected your credentials. Check your API key or auth header in App Settings."),
            403 => (
                "Access Denied",
                "You do not have permission to access this server. Check your credentials in App Settings."),
            404 => (
                "Server Endpoint Not Found",
                "The server could not find the requested endpoint. Verify your server URL and selected backend in App Settings."),
            408 => (
                "Request Timed Out",
                "The server took too long to respond. Please try again."),
            429 => (
                "Rate Limit Reached",
                "Too many requests were sent to the server. Please wait a moment and try again."),
            400 or 422 => (
                "Request Rejected",
                "The server rejected the request with the current settings. Check your model and generation settings."),
            >= 500 and < 600 => (
                "Server Error",
                "The server encountered an error while processing your request. Check your server logs and try again."),
            _ => null
        };
    }

    private static bool isTimeoutException(Exception ex)
    {
        if (ex is TimeoutException)
        {
            return true;
        }

        if (ex is TaskCanceledException taskCanceledException)
        {
            return !taskCanceledException.CancellationToken.IsCancellationRequested ||
                   taskCanceledException.InnerException is TimeoutException ||
                   containsIgnoreCase(taskCanceledException.Message, "timeout") ||
                   containsIgnoreCase(taskCanceledException.Message, "timed out");
        }

        return false;
    }

    private static bool isOutOfMemoryMessage(Exception ex)
    {
        return containsIgnoreCase(ex.Message, "OutOfMemory") ||
               containsIgnoreCase(ex.Message, "CUDA out of memory") ||
               containsIgnoreCase(ex.Message, "Allocation on device");
    }

    private static bool isGenericWrapperMessage(string message)
    {
        return string.Equals(message, "ComfyUI API Error", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(message, "SD Forge Neo API Error", StringComparison.OrdinalIgnoreCase) ||
               string.Equals(message, "An error occurred while sending the request.", StringComparison.OrdinalIgnoreCase);
    }

    private static string? buildTechnicalDetails(IReadOnlyList<Exception> chain, int? statusCode)
    {
        var messages = chain
            .Select(ex => ex.Message?.Trim())
            .Where(msg => !string.IsNullOrWhiteSpace(msg))
            .Cast<string>()
            .ToList();

        var message = messages.FirstOrDefault();

        if (message != null && isGenericWrapperMessage(message))
        {
            var innerMessage = messages
                .Skip(1)
                .FirstOrDefault(msg => !string.Equals(msg, message, StringComparison.Ordinal));
            if (!string.IsNullOrWhiteSpace(innerMessage))
            {
                message = $"{message}: {innerMessage}";
            }
        }

        if (string.IsNullOrWhiteSpace(message))
        {
            return statusCode.HasValue ? $"HTTP {statusCode.Value}" : null;
        }

        if (statusCode.HasValue && !message.Contains(statusCode.Value.ToString(), StringComparison.Ordinal))
        {
            return $"HTTP {statusCode.Value}: {message}";
        }

        return message;
    }

    private static string? sanitizeTechnicalDetails(string? raw)
    {
        if (string.IsNullOrWhiteSpace(raw))
        {
            return null;
        }

        var sanitized = UrlUserInfoRegex().Replace(raw, "$1://[redacted]@");
        sanitized = BearerTokenRegex().Replace(sanitized, "$1[redacted]");
        sanitized = QuerySecretRegex().Replace(sanitized, "$1[redacted]");
        sanitized = HeaderSecretRegex().Replace(sanitized, "$1[redacted]");

        const int maxLength = 600;
        if (sanitized.Length > maxLength)
        {
            return sanitized[..maxLength] + "...";
        }

        return sanitized;
    }

    private static UserErrorMessage createMessage(string title, string message, string? rawDetails)
    {
        var sanitizedDetails = sanitizeTechnicalDetails(rawDetails);
        var details = string.IsNullOrWhiteSpace(sanitizedDetails) ||
                      string.Equals(sanitizedDetails, message, StringComparison.Ordinal)
            ? null
            : sanitizedDetails;

        return new UserErrorMessage(title, message, details);
    }

    private static bool containsIgnoreCase(string? source, string value)
    {
        return !string.IsNullOrEmpty(source) &&
               source.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    [GeneratedRegex(@"(?:(?:\bHTTP(?:/\d(?:\.\d)?)?\s*|\bstatus(?:\s+code)?\s*[:=]?\s*)|(?:^|\s)\()(?<code>400|401|403|404|408|422|429|5\d\d)(?:\b|\))", RegexOptions.IgnoreCase)]
    private static partial Regex HttpStatusCodeRegex();

    [GeneratedRegex(@"\b(https?|wss?)://[^/\s:@]+:[^/\s@]+@", RegexOptions.IgnoreCase)]
    private static partial Regex UrlUserInfoRegex();

    [GeneratedRegex(@"(\bBearer\s+)[^\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex BearerTokenRegex();

    [GeneratedRegex(@"([?&](?:api[_-]?key|token|access[_-]?token|secret)=)[^&\s""'<>]+", RegexOptions.IgnoreCase)]
    private static partial Regex QuerySecretRegex();

    [GeneratedRegex(@"(\b(?:Authorization|X-API-Key|CF-Access-Client-Secret)\s*:\s*)[^\r\n]+", RegexOptions.IgnoreCase)]
    private static partial Regex HeaderSecretRegex();
}

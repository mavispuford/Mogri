namespace Mogri.Models;

/// <summary>
/// Connection and authentication settings for a single image generation backend.
/// </summary>
public sealed class BackendConnectionSettings
{
    public string ServerUrl { get; set; } = string.Empty;

    public string AuthHeaderName { get; set; } = string.Empty;

    public string AuthHeaderValue { get; set; } = string.Empty;

    public string ComfyCloudApiKey { get; set; } = string.Empty;

    public BackendConnectionSettings Clone()
    {
        return new BackendConnectionSettings
        {
            ServerUrl = ServerUrl,
            AuthHeaderName = AuthHeaderName,
            AuthHeaderValue = AuthHeaderValue,
            ComfyCloudApiKey = ComfyCloudApiKey
        };
    }

    public bool IsEquivalentTo(BackendConnectionSettings? other)
    {
        if (other == null)
        {
            return false;
        }

        return string.Equals((ServerUrl ?? string.Empty).Trim(), (other.ServerUrl ?? string.Empty).Trim(), StringComparison.Ordinal)
            && string.Equals((AuthHeaderName ?? string.Empty).Trim(), (other.AuthHeaderName ?? string.Empty).Trim(), StringComparison.Ordinal)
            && string.Equals((AuthHeaderValue ?? string.Empty).Trim(), (other.AuthHeaderValue ?? string.Empty).Trim(), StringComparison.Ordinal)
            && string.Equals((ComfyCloudApiKey ?? string.Empty).Trim(), (other.ComfyCloudApiKey ?? string.Empty).Trim(), StringComparison.Ordinal);
    }
}

using System.Text.Json.Serialization;

namespace Mogri.Models;

/// <summary>
///     The generated sdapi/v1/loras GET method returns an object so convert to this.
/// </summary>
public class LoraItem
{
    [JsonPropertyName("name")]
    public string? Name { get; set; }

    [JsonPropertyName("alias")]
    public string? Alias { get; set; }

    [JsonPropertyName("path")]
    public string? Path { get; set; }

    [JsonPropertyName("metadata")]
    public Dictionary<string, object>? Metadata { get; set; }
}

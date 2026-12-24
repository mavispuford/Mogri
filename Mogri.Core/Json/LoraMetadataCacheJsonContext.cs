using System.Text.Json.Serialization;
using Mogri.Models;

namespace Mogri.Json;

/// <summary>
/// Source-generated JSON serialization context for persisted LoRA base-model metadata cache data.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = false, UseStringEnumConverter = true)]
[JsonSerializable(typeof(LoraMetadataCacheDocument))]
public partial class LoraMetadataCacheJsonContext : JsonSerializerContext
{
}

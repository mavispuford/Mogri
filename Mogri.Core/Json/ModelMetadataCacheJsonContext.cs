using System.Text.Json.Serialization;
using Mogri.Models;

namespace Mogri.Json;

/// <summary>
/// Source-generated JSON serialization context for persisted model type metadata cache data.
/// </summary>
[JsonSourceGenerationOptions(WriteIndented = false, UseStringEnumConverter = true)]
[JsonSerializable(typeof(ModelMetadataCacheDocument))]
public partial class ModelMetadataCacheJsonContext : JsonSerializerContext
{
}

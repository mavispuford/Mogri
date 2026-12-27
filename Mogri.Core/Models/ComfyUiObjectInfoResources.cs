namespace Mogri.Models;

/// <summary>
/// Parsed resource lists extracted from ComfyUI <c>/api/object_info</c> responses.
/// </summary>
public sealed record ComfyUiObjectInfoResources(
    IReadOnlyList<string> CheckpointModels,
    IReadOnlyList<string> DiffusionModels,
    IReadOnlyList<string> Samplers,
    IReadOnlyList<string> Schedulers,
    IReadOnlyList<string> Vaes,
    IReadOnlyList<string> TextEncoders,
    IReadOnlyList<string> UpscalerModels,
    IReadOnlyList<string> LoraNames);

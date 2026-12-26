namespace Mogri.Models;

/// <summary>
/// Defines which features a backend supports.
/// The UI uses this to hide/show relevant controls.
/// </summary>
public record BackendCapabilities
{
    /// <summary>
    /// Gets whether the backend supports tiled/seamless generation.
    /// </summary>
    public bool SupportsSeamless { get; init; }

    /// <summary>
    /// Gets whether the backend supports upscaling.
    /// </summary>
    public bool SupportsUpscaling { get; init; }

    /// <summary>
    /// Gets whether the backend supports selecting a configurable upscale scale.
    /// </summary>
    public bool SupportsConfigurableUpscaleScale { get; init; }

    /// <summary>
    /// Gets whether the backend supports Hires Fix upscaling.
    /// </summary>
    public bool SupportsHiresFix { get; init; }

    /// <summary>
    /// Gets whether the backend workflow can apply model-specific distilled CFG or Shift settings.
    /// </summary>
    public bool SupportsDistilledCfgScale { get; init; }

    /// <summary>
    /// Gets whether the backend can provide a list of samplers.
    /// </summary>
    public bool SupportsSamplerList { get; init; }

    /// <summary>
    /// Gets whether the backend supports cancelling a generation request.
    /// </summary>
    public bool SupportsCancellation { get; init; }

    /// <summary>
    /// Gets whether the backend supports LoRA (Low-Rank Adaptation) models.
    /// </summary>
    public bool SupportsLoras { get; init; }

    /// <summary>
    /// Gets whether the backend can supply LoRA base-model metadata for compatibility filtering.
    /// </summary>
    public bool SupportsLoraMetadata { get; init; }

    /// <summary>
    /// Gets whether the backend supports explicit scheduler selection (separate from samplers).
    /// </summary>
    public bool SupportsSchedulers { get; init; }

    /// <summary>
    /// Gets whether the backend supports explicit VAE selection.
    /// </summary>
    public bool SupportsVaes { get; init; }

    /// <summary>
    /// Gets whether the backend supports explicit Text Encoder selection.
    /// </summary>
    public bool SupportsTextEncoders { get; init; }

    /// <summary>
    /// Gets whether the backend supports generating multiple sequential batches (<c>BatchCount</c>).
    /// </summary>
    public bool SupportsBatchCount { get; init; }

    /// <summary>
    /// Gets whether the backend supports generating multiple images per batch (<c>BatchSize</c>) for img2img and inpainting.
    /// </summary>
    public bool SupportsImg2ImgBatchSize { get; init; }

    /// <summary>
    /// Gets whether img2img/inpaint requests with zero denoising strength return a single direct-source image.
    /// </summary>
    public bool UsesDirectSourceOnZeroDenoise { get; init; }

    /// <summary>
    /// Gets whether changing the selected model triggers a server-global checkpoint reload.
    /// </summary>
    public bool ReloadsGlobalCheckpointOnModelChange { get; init; }

    /// <summary>
    /// Gets whether distilled CFG maps to backend model-sampling shift or FLUX guidance instead of a generic distilled CFG scale.
    /// </summary>
    public bool UsesModelSamplingShift { get; init; }

    public static BackendCapabilities None => new();

    public static BackendCapabilities Full => new()
    {
        SupportsSeamless = true,
        SupportsUpscaling = true,
        SupportsConfigurableUpscaleScale = true,
        SupportsHiresFix = true,
        SupportsDistilledCfgScale = true,
        SupportsSamplerList = true,
        SupportsCancellation = true,
        SupportsLoras = true,
        SupportsLoraMetadata = true,
        SupportsSchedulers = true,
        SupportsVaes = true,
        SupportsTextEncoders = true,
        SupportsBatchCount = true,
        SupportsImg2ImgBatchSize = true,
        ReloadsGlobalCheckpointOnModelChange = true
    };
}

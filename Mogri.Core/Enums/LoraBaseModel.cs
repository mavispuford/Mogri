namespace Mogri.Enums;

/// <summary>
/// Represents the base diffusion model architecture associated with a LoRA.
/// </summary>
public enum LoraBaseModel
{
    /// <summary>
    /// Base model could not be determined; treated as compatible with all model types.
    /// </summary>
    Unknown,

    /// <summary>
    /// Stable Diffusion 1.5.
    /// </summary>
    SD15,

    /// <summary>
    /// Stable Diffusion XL and compatible derivatives (e.g. Pony, Illustrious, NoobAI).
    /// </summary>
    SDXL,

    /// <summary>
    /// Z-Image / Lumina 2 family.
    /// </summary>
    ZImage,

    /// <summary>
    /// FLUX family.
    /// </summary>
    Flux,

    /// <summary>
    /// Krea 2 family (both Turbo and Raw variants).
    /// </summary>
    Krea2
}

using Mogri.Enums;
using Mogri.Interfaces.ViewModels;

namespace Mogri.Models;

public class PromptSettings
{
    /// <summary>
    /// Whether to apply an upscaler to the generated image.
    /// </summary>
    public bool EnableUpscaling { get; set; } = false;

    /// <summary>
    /// Whether to resize/crop the input image to fit dimensions on the server before processing.
    /// </summary>
    public bool EnableFitServerSide { get; set; } = true;

    /// <summary>
    /// Whether to resize/crop the input image on the client before sending.
    /// </summary>
    public bool FitClientSide { get; set; } = true;

    /// <summary>
    /// Classifier-Free Guidance scale. Controls how closely the generation follows the prompt.
    /// </summary>
    public double GuidanceScale { get; set; } = 7.5;

    /// <summary>
    /// Specific guidance scale for distilled models (e.g. Flux.1).
    /// These models behave differently than standard SD and typically require lower values (e.g. 2.0 - 4.0).
    /// Increasing the value (e.g., to 4 or 5) improves prompt adherence but may introduce overcooked, high-contrast, or distorted results, particularly in Flux.1-dev.
    /// Setting the value too low (e.g., &lt; 1.0) can lead to images that do not follow the prompt or lack detail.
    /// </summary>
    public double? DistilledCfgScale { get; set; } = 3;

    /// <summary>
    /// Target image height in pixels.
    /// </summary>
    public double Height { get; set; } = 1024;

    /// <summary>
    /// Base64 encoded string of the initial image for Img2Img operations.
    /// </summary>
    public string? InitImage { get; set; }

    /// <summary>
    /// Base64 encoded thumbnail of the initial image for UI display.
    /// </summary>
    public string? InitImageThumbnail { get; set; }
    /// <summary>
    /// Base64 encoded string of the mask image for inpainting.
    /// </summary>
    public string? Mask { get; set; }

    /// <summary>
    /// Amount of blur to apply to the mask edges in pixels.
    /// </summary>
    public int MaskBlur { get; set; } = 5;

    /// <summary>
    /// The high-level model type (SD, SDXL, Flux) which may affect parameter defaults.
    /// </summary>
    public ModelType ModelType { get; set; } = ModelType.SDXL;

    /// <summary>
    /// Indicates whether the user explicitly chose <see cref="ModelType"/> rather than relying on auto-detection or defaults.
    /// </summary>
    public bool IsModelTypeUserOverride { get; set; }

    /// <summary>
    /// Number of sampling steps.
    /// </summary>
    public int Steps { get; set; } = 30;

    /// <summary>
    /// Number of batches of images to generate (sequential).
    /// </summary>
    public int BatchCount { get; set; } = 1;

    /// <summary>
    /// Number of images per batch (parallel).
    /// </summary>
    public int BatchSize { get; set; } = 1;

    /// <summary>
    /// The positive prompt text describing what to generate.
    /// </summary>
    public string Prompt { get; set; } = string.Empty;

    /// <summary>
    /// The negative prompt text describing what to avoid.
    /// </summary>
    public string NegativePrompt { get; set; } = string.Empty;

    /// <summary>
    /// Strength of the denoising for Img2Img (0.0 to 1.0). 
    /// Lower values preserve more of the original image.
    /// </summary>
    public double DenoisingStrength { get; set; } = .5;

    /// <summary>
    /// The selected model checkpoint to use.
    /// </summary>
    public IModelViewModel? Model { get; set; }

    /// <summary>
    /// The sampling algorithm to use (e.g., "Euler a", "DPM++ SDE").
    /// </summary>
    public string? Sampler { get; set; }

    /// <summary>
    /// The scheduler/noise schedule to use (e.g., "Karras", "Exponential").
    /// </summary>
    public string? Scheduler { get; set; }

    /// <summary>
    /// The VAE to use.
    /// </summary>
    public string? Vae { get; set; }

    /// <summary>
    /// The Text Encoder to use.
    /// </summary>
    public string? TextEncoder { get; set; }

    /// <summary>
    /// An optional second text encoder used by backends that require a dual-encoder pipeline.
    /// </summary>
    public string? TextEncoderSecondary { get; set; }

    /// <summary>
    /// Generic intent for tiled/seamless generation.
    /// </summary>
    public bool EnableTiling { get; set; }

    /// <summary>
    /// The random seed. -1 indicates a random seed should be generated.
    /// </summary>
    public long Seed { get; set; } = -1;

    /// <summary>
    /// Name of the upscaler model to use.
    /// </summary>
    public string? Upscaler { get; set; }

    /// <summary>
    /// Multiplier for the upscaling (e.g., 2, 4).
    /// </summary>
    public int UpscaleLevel { get; set; } = 2;

    /// <summary>
    /// Number of steps specific to the High-Res fix pass.
    /// </summary>
    public int UpscaleSteps { get; set; } = 10;
    /// <summary>
    /// Target image width in pixels.
    /// </summary>
    public double Width { get; set; } = 1024;

    /// <summary>
    /// Actual width of the generated image in pixels, when available from image metadata.
    /// </summary>
    public int? ActualWidth { get; set; }

    /// <summary>
    /// Actual height of the generated image in pixels, when available from image metadata.
    /// </summary>
    public int? ActualHeight { get; set; }

    /// <summary>
    /// List of LoRA networks to apply.
    /// </summary>
    public List<ILoraViewModel> Loras { get; set; } = new();

    /// <summary>
    /// List of predefined prompt styles to apply.
    /// </summary>
    public List<IPromptStyleViewModel> PromptStyles { get; set; } = new();

    /// <summary>
    /// Removes settings that the active backend would ignore before a request is persisted as image metadata.
    /// </summary>
    public void NormalizeForBackend(BackendCapabilities capabilities)
    {
        if (ModelType is ModelType.SD15 or ModelType.SDXL)
        {
            Vae = null;
            TextEncoder = null;
            TextEncoderSecondary = null;
        }

        if (!capabilities.SupportsUpscaling)
        {
            EnableUpscaling = false;
        }

        if (!capabilities.SupportsUpscaling || !EnableUpscaling)
        {
            Upscaler = null;
            UpscaleLevel = 0;
            UpscaleSteps = 0;
        }
        else
        {
            if (!capabilities.SupportsConfigurableUpscaleScale)
            {
                UpscaleLevel = 0;
            }

            if (!capabilities.SupportsHiresFix || !string.IsNullOrEmpty(InitImage))
            {
                UpscaleSteps = 0;
            }
        }

        if (!capabilities.SupportsSeamless)
        {
            EnableTiling = false;
        }

        if (!capabilities.SupportsDistilledCfgScale ||
            GenerationProfile.GetDefault(ModelType).DefaultDistilledCfg is null)
        {
            DistilledCfgScale = null;
        }
    }

    /// <summary>
    /// Returns the number of output images the active backend is expected to produce for these settings.
    /// </summary>
    public int GetExpectedImageCount(BackendCapabilities? capabilities)
    {
        var hasInitImage = !string.IsNullOrWhiteSpace(InitImage);
        if (hasInitImage && DenoisingStrength <= 0 && capabilities?.UsesDirectSourceOnZeroDenoise == true)
        {
            return 1;
        }

        var effectiveBatchCount = capabilities?.SupportsBatchCount == false ? 1 : Math.Max(1, BatchCount);
        var effectiveBatchSize = hasInitImage && capabilities?.SupportsImg2ImgBatchSize == false ? 1 : Math.Max(1, BatchSize);
        return effectiveBatchCount * effectiveBatchSize;
    }

    public PromptSettings Clone()
    {
        return new PromptSettings
        {
            EnableUpscaling = EnableUpscaling,
            EnableFitServerSide = EnableFitServerSide,
            FitClientSide = FitClientSide,
            GuidanceScale = GuidanceScale,
            DistilledCfgScale = DistilledCfgScale,
            Height = Height,
            InitImage = InitImage,
            InitImageThumbnail = InitImageThumbnail,
            Mask = Mask,
            MaskBlur = MaskBlur,
            ModelType = ModelType,
            IsModelTypeUserOverride = IsModelTypeUserOverride,
            Steps = Steps,
            BatchCount = BatchCount,
            BatchSize = BatchSize,
            Prompt = Prompt,
            NegativePrompt = NegativePrompt,
            DenoisingStrength = DenoisingStrength,
            Model = Model,
            Sampler = Sampler,
            Scheduler = Scheduler,
            Vae = Vae,
            TextEncoder = TextEncoder,
            TextEncoderSecondary = TextEncoderSecondary,
            EnableTiling = EnableTiling,
            Seed = Seed,
            Upscaler = Upscaler,
            UpscaleLevel = UpscaleLevel,
            UpscaleSteps = UpscaleSteps,
            Width = Width,
            ActualWidth = ActualWidth,
            ActualHeight = ActualHeight,
            Loras = new List<ILoraViewModel>(Loras),
            PromptStyles = new List<IPromptStyleViewModel>(PromptStyles),
        };
    }
}

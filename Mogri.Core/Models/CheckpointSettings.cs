using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Represents generation settings persisted per checkpoint.
/// </summary>
public class CheckpointSettings
{
    public ModelType? ModelType { get; set; }
    public bool IsModelTypeUserOverride { get; set; }
    public int Steps { get; set; }
    public double GuidanceScale { get; set; }
    public double? DistilledCfgScale { get; set; }
    public string Sampler { get; set; } = string.Empty;
    public string? Scheduler { get; set; }
    public string? Vae { get; set; }
    public string? TextEncoder { get; set; }
    public string? TextEncoderSecondary { get; set; }
    public double Width { get; set; }
    public double Height { get; set; }
    public int BatchCount { get; set; }
    public int BatchSize { get; set; }
    public double DenoisingStrength { get; set; }
    public bool EnableTiling { get; set; }

    public static CheckpointSettings FromPromptSettings(PromptSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        return new CheckpointSettings
        {
            ModelType = settings.ModelType,
            IsModelTypeUserOverride = settings.IsModelTypeUserOverride,
            Steps = settings.Steps,
            GuidanceScale = settings.GuidanceScale,
            DistilledCfgScale = settings.DistilledCfgScale,
            Sampler = settings.Sampler ?? string.Empty,
            Scheduler = settings.Scheduler,
            Vae = settings.Vae,
            TextEncoder = settings.TextEncoder,
            TextEncoderSecondary = settings.TextEncoderSecondary,
            Width = settings.Width,
            Height = settings.Height,
            BatchCount = settings.BatchCount,
            BatchSize = settings.BatchSize,
            DenoisingStrength = settings.DenoisingStrength,
            EnableTiling = settings.EnableTiling
        };
    }

    public void ApplyTo(PromptSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        if (ModelType.HasValue)
        {
            settings.ModelType = ModelType.Value;
        }

        settings.IsModelTypeUserOverride = IsModelTypeUserOverride;
        settings.Steps = Steps;
        settings.GuidanceScale = GuidanceScale;
        settings.DistilledCfgScale = DistilledCfgScale;
        settings.Sampler = Sampler;
        settings.Scheduler = Scheduler;
        settings.Vae = Vae;
        settings.TextEncoder = TextEncoder;
        settings.TextEncoderSecondary = TextEncoderSecondary;
        settings.Width = Width;
        settings.Height = Height;
        settings.BatchCount = BatchCount;
        settings.BatchSize = BatchSize;
        settings.DenoisingStrength = DenoisingStrength;
        settings.EnableTiling = EnableTiling;
    }
}
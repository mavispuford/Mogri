namespace Mogri.Models;

/// <summary>
/// Encapsulates inputs needed to prepare a generation task request from current prompt settings.
/// </summary>
public class GenerationPreparationRequest
{
    public required PromptSettings Settings { get; set; }

    public required string DefaultPrompt { get; set; }

    public bool HasInitImage { get; set; }

    public bool InitImageNeedsResize { get; set; }

    public string? CachedResizedInitImage { get; set; }

    public string? CachedResizedMaskImage { get; set; }
}

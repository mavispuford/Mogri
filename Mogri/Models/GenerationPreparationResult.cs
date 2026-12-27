namespace Mogri.Models;

/// <summary>
/// Represents a prepared generation task request along with updated client-side resize cache state.
/// </summary>
public class GenerationPreparationResult
{
    public required GenerationTaskRequest TaskRequest { get; set; }

    public string? ResizedInitImage { get; set; }

    public string? ResizedMaskImage { get; set; }

    public bool InitImageNeedsResize { get; set; }
}

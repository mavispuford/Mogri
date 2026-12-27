namespace Mogri.Models;

/// <summary>
/// Encapsulates inputs required to initialize the active image generation backend and resolve default settings.
/// </summary>
public class BackendInitializationRequest
{
    public required PromptSettings Settings { get; set; }

    public required string PreviousBackendName { get; set; }

    public bool ForceReinitialize { get; set; }
}

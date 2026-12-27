using Mogri.Enums;

namespace Mogri.Models;

/// <summary>
/// Represents the result of initializing the active image generation backend.
/// </summary>
public class BackendInitializationResult
{
    public BackendInitializationStatus Status { get; set; }

    public required string ActiveBackendName { get; set; }

    public bool IsConnectionConfigured { get; set; }

    public bool BackendChanged { get; set; }

    public required BackendCapabilities Capabilities { get; set; }
}

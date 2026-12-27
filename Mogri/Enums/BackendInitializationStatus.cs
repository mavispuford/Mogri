namespace Mogri.Enums;

/// <summary>
/// Represents the outcome of initializing the active image generation backend.
/// </summary>
public enum BackendInitializationStatus
{
    Unconfigured,
    AlreadyInitialized,
    FreshlyInitialized,
    Failed
}

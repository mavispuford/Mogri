using Mogri.Interfaces.Services;

namespace Mogri.Interfaces.Coordinators;

/// <summary>
/// Coordinates backend selection and routes image-generation operations to the active backend.
/// </summary>
public interface IImageGenerationCoordinator : IImageGenerationService
{
    /// <summary>
    /// Clears the cached active backend so subsequent operations re-resolve from current connection settings.
    /// </summary>
    void ResetActiveBackend();
}
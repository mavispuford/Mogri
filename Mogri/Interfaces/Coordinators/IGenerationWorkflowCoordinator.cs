using Mogri.Models;

namespace Mogri.Interfaces.Coordinators;

/// <summary>
/// Coordinates backend initialization, resource resolution, permission checks, validation,
/// and generation request preparation for the main generation screen.
/// </summary>
public interface IGenerationWorkflowCoordinator
{
    /// <summary>
    /// Gets whether the currently active backend is initialized.
    /// </summary>
    bool IsBackendInitialized { get; }

    /// <summary>
    /// Gets the capabilities reported by the active backend.
    /// </summary>
    BackendCapabilities Capabilities { get; }

    /// <summary>
    /// Returns the currently selected backend name, defaulting to SD Forge Neo when unset.
    /// </summary>
    string GetSelectedBackendName();

    /// <summary>
    /// Checks whether the active backend server is reachable.
    /// </summary>
    Task<bool> CheckServerAsync(CancellationToken cancellationToken = default);

    /// <summary>
    /// Initializes the selected backend and populates model/profile/resource defaults on <see cref="BackendInitializationRequest.Settings"/>.
    /// </summary>
    Task<BackendInitializationResult> InitializeBackendAsync(BackendInitializationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Ensures notification permission is checked/requested once per session on platforms that require it.
    /// </summary>
    Task EnsureNotificationPermissionAsync();

    /// <summary>
    /// Clones settings, applies client-side image/mask resizing, sanitizes the prompt,
    /// saves checkpoint settings, and builds a <see cref="GenerationTaskRequest"/>.
    /// </summary>
    Task<GenerationPreparationResult> PrepareGenerationRequestAsync(GenerationPreparationRequest request, CancellationToken cancellationToken = default);

    /// <summary>
    /// Validates that the selected model and LoRAs in <paramref name="settings"/> exist on the active backend.
    /// Returns human-readable descriptions of any missing resources.
    /// </summary>
    Task<IReadOnlyList<string>> ValidateSettingsResourcesAsync(PromptSettings settings, CancellationToken cancellationToken = default);

    /// <summary>
    /// Persists checkpoint-specific settings for <paramref name="settings"/> when a model key is present.
    /// </summary>
    void SaveCheckpointSettings(PromptSettings settings);
}

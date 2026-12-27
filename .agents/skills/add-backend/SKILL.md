---
name: add-backend
description: 'Add a new image generation backend implementing IImageGenerationBackend and register it in DI. Use when integrating a new image generation backend or provider, not when modifying existing backend settings or request handling.'
argument-hint: '<BackendName and integration details>'
---

# Add a New Image Generation Backend

Follow the detailed guide in [Docs/HowToAddBackend.md](../../../Docs/HowToAddBackend.md).

## Quick Summary

1. **Create service** in `Mogri/Services/` implementing `IImageGenerationBackend`
   - Set the `Name` property (displayed in Settings UI dropdown)
   - Implement `Capabilities` (`BackendCapabilities`) to accurately describe supported features
   - Implement all required methods (`InitializeAsync`, `TestConnectionAsync`, `DetectModelTypeAsync`, `SubmitImageRequestAsync`, etc.)
   - Implement `IDisposable` when holding `HttpClient`, request adapters, `SemaphoreSlim`, or `CancellationTokenSource` resources

2. **Register** in `Mogri/Registrations/ServiceRegistrations.cs`:
   ```csharp
   builder.Services.AddSingleton<IImageGenerationBackend, {Name}Service>();
   ```
   `BackendRegistry` and `ImageGenerationCoordinator` will automatically pick it up.

3. **Thread safety** — use `CancellationToken` for all async operations, no UI calls from the service

4. **Document** — add or update user-facing backend documentation under `Docs/` (matching `Docs/SdForgeNeo.md` and `Docs/ComfyUI.md`)

5. **Test** — run the app, go to Settings, select the new backend from the dropdown

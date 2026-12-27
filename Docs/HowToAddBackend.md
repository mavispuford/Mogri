# How to Add a New Image Generation Backend

This guide explains how to add support for a new image generation backend (e.g., ComfyUI, Local Diffusion service) to Mogri.

## Architecture

Mogri uses a plugin-style architecture:
1.  **IImageGenerationBackend**: The interface all backends must implement.
2.  **BackendRegistry**: A service that holds all registered backends.
3.  **ImageGenerationCoordinator**: The coordinator consumed by the app, which delegates to the user-selected backend.

## Steps to Add a New Backend

### 1. Implement the Interface

Create a new service class in `Mogri/Services/` that implements `Mogri.Interfaces.Services.IImageGenerationBackend` (which extends `IImageGenerationService`). If the backend holds `HttpClient`, request adapter, `SemaphoreSlim`, or `CancellationTokenSource` instances, implement `IDisposable` as well (`App.xaml.cs` disposes all registered `IImageGenerationBackend` singletons on `Window.Destroying`).

```csharp
using Mogri.Interfaces.Services;
using Mogri.Interfaces.ViewModels;
using Mogri.Models;

namespace Mogri.Services
{
    public class MyNewBackendService : IImageGenerationBackend
    {
        public string Name => "My New Backend"; // Displayed in Settings UI
        public BackendCapabilities Capabilities => BackendCapabilities.None;
        public bool Initialized { get; private set; }

        public async Task InitializeAsync(CancellationToken cancellationToken = default)
        {
            // Connect to your API
            Initialized = true;
        }

        public async Task<BackendConnectionTestResult> TestConnectionAsync(
            BackendConnectionSettings settings,
            CancellationToken cancellationToken = default)
        {
            // Non-mutating connectivity probe using the provided draft settings
            return BackendConnectionTestResult.Success($"Connected to {Name}.");
        }

        public Task<ModelType?> DetectModelTypeAsync(IModelViewModel model, CancellationToken cancellationToken = default)
        {
            // Inspect backend metadata or fall back to ModelTypeHelper.TryInferFromModelIdentity(...)
            return Task.FromResult<ModelType?>(null);
        }

        // Implement all other required methods...
        public async IAsyncEnumerable<ApiResponse> SubmitImageRequestAsync(PromptSettings settings, [EnumeratorCancellation] CancellationToken cancellationToken = default)
        {
            // Yield progress updates and final result
        }
    }
}
```

### 2. Register in ServiceRegistrations.cs

Open `Mogri/Registrations/ServiceRegistrations.cs` and add your service to the DI container **as an `IImageGenerationBackend`**.

```csharp
// In ServiceRegistrations.cs inside RegisterServices method:

// Existing backends
builder.Services.AddSingleton<IImageGenerationBackend, SdForgeNeoService>();
builder.Services.AddSingleton<IImageGenerationBackend, ComfyUiService>();
builder.Services.AddSingleton<IImageGenerationBackend, ComfyCloudService>();

// NEW backend
builder.Services.AddSingleton<IImageGenerationBackend, MyNewBackendService>();
```

### 3. Verify Thread Safety

Ensure your service does **not** assume it is running on the Main Thread.
- Use `CancellationToken` for all async operations.
- Do not make UI calls (like `MainThread.BeginInvokeOnMainThread` or `Shell.Current.DisplayAlertAsync`) inside the service. Exception handling should propagate up or be handled via return values.

### 4. Test

Run the app, go to Settings, and select your new backend from the dropdown. The app will immediately start using it for all generation requests.

# General Architecture Guidelines

These guidelines are for developers and LLMs alike. The goal is to lay out the structure of this app as well as preferred patterns and practices.

## Main Components

This .NET MAUI application follows the MVVM pattern. It consists mainly of these parts:

### Views (Pages, Popups, Controls)
- Registered and tied to a `View Model` interface in `ViewRegistrations.cs`
- These are meant to only contain things pertaining to the visuals of the app
- There is some codebehind code, focused only on view-specific logic (animations, canvas drawing, etc.)
- `Views` should never contain business logic
- `Views` should avoid using `Event Handlers` if possible (bind to `Commands` instead)
- `Views` should always use `x:DataType` (compiled bindings) that point to the `Interface` of the view model, not the implementation
- **Controls**: Reusable UI components (like `ToolControl`) live in the `Controls` namespace. They inherit from `ContentView`, use `BindableProperty` for data input, and generally do not have their own ViewModels.
- **Behaviors**: Complex view interactions (especially animations) are handled via Behaviors (e.g., `CustomAnimationBehavior`) to keep view logic declarative and reusable.
- Popup pages are shown via the `IPopupService`
- Instead of using `Shell.Current` for `DisplayAlertAsync`, `DisplayPromptAsync`, and `DisplayActionSheetAsync`, use `IPopupService`, because its implementation adds additional logic around detecting the topmost page or popup to prevent alert dialogs etc. from displaying underneath popups.

### View Models 
- Exposed via interfaces (ie. `IMainPageViewModel`) and registered in a dependency container in `ViewModelRegistrations.cs`
- This is the glue that ties the views to the business logic, coordinating calls between the view, leaf services, and any orchestration-heavy coordinators
- The aim is not to contain business logic, but to bind Commands and other properties to the view, and to call the `Services` that actually perform the business logic
- The View Model is also supposed to handle `Exceptions` thrown from the `Services`, and display them in a user friendly way
- For example, the user taps a `Save` button, which executes a `SaveCommand`, which calls a `Save()` method on the `View Model`, which calls a `SaveAsync()` method on some `Service`.  The `Service` either succeeds (and returns relevant data to the `ViewModel` class) or throws an exception, which the `View Model` handles in some way (calling a service to display an alert to the user, show/hide a loading spinner, etc.)
- All ViewModels inherit from `BaseViewModel` and `ObservableObject`, leveraging CommunityToolkit source generators (e.g., `[ObservableProperty]`, `[RelayCommand]`) to reduce boilerplate. More specific view models extend other classes as a base. For example,
  - Page view models always extend `PageViewModel`
  - Popup view models always extend `PopupBaseViewModel`
- `View Models` may depend on approved framework adapter services such as `IPopupService`, `INavigationService`, `IToastService`, `IHapticsService`, `IAnimationService`, `IMainThreadService`, `IClipboardService`, and `IPermissionsService`, but multi-step orchestration should move to `Coordinators`
- When a flow needs to sequence multiple services, manage workflow state or cancellation, or mix business work with loading/navigation/toast feedback, move that flow into a `Coordinator`
- `ViewModel` classes should never contain view/business logic

### Coordinators
- Exposed via interfaces and registered separately from leaf services so orchestration stays visible in DI
- Own multi-step workflows that sequence calls across `Services`, `Clients`, `Helpers`, and approved framework adapter services
- Good fit for branch-heavy logic, long-running flows, cancellation ownership, loading state, and backend-selection or navigation orchestration
- Should accept explicit request data and return explicit results when that keeps `ViewModels` thin and testable
- Must not depend on `Views` or `ViewModels` directly

### Services
- Exposed via interfaces (ie. `IFileService`) and registered in a dependency container in `ServiceRegistrations.cs`
- Constructor injected by the `View Models` by their interface, and called by the `View Model`
- Performs leaf business logic and reusable capabilities such as API calls via HTTP clients, file operations, saving app settings, image segmentation, and image operations.
- A `Service` should expose one reusable capability. If a type mostly sequences other services or combines business work with loading/navigation/toast feedback, it belongs in `Coordinators` instead.
- Services managing heavy resources (like `SegmentationService` with AI models) implement `IDisposable` and are responsible for resource cleanup.
- Services may be stateful singletons (e.g., maintaining connection status or loaded models) and are registered as such.
- Long-running background tasks (like image generation) are abstracted behind cross-platform service interfaces, allowing platform-specific implementations (like Android Foreground Services) to continue running when the app is backgrounded.
- `Services` are expected to throw exceptions when errors happen, leaving it to the `View Model` or `Coordinator` to handle them gracefully
- Leaf `Services` should not depend on `Coordinators`, and service-to-service dependencies should be rare and justified

### Framework Adapter Services
- Framework adapter services are a small subset of `Services` whose job is to wrap UI or runtime APIs that should not leak through shared layers
- `IPopupService` is the existing adapter service. `INavigationService`, `IToastService`, `IHapticsService`, `IAnimationService`, `IMainThreadService`, `IClipboardService`, and `IPermissionsService` belong in the same category
- MAUI Essentials interfaces (`IPreferences`, `ISecureStorage`, `IDeviceDisplay`, and `IAppInfo`) are registered directly in `ServiceRegistrations.cs` so non-view layers avoid static `.Default` / `.Current` calls without redundant wrapper services
- `ViewModels` and `Coordinators` may depend on these adapters
- Regular leaf `Services` should generally not depend on them. If a platform boundary still requires one, document that exception explicitly
- Adapter implementations are the approved home for direct `Shell.Current`, `Toast.Make`, `HapticFeedback`, `MainThread`, `Dispatcher`, `Clipboard`, `Permissions`, page animation APIs, `CommunityToolkit.Maui` Popup v2, and similar framework calls

### Clients
- Located in the `Clients` namespace and folder
- Responsible for raw HTTP communication and DTO mapping
- Wraps generated OpenAPI client code or raw HTTP calls
- Separated from `Services` to keep API communication logic distinct from business logic
- `Services` should consume `Clients`; `Services` should NEVER expose `Client` objects or raw DTOs to the `ViewModel`

### Helpers
- Static classes with bite sized methods (extension methods, etc) that perform shared functionality
- In most cases, code that lives in helper classes could probably live in a service instead

### Registrations
- The `Registrations` folder contains registration classes for Coordinators (`CoordinatorRegistrations.cs`), Popups, Services, View Models, and Views
- The registrations tie the `Interfaces` to their `Implementations`
- The application currently uses Microsoft's dependency container
- Registrations are implemented as extension methods on `MauiAppBuilder` (e.g., `.RegisterServices()`, `.RegisterCoordinators()`) to keep `MauiProgram.cs` clean and organized.
- Coordinator registrations live in `CoordinatorRegistrations.cs` so workflow registrations stay distinct from leaf service registrations

### Dependency Injection
- Classes that require things from the dependency container should inject them in their constructor.
- In cases where several instances of a class are required (building up a list, etc.), get them out of the service provider (followed by the `InitWith` pattern) like this:

```csharp
foreach (var item in items) 
{
    // Always pull the interface out of the container
    var viewModel = _serviceProvider.GetService<IExampleViewModel>();

    viewModel.InitWith(item);
}
```

- Example of async variant:

```csharp
foreach (var item in items) 
{
    // Always pull the interface out of the container
    var viewModel = _serviceProvider.GetService<IExampleViewModel>();

    await viewModel.InitWithAsync(item);
}
```

- The above pattern allows async work to happen if necessary, since it is bad practice to do it in the constructor.

### OpenAPI Specs
- The `OpenApiSpecs` folder contains OpenAPI specifications for the APIs that the app targets (for example, the `SdForgeNeo` folder has the openapi specs for SD Forge Neo, and `ComfyUi` for ComfyUI)
- Each OpenAPI spec folder should have a `README.md` file that contains any details about that API spec (gotchas, modifications, commands for code generation, etc.)

## Dependency Direction

The dependency flow is:

- `Views` -> `ViewModels`
- `ViewModels` -> `Coordinators`, leaf `Services`, framework adapter services
- `Coordinators` -> leaf `Services`, `Clients`, `Helpers`, framework adapter services
- Leaf `Services` -> `Clients`, `Helpers`, platform/runtime libraries
- Framework adapter services -> MAUI, CommunityToolkit, and platform UI/runtime APIs
- `Clients` -> generated API clients, HTTP plumbing, DTO mapping
- `Helpers` -> static reusable logic with no DI-managed workflow responsibility

The following directions are intentionally disallowed unless a documented exception says otherwise:

- `Services` -> `Coordinators`
- `Coordinators` -> `ViewModels` or `Views`
- `ViewModels` -> `Clients`
- Non-view layers -> direct `Shell.Current`, `Toast.Make`, `HapticFeedback`, `MainThread`, or `Dispatcher` usage when an approved adapter exists

## Service vs Coordinator Decision Rule

- Keep code in `Services` when it represents one reusable capability, even if it is stateful, resource-heavy, or platform-specific
- Move code to `Coordinators` when it sequences multiple capabilities, owns workflow or cancellation state, switches between backends, or combines business work with loading/navigation/toast/popup feedback
- Treat infrastructure bridges and platform-bound exceptions as explicit exceptions, not silent rule breaks


## Current Exceptions

- `IPermissionsService` currently wraps notification permissions (`PostNotifications`); `AndroidFileService` still calls MAUI `Permissions` directly for storage/photos and uses `IPopupService` for gallery save-failure alerts, while `IosFileService` uses `IPopupService` for Photo Library permission-denied alerts

## Key Frameworks & Libraries
- **CommunityToolkit.Mvvm**: Heavily used for MVVM implementation (Source Generators for Observables and Commands)
- **SkiaSharp**: Used for high-performance 2D graphics and image manipulation
- **CommunityToolkit.Maui (Popup v2)**: Manages popup windows and modal interactions
- **Microsoft.ML.OnnxRuntime**: Powers the on-device AI inference capabilities

## On-Device Inference
- The application performs hybrid processing: heavy generation on the server, but segmentation/masking locally
- Uses `Microsoft.ML.OnnxRuntime` to run models (like SAM - Segment Anything Model) directly on the device
- Models are loaded from `Resources/Raw` as `.onnx` files
- Inference sessions should be managed carefully to preserve memory and performance; `SegmentationService` (EdgeSAM) and `AotGanPatchService` lazy-load on demand and expose `UnloadModel()` to release native memory on page navigation or backgrounding

## Platform Specifics
- Platform-specific implementations live in the `Platforms/` folder or within handler mappings in `MauiProgram.cs`
- Platform-specific services (e.g., Android Foreground Services) override default cross-platform implementations in `ServiceRegistrations.cs` using compiler directives (`#if ANDROID`).
- Custom handlers (e.g., removing underlines from Android inputs) are configured in `MauiProgram.cs`

## Configuration & Settings
- Non-sensitive app settings are persisted using native `Preferences`
- Per-backend connection settings (server URLs, custom auth header names, and credentials) are managed by `IBackendConnectionSettingsService`, which stores non-secret values per backend in `Preferences` and keeps sensitive credentials (`AuthHeaderValue`, `ComfyCloudApiKey`) in `SecureStorage` with a one-time migration from legacy plaintext keys
- `SettingsHelper` provides shared helpers for combining prompt settings and styles

## Serialization & Release Compatibility
- Persisted app-owned state uses source-generated `System.Text.Json` metadata (`MogriJsonSerializerContext`, `LoraMetadataCacheJsonContext`, `ModelMetadataCacheJsonContext`, `PngMetadataJsonSerializerContext`) rather than reflection-based serialization; `Newtonsoft.Json` is not used.
- LiteDB entities (`HistoryEntity`, `PromptStyleEntity`) are preserved for Release/trimming via explicit `BsonMapper` definitions in `LiteDbMapperFactory` (`[DynamicDependency]`), `[DynamicallyAccessedMembers]` on the entity classes, and `Mogri/Linker.xml` (`<TrimmerRootDescriptor>`).
- This is especially important for Release builds, where trimming and other Release optimizations can remove metadata that reflection-based serializers expect to discover at runtime.
- High-risk cases include interface-typed properties or collections, runtime type dispatch, and external framework types such as `SkiaSharp.SKPoint`.
- Prefer flattened DTOs for persistence formats when possible instead of serializing ViewModel graphs or interface-heavy object graphs directly.
- When a shared persistence path must serialize interface-typed members, keep the supported concrete types explicit and centralized.
- Persistence changes should be validated in a Release build on the target platform when feasible, because Debug builds and emulators can mask trim-sensitive serialization issues.

## Builds
- When building, the goal is always to have 0 Warnings and (obviously) 0 Errors.

## Naming
The following naming conventions are used in this application:
- **Interfaces**: `IPascalCase` (e.g., `IImageService`)
- **Classes, Structs, Enums, Events**: `PascalCase` (e.g., `MainPageViewModel`)
- **Properties**: `PascalCase` (e.g., `IsLoading`)
- **Public & Protected Methods**: `PascalCase` (e.g., `InitializeAsync`)
- **Private Methods**: `camelCase` (e.g., `loadItems`)
- **Private Fields**: `_camelCase` with underscore prefix (e.g., `_fileService`)
- **Local Variables & Parameters**: `camelCase` (e.g., `settings`)
- **Constants**: `PascalCase` (e.g., `MaxRetries`)
- **Async Methods**: Always end with `Async` suffix (e.g. `SaveSettingsAsync()`)

## Other Patterns
- One file per class/interface/enum/etc. (avoid having multiple declarations in a single file)
- Enums should also be defined in their own file in the `Enums` folder
- Use `var` in all cases where it makes sense
- Avoid conversational comments. Comments should be useful, explaining why a change was made in a succinct way.
- Add Summary XML comments to classes, interfaces, enums, etc., explaining their purpose at a high level and any caveats to be aware of.

## Branching & Releases

This project follows **GitHub Flow**:

1. **Feature branches** are created from `main` for all changes (e.g., `feature/version-display`, `fix/clipboard-crash`)
2. **Pull Requests** target `main` and are merged via **Squash & Merge** to keep history clean
3. **Releases** are created by tagging `main` with a semver tag (e.g., `v1.2.3`)
   - Tags trigger CI builds that produce versioned Android (signed APK/AAB) and iOS (unsigned IPA) artifacts
   - The tag version is injected into the app binary at build time

### Versioning

- **Display version** (`ApplicationDisplayVersion`): Semantic version matching the git tag (e.g., `1.2.3`). Defaults to `1.0.0-local` for local dev builds.
- **Build number** (`ApplicationVersion`): Auto-incremented by CI using `github.run_number`. Defaults to `1` locally.
- Both are overridable via MSBuild properties: `-p:ApplicationDisplayVersion=x.y.z -p:ApplicationVersion=N`

## Memory Management

### MemoryToolkit.Maui
This project uses [MemoryToolkit.Maui](https://github.com/AdamEssenmacher/MemoryToolkit.Maui) for automated view lifecycle management:
- **`TearDownBehavior.Cascade`** (all builds): Applied in `BasePage`. Automatically clears `BindingContext`, disconnects handlers, and compartmentalizes leaks when pages are popped.
- **`LeakMonitorBehavior.Cascade`** (debug builds only): Applied in `BasePage` under `#if DEBUG`. Detects leaked views at runtime and logs warnings.
- **`UseMemoryToolkit()`** (debug builds only): Configured in `MauiProgram.cs` for runtime leak detection and warnings.
- For Shell tab pages, TearDownBehavior is naturally suppressed around tab switching, allowing tabs to remain alive without premature teardown.

### Event Subscriptions
- Subscribe to singleton service events in lifecycle methods (`OnNavigatedToAsync`), not constructors
- Always unsubscribe in the corresponding teardown method (`OnNavigatedFromAsync`)
- Avoid lambda event handlers on long-lived objects — use named methods so they can be unsubscribed

### IDisposable Resources
- Services holding unmanaged resources (ONNX sessions, native memory) must implement `IDisposable`
- Singleton service disposal happens in `App.xaml.cs` via `Window.Destroying` (`IPatchService`, `ISegmentationService`, `IHistoryService`, `IPromptStyleService`, `ICanvasHistoryService`, and all `IImageGenerationBackend` singletons)
- `SkiaSharp` objects (`SKBitmap`, `SKImage`, `SKCanvas`, `SKPaint`) must be disposed — use `using` statements

### Timers
- `System.Threading.Timer` instances must be disposed in page/control lifecycle (`OnDisappearing` or `Unloaded`)
- Always null-check and null-out timer fields after disposal

### CancellationTokenSource
- Always dispose a CTS after cancelling it: `cts.Cancel(); cts.Dispose();`

## Canvas Implementation Map

The canvas feature is one of the largest and most change-prone parts of the app, so both the page and its view model are split into partial classes by concern.

### CanvasPage
- `Views/CanvasPage/CanvasPage.xaml.cs`: root partial for bindable properties, collection subscriptions, surface invalidation, compiled binding setup, page lifecycle wiring, and layout wiring
- `Views/CanvasPage/CanvasPage.Touch.cs`: non-text touch routing for brush, eraser, magic wand, eyedropper, and bounding-box interactions
- `Views/CanvasPage/CanvasPage.TextInteraction.cs`: text hit-testing, selection state, tap handling, drag, scale, and rotation gestures (with shared state in `Views/CanvasPage/CanvasPageTextInteractionState.cs`)
- `Views/CanvasPage/CanvasPage.Rendering.cs`: Skia paint callbacks, temporary overlay drawing, and render preparation for save workflows
- `Views/CanvasPage/CanvasPage.Chrome.cs`: action tray animation, slider chrome, timers, haptics, and tool-context button visibility helpers

The page still owns only view-specific behavior. Deterministic text rendering and hit-testing live in helpers such as `CanvasTextRenderer` and `CanvasTextHitTester` so the interaction flow can stay readable.

### CanvasPageViewModel
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.cs`: root partial for injected services, observable properties, tool setup, and shared canvas state
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.Workflows.cs`: save, send, crop, flatten, patch, and workflow payload preparation orchestration
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.Navigation.cs`: incoming query handling plus applying or stitching returned canvas results
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.TextAndHistory.cs`: undo/history flow, text add/edit/delete/duplicate actions, history popup coordination, and the editing-state helpers those flows depend on
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.SourceImage.cs`: source-image changes, palette extraction, persisted overlay restore, autosave cleanup, media replacement, and bitmap decoding
- `ViewModels/Pages/CanvasPage/CanvasPageViewModel.Segmentation.cs`: segmentation model readiness, interactive mask commands, and segmentation state resets

Canvas-action-driven workflow layers and patch masks are produced by `ICanvasActionBitmapService`, while `ICanvasBitmapService` still owns pure bitmap composition, cropping, mask conversion, and stitching.

Keep the view model orchestration-focused. Reusable bitmap composition belongs in `ICanvasBitmapService`, and reusable encoded image payload preparation belongs in helpers such as `ImagePayloadHelper` when the logic is pure and shared.

The broadest remaining canvas partial is `CanvasPageViewModel.Workflows.cs`, but an additional viewmodel split is not currently justified. After consolidating the editing/history helpers, source-image lifecycle handling, segmentation handling, and canvas-action bitmap generation, the remaining breadth is mostly orchestration over the same observable canvas session. Revisit another split only if workflows or navigation paths grow a separate lifecycle that no longer shares most of the same state.

When changing canvas behavior, start in the partial that directly owns the concern instead of scanning every canvas file. The root partials should act as the first navigation stop and the sibling partials should stay narrow enough that a single file usually answers one class of questions.
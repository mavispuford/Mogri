using Microsoft.Maui.Storage;
using Mogri.Interfaces.Services;

namespace Mogri.Services;

/// <summary>
/// Image generation backend for Comfy Cloud, reusing <see cref="ComfyUiService"/> with API key authentication.
/// </summary>
public class ComfyCloudService : ComfyUiService
{
    public override string Name => Constants.BackendNames.ComfyCloud;

    protected override bool UsesComfyCloudApiKey => true;

    // Comfy Cloud does not expose the local /api/view_metadata/* endpoints.
    protected override bool SupportsLoraMetadataEndpoint => false;

    protected override bool SupportsModelMetadataEndpoint => false;

    public ComfyCloudService(
        IHttpClientFactory httpClientFactory,
        IServiceProvider serviceProvider,
        ILoraMetadataCacheService loraMetadataCacheService,
        IModelMetadataCacheService modelMetadataCacheService,
        IBackendConnectionSettingsService connectionSettingsService,
        IPreferences preferences)
        : base(httpClientFactory, serviceProvider, loraMetadataCacheService, modelMetadataCacheService, connectionSettingsService, preferences)
    {
    }
}

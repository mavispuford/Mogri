using Mogri.Interfaces.Services;

namespace Mogri.Services;

public class ComfyCloudService : ComfyUiService
{
    public override string Name => "Comfy Cloud";

    // Comfy Cloud does not expose the local /api/view_metadata/loras endpoint.
    protected override bool SupportsLoraMetadataEndpoint => false;

    public ComfyCloudService(
        IHttpClientFactory httpClientFactory,
        IServiceProvider serviceProvider,
        ILoraMetadataCacheService loraMetadataCacheService)
        : base(httpClientFactory, serviceProvider, loraMetadataCacheService)
    {
    }
}

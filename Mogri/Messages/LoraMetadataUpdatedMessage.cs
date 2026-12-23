using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Mogri.Messages;

/// <summary>
/// Sent when background LoRA base-model metadata prefetching updates entries for a backend.
/// The message value is the backend name.
/// </summary>
public class LoraMetadataUpdatedMessage : ValueChangedMessage<string>
{
    public LoraMetadataUpdatedMessage(string backendName) : base(backendName)
    {
    }
}

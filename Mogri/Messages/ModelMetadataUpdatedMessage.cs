using CommunityToolkit.Mvvm.Messaging.Messages;

namespace Mogri.Messages;

/// <summary>
/// Sent when background model type metadata prefetching updates entries for a backend.
/// The message value is the backend name.
/// </summary>
public class ModelMetadataUpdatedMessage : ValueChangedMessage<string>
{
    public ModelMetadataUpdatedMessage(string backendName) : base(backendName)
    {
    }
}

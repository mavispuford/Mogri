namespace Mogri.Models;

/// <summary>
/// Represents the output images collected from a completed or interrupted ComfyUI prompt execution.
/// </summary>
public sealed class ComfyUiExecutionOutput
{
    public IReadOnlyList<ComfyUiOutputImage> Images { get; }

    public ComfyUiExecutionOutput(IReadOnlyList<ComfyUiOutputImage>? images)
    {
        Images = images ?? Array.Empty<ComfyUiOutputImage>();
    }
}

namespace Mogri.Models;

/// <summary>
/// Represents an output image reference emitted by a ComfyUI execution event.
/// </summary>
public sealed record ComfyUiOutputImage(string Filename, string Subfolder = "", string Type = "output");

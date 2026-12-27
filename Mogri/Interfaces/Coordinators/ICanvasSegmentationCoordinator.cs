using Mogri.Models;
using SkiaSharp;

namespace Mogri.Interfaces.Coordinators;

/// <summary>
/// Coordinates segmentation image readiness, latest-wins setup, and interactive mask operations.
/// </summary>
public interface ICanvasSegmentationCoordinator
{
    event EventHandler<CanvasSegmentationImageStateChangedEventArgs>? ImageStateChanged;

    bool HasSegmentationImage { get; }

    Task SetImageAsync(SKBitmap bitmap);

    void InvalidateImage();

    Task UnloadAsync();

    Task WaitForPendingSetImageAsync(CancellationToken cancellationToken = default);

    Task<CanvasSegmentationMaskUpdateResult?> DoSegmentationAsync(CanvasSegmentationRequest request);

    Task<CanvasSegmentationMaskUpdateResult?> InvertMaskAsync(CanvasSegmentationInvertRequest request);

    Task<SKBitmap?> ApplyPaddingAsync(int padding);

    Task<SKBitmap?> CreateMaskBitmapFromSegmentationAsync(SKBitmap segmentationBitmap);

    void Reset();
}
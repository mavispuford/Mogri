using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Maui.Storage;
using Mogri.Interfaces.Services;
using Mogri.Models;
using Mogri.ViewModels;
using SkiaSharp;
using Mogri.Json;

namespace Mogri.Services;

/// <summary>
/// Implements canvas history tracking by writing bitmap snapshots and serialized 
/// canvas actions to the file system's CacheDirectory.
/// </summary>
public class CanvasHistoryService : ICanvasHistoryService, IDisposable
{
    private const int MaxSnapshots = 15;
    private readonly string _snapshotDirectory;
    private readonly SemaphoreSlim _lock = new(1, 1);
    private readonly Dictionary<string, CanvasSnapshot> _snapshots = new();
    private readonly List<string> _insertionOrder = new();
    private bool _directoryInitialized;
    private bool _disposed;
    private int _count;

    public CanvasHistoryService(string? snapshotDirectory = null)
    {
        _snapshotDirectory = snapshotDirectory ?? Path.Combine(FileSystem.CacheDirectory, "canvas_history");
    }

    public int Count => Volatile.Read(ref _count);

    public async Task<string> SaveSnapshotAsync(SKBitmap bitmap, IList<CanvasActionViewModel>? canvasActions = null, IList<TextElementViewModel>? textElements = null)
    {
        ArgumentNullException.ThrowIfNull(bitmap);

        // Clone synchronously before any await so background encoding cannot race with SourceBitmap or mask disposal.
        using var bitmapSnapshot = bitmap.Copy()
            ?? throw new InvalidOperationException("Failed to clone canvas bitmap for history snapshot.");

        var hasActionsOrText = (canvasActions != null && canvasActions.Count > 0) || (textElements != null && textElements.Count > 0);
        List<SegmentationMaskViewModel>? clonedSegmentationMasks = null;
        MaskViewModel? wrapper = null;

        if (hasActionsOrText)
        {
            clonedSegmentationMasks = canvasActions?
                .OfType<SegmentationMaskViewModel>()
                .Select(mask => (SegmentationMaskViewModel)mask.Clone())
                .ToList() ?? new();

            wrapper = new MaskViewModel
            {
                Lines = canvasActions?.OfType<MaskLineViewModel>().ToList() ?? new(),
                SegmentationMasks = clonedSegmentationMasks,
                Snapshots = canvasActions?.OfType<SnapshotCanvasActionViewModel>().ToList() ?? new(),
                TextSnapshots = canvasActions?.OfType<TextSnapshotCanvasActionViewModel>().ToList() ?? new(),
                TextElements = textElements?.ToList() ?? new()
            };
        }

        try
        {
            await _lock.WaitAsync();
            try
            {
                ObjectDisposedException.ThrowIf(_disposed, this);
                await ensureSnapshotDirectoryInitializedLockedAsync();

                string snapshotId = Guid.NewGuid().ToString();
                string bitmapFilePath = Path.Combine(_snapshotDirectory, $"{snapshotId}.png");
                string? actionsFilePath = null;

                await Task.Run(() =>
                {
                    using var image = SKImage.FromBitmap(bitmapSnapshot);
                    using var data = image?.Encode(SKEncodedImageFormat.Png, 100)
                        ?? throw new InvalidOperationException("Failed to encode canvas snapshot bitmap to PNG.");
                    using var stream = File.OpenWrite(bitmapFilePath);
                    data.SaveTo(stream);
                });

                if (wrapper != null)
                {
                    actionsFilePath = Path.Combine(_snapshotDirectory, $"{snapshotId}.actions.json");

                    try
                    {
                        await Task.Run(() =>
                        {
                            var json = JsonSerializer.Serialize(wrapper, MogriJsonSerializer.Options);
                            File.WriteAllText(actionsFilePath, json);
                        });
                    }
                    catch
                    {
                        if (File.Exists(bitmapFilePath))
                        {
                            File.Delete(bitmapFilePath);
                        }

                        if (File.Exists(actionsFilePath))
                        {
                            File.Delete(actionsFilePath);
                        }

                        throw;
                    }
                }

                var snapshot = new CanvasSnapshot
                {
                    BitmapFilePath = bitmapFilePath,
                    ActionsFilePath = actionsFilePath
                };

                _snapshots[snapshotId] = snapshot;
                _insertionOrder.Add(snapshotId);
                Volatile.Write(ref _count, _snapshots.Count);

                enforceSnapshotLimitLocked();

                return snapshotId;
            }
            finally
            {
                _lock.Release();
            }
        }
        finally
        {
            if (clonedSegmentationMasks != null)
            {
                foreach (var mask in clonedSegmentationMasks)
                {
                    mask.Dispose();
                }
            }
        }
    }

    public async Task<(SKBitmap? Bitmap, List<CanvasActionViewModel>? CanvasActions, List<TextElementViewModel>? TextElements)> RestoreSnapshotAsync(string snapshotId)
    {
        await _lock.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);

            if (!_snapshots.TryGetValue(snapshotId, out var snapshot))
            {
                return (null, null, null);
            }

            SKBitmap? bitmap = null;
            List<CanvasActionViewModel>? actions = null;
            List<TextElementViewModel>? textElements = null;

            if (File.Exists(snapshot.BitmapFilePath))
            {
                await Task.Run(() =>
                {
                    using var stream = File.OpenRead(snapshot.BitmapFilePath);
                    using var codec = SKCodec.Create(stream);
                    if (codec == null)
                    {
                        return;
                    }

                    var info = new SKImageInfo
                    {
                        AlphaType = SKAlphaType.Unpremul,
                        ColorSpace = codec.Info.ColorSpace,
                        ColorType = codec.Info.ColorType,
                        Height = codec.Info.Height,
                        Width = codec.Info.Width,
                    };
                    bitmap = SKBitmap.Decode(codec, info);
                });
            }

            if (snapshot.ActionsFilePath != null && File.Exists(snapshot.ActionsFilePath))
            {
                var actionsFilePath = snapshot.ActionsFilePath;
                (actions, textElements) = await Task.Run(() =>
                {
                    var json = File.ReadAllText(actionsFilePath);
                    var wrapper = JsonSerializer.Deserialize<MaskViewModel>(json, MogriJsonSerializer.Options);
                    if (wrapper == null)
                    {
                        return ((List<CanvasActionViewModel>?)null, (List<TextElementViewModel>?)null);
                    }

                    var restoredActions = new List<CanvasActionViewModel>();

                    if (wrapper.Lines != null)
                    {
                        restoredActions.AddRange(wrapper.Lines);
                    }

                    if (wrapper.SegmentationMasks != null)
                    {
                        restoredActions.AddRange(wrapper.SegmentationMasks);
                    }

                    if (wrapper.Snapshots != null)
                    {
                        restoredActions.AddRange(wrapper.Snapshots);
                    }

                    if (wrapper.TextSnapshots != null)
                    {
                        restoredActions.AddRange(wrapper.TextSnapshots);
                    }

                    restoredActions.Sort((a, b) => a.Order.CompareTo(b.Order));
                    var restoredTextElements = wrapper.TextElements?.OrderBy(textElement => textElement.Order).ToList();
                    return ((List<CanvasActionViewModel>?)restoredActions, restoredTextElements);
                });
            }

            deleteSnapshotLocked(snapshotId);

            return (bitmap, actions, textElements);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task DeleteSnapshotAsync(string snapshotId)
    {
        await _lock.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            deleteSnapshotLocked(snapshotId);
        }
        finally
        {
            _lock.Release();
        }
    }

    public async Task ClearAllAsync()
    {
        await _lock.WaitAsync();
        try
        {
            ObjectDisposedException.ThrowIf(_disposed, this);
            _snapshots.Clear();
            _insertionOrder.Clear();
            Volatile.Write(ref _count, 0);

            await Task.Run(() =>
            {
                if (Directory.Exists(_snapshotDirectory))
                {
                    Directory.Delete(_snapshotDirectory, true);
                }

                Directory.CreateDirectory(_snapshotDirectory);
            });

            _directoryInitialized = true;
        }
        finally
        {
            _lock.Release();
        }
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _lock.Wait();
        try
        {
            if (_disposed)
            {
                return;
            }

            _disposed = true;
            _snapshots.Clear();
            _insertionOrder.Clear();
            Volatile.Write(ref _count, 0);
        }
        finally
        {
            _lock.Release();
        }

        _lock.Dispose();
    }

    private async Task ensureSnapshotDirectoryInitializedLockedAsync()
    {
        if (_directoryInitialized)
        {
            return;
        }

        await Task.Run(() =>
        {
            // Clear orphaned snapshots from previous sessions since in-memory state is empty on launch
            if (Directory.Exists(_snapshotDirectory))
            {
                Directory.Delete(_snapshotDirectory, true);
            }

            Directory.CreateDirectory(_snapshotDirectory);
        });

        _directoryInitialized = true;
    }

    private void deleteSnapshotLocked(string snapshotId)
    {
        if (_snapshots.Remove(snapshotId, out var snapshot))
        {
            _insertionOrder.Remove(snapshotId);
            Volatile.Write(ref _count, _snapshots.Count);

            if (File.Exists(snapshot.BitmapFilePath))
            {
                File.Delete(snapshot.BitmapFilePath);
            }

            if (snapshot.ActionsFilePath != null && File.Exists(snapshot.ActionsFilePath))
            {
                File.Delete(snapshot.ActionsFilePath);
            }
        }
    }

    private void enforceSnapshotLimitLocked()
    {
        while (_snapshots.Count > MaxSnapshots && _insertionOrder.Count > 0)
        {
            var oldestId = _insertionOrder[0];
            deleteSnapshotLocked(oldestId);
        }
    }
}

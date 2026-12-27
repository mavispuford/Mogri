using System.Text.Json;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Json;
using Mogri.Models;

namespace Mogri.Services;

/// <summary>
/// File-backed persistent cache for resolved model type classifications grouped by server URL.
/// A <see langword="null"/> entry indicates metadata was checked and no model type was detected.
/// </summary>
public class ModelMetadataCacheService : IModelMetadataCacheService
{
    private const string CacheFileName = "model_metadata_cache.json";

    private readonly string _filePath;
    private readonly SemaphoreSlim _fileGate = new(1, 1);
    private Dictionary<string, Dictionary<string, ModelType?>>? _cachedEntries;

    public ModelMetadataCacheService(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(FileSystem.AppDataDirectory, CacheFileName);
    }

    public async Task<Dictionary<string, ModelType?>> LoadAsync(string serverKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serverKey))
        {
            return new Dictionary<string, ModelType?>(StringComparer.OrdinalIgnoreCase);
        }

        var normalizedServerKey = normalizeServerKey(serverKey);

        await _fileGate.WaitAsync(cancellationToken);
        try
        {
            var allEntries = await getOrLoadAllLockedAsync(cancellationToken);
            if (allEntries.TryGetValue(normalizedServerKey, out var serverEntries) && serverEntries != null)
            {
                return new Dictionary<string, ModelType?>(serverEntries, StringComparer.OrdinalIgnoreCase);
            }

            return new Dictionary<string, ModelType?>(StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            _fileGate.Release();
        }
    }

    public async Task SaveAsync(
        string serverKey,
        IReadOnlyDictionary<string, ModelType?> entries,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serverKey))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(entries);

        var normalizedServerKey = normalizeServerKey(serverKey);

        await _fileGate.WaitAsync(cancellationToken);
        try
        {
            var allEntries = await getOrLoadAllLockedAsync(cancellationToken);
            var updatedServerEntries = new Dictionary<string, ModelType?>(entries, StringComparer.OrdinalIgnoreCase);
            var serversToWrite = new Dictionary<string, Dictionary<string, ModelType?>>(allEntries, StringComparer.OrdinalIgnoreCase)
            {
                [normalizedServerKey] = updatedServerEntries
            };

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = _filePath + ".tmp";
            var document = new ModelMetadataCacheDocument
            {
                Version = ModelMetadataCacheDocument.CurrentVersion,
                Servers = serversToWrite
            };

            try
            {
                await using (var stream = File.Create(tempPath))
                {
                    await JsonSerializer.SerializeAsync(
                        stream,
                        document,
                        ModelMetadataCacheJsonContext.Default.ModelMetadataCacheDocument,
                        cancellationToken);
                }

                File.Move(tempPath, _filePath, overwrite: true);
                allEntries[normalizedServerKey] = updatedServerEntries;
            }
            catch
            {
                try
                {
                    if (File.Exists(tempPath))
                    {
                        File.Delete(tempPath);
                    }
                }
                catch
                {
                    // Best-effort cleanup of incomplete temp file.
                }

                throw;
            }
        }
        finally
        {
            _fileGate.Release();
        }
    }

    private async Task<Dictionary<string, Dictionary<string, ModelType?>>> getOrLoadAllLockedAsync(CancellationToken cancellationToken)
    {
        if (_cachedEntries != null)
        {
            return _cachedEntries;
        }

        _cachedEntries = await readAllAsync(cancellationToken);
        return _cachedEntries;
    }

    private async Task<Dictionary<string, Dictionary<string, ModelType?>>> readAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new Dictionary<string, Dictionary<string, ModelType?>>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var loaded = await JsonSerializer.DeserializeAsync(
                stream,
                ModelMetadataCacheJsonContext.Default.ModelMetadataCacheDocument,
                cancellationToken);

            var normalized = new Dictionary<string, Dictionary<string, ModelType?>>(StringComparer.OrdinalIgnoreCase);
            if (loaded == null || loaded.Version != ModelMetadataCacheDocument.CurrentVersion || loaded.Servers == null)
            {
                return normalized;
            }

            foreach (var entry in loaded.Servers)
            {
                if (string.IsNullOrWhiteSpace(entry.Key) || entry.Value == null)
                {
                    continue;
                }

                normalized[normalizeServerKey(entry.Key)] =
                    new Dictionary<string, ModelType?>(entry.Value, StringComparer.OrdinalIgnoreCase);
            }

            return normalized;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new Dictionary<string, Dictionary<string, ModelType?>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string normalizeServerKey(string serverKey)
    {
        return serverKey.Trim().TrimEnd('/');
    }
}

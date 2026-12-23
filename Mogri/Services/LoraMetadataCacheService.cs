using System.Text.Json;
using Mogri.Enums;
using Mogri.Interfaces.Services;
using Mogri.Json;
using Mogri.Models;

namespace Mogri.Services;

/// <summary>
/// File-backed persistent cache for resolved LoRA base-model classifications grouped by server URL.
/// </summary>
public class LoraMetadataCacheService : ILoraMetadataCacheService
{
    private const string CacheFileName = "lora_metadata_cache.json";

    private readonly string _filePath;
    private readonly SemaphoreSlim _fileGate = new(1, 1);

    public LoraMetadataCacheService(string? filePath = null)
    {
        _filePath = filePath ?? Path.Combine(FileSystem.AppDataDirectory, CacheFileName);
    }

    public async Task<Dictionary<string, LoraBaseModel>> LoadAsync(string serverKey, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(serverKey))
        {
            return new Dictionary<string, LoraBaseModel>(StringComparer.OrdinalIgnoreCase);
        }

        var normalizedServerKey = normalizeServerKey(serverKey);

        await _fileGate.WaitAsync(cancellationToken);
        try
        {
            var allEntries = await readAllAsync(cancellationToken);
            if (allEntries.TryGetValue(normalizedServerKey, out var serverEntries) && serverEntries != null)
            {
                return new Dictionary<string, LoraBaseModel>(serverEntries, StringComparer.OrdinalIgnoreCase);
            }

            return new Dictionary<string, LoraBaseModel>(StringComparer.OrdinalIgnoreCase);
        }
        finally
        {
            _fileGate.Release();
        }
    }

    public async Task SaveAsync(
        string serverKey,
        IReadOnlyDictionary<string, LoraBaseModel> entries,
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
            var allEntries = await readAllAsync(cancellationToken);
            allEntries[normalizedServerKey] = new Dictionary<string, LoraBaseModel>(entries, StringComparer.OrdinalIgnoreCase);

            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = _filePath + ".tmp";
            var document = new LoraMetadataCacheDocument
            {
                Version = LoraMetadataCacheDocument.CurrentVersion,
                Servers = allEntries
            };

            try
            {
                await using (var stream = File.Create(tempPath))
                {
                    await JsonSerializer.SerializeAsync(
                        stream,
                        document,
                        LoraMetadataCacheJsonContext.Default.LoraMetadataCacheDocument,
                        cancellationToken);
                }

                File.Move(tempPath, _filePath, overwrite: true);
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

    private async Task<Dictionary<string, Dictionary<string, LoraBaseModel>>> readAllAsync(CancellationToken cancellationToken)
    {
        if (!File.Exists(_filePath))
        {
            return new Dictionary<string, Dictionary<string, LoraBaseModel>>(StringComparer.OrdinalIgnoreCase);
        }

        try
        {
            await using var stream = File.OpenRead(_filePath);
            var loaded = await JsonSerializer.DeserializeAsync(
                stream,
                LoraMetadataCacheJsonContext.Default.LoraMetadataCacheDocument,
                cancellationToken);

            var normalized = new Dictionary<string, Dictionary<string, LoraBaseModel>>(StringComparer.OrdinalIgnoreCase);
            if (loaded == null || loaded.Version != LoraMetadataCacheDocument.CurrentVersion || loaded.Servers == null)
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
                    new Dictionary<string, LoraBaseModel>(entry.Value, StringComparer.OrdinalIgnoreCase);
            }

            return normalized;
        }
        catch (Exception ex) when (ex is JsonException or IOException or UnauthorizedAccessException or NotSupportedException)
        {
            return new Dictionary<string, Dictionary<string, LoraBaseModel>>(StringComparer.OrdinalIgnoreCase);
        }
    }

    private static string normalizeServerKey(string serverKey)
    {
        return serverKey.Trim().TrimEnd('/');
    }
}

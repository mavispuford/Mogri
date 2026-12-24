using System.Text.Json;
using Mogri.Interfaces.Services;
using Mogri.Json;
using Mogri.Models;

namespace Mogri.Services
{
    /// <summary>
    /// Persists user prompt presets to a JSON file using serialized, atomic writes.
    /// </summary>
    public class PresetService : IPresetService
    {
        private const string PresetsFileName = "presets.json";
        private const int DefaultBufferSize = 81920;

        private readonly string _filePath;
        private readonly JsonSerializerOptions _serializerOptions;
        private readonly SemaphoreSlim _semaphore = new(1, 1);
        private Dictionary<string, PromptSettings> _presets = new();
        private bool _isInitialized;

        public PresetService()
            : this(Path.Combine(FileSystem.AppDataDirectory, PresetsFileName), MogriJsonSerializer.Options)
        {
        }

        internal PresetService(string filePath, JsonSerializerOptions? serializerOptions = null)
        {
            _filePath = filePath;
            _serializerOptions = serializerOptions ?? MogriJsonSerializer.Options;
        }

        private async Task initializeAsync()
        {
            if (_isInitialized) return;

            if (File.Exists(_filePath))
            {
                try
                {
                    await using var stream = File.OpenRead(_filePath);
                    var loaded = await JsonSerializer.DeserializeAsync<Dictionary<string, PromptSettings>>(stream, _serializerOptions).ConfigureAwait(false);
                    if (loaded != null)
                        _presets = loaded;
                }
                catch
                {
                    // Keep empty dictionary
                }
            }

            _isInitialized = true;
        }

        private async Task saveToFileAsync()
        {
            var directory = Path.GetDirectoryName(_filePath);
            if (!string.IsNullOrWhiteSpace(directory))
            {
                Directory.CreateDirectory(directory);
            }

            var tempPath = $"{_filePath}.tmp";
            try
            {
                await using (var stream = new FileStream(
                    tempPath,
                    FileMode.Create,
                    FileAccess.Write,
                    FileShare.None,
                    DefaultBufferSize,
                    useAsync: true))
                {
                    await JsonSerializer.SerializeAsync(stream, _presets, _serializerOptions).ConfigureAwait(false);
                    await stream.FlushAsync().ConfigureAwait(false);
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

        public async Task<List<string>> GetPresetsAsync()
        {
            await _semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                await initializeAsync().ConfigureAwait(false);
                return _presets.Keys.OrderBy(k => k).ToList();
            }
            finally
            {
                _semaphore.Release();
            }
        }

        public async Task SavePresetAsync(string name, PromptSettings settings)
        {
            await _semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                await initializeAsync().ConfigureAwait(false);

                // Clone to avoid reference issues
                var settingsClone = settings.Clone();

                // Clear out properties that we don't want to save
                settingsClone.InitImage = string.Empty;
                settingsClone.InitImageThumbnail = string.Empty;
                settingsClone.Mask = string.Empty;

                var hadPrevious = _presets.TryGetValue(name, out var previousSettings);
                _presets[name] = settingsClone;

                try
                {
                    await saveToFileAsync().ConfigureAwait(false);
                }
                catch
                {
                    if (hadPrevious && previousSettings != null)
                    {
                        _presets[name] = previousSettings;
                    }
                    else
                    {
                        _presets.Remove(name);
                    }

                    throw;
                }
            }
            finally
            {
                _semaphore.Release();
            }
        }

        public async Task DeletePresetAsync(string name)
        {
            await _semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                await initializeAsync().ConfigureAwait(false);

                if (!_presets.TryGetValue(name, out var previousSettings))
                {
                    return;
                }

                _presets.Remove(name);

                try
                {
                    await saveToFileAsync().ConfigureAwait(false);
                }
                catch
                {
                    _presets[name] = previousSettings;
                    throw;
                }
            }
            finally
            {
                _semaphore.Release();
            }
        }

        public async Task<PromptSettings?> LoadPresetAsync(string name)
        {
            await _semaphore.WaitAsync().ConfigureAwait(false);
            try
            {
                await initializeAsync().ConfigureAwait(false);

                if (_presets.TryGetValue(name, out var settings))
                {
                    return settings.Clone();
                }

                return null;
            }
            finally
            {
                _semaphore.Release();
            }
        }
    }
}

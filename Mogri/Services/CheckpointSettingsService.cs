using System.Text.Json;
using Microsoft.Maui.Storage;
using Mogri.Json;
using Mogri.Interfaces.Services;
using Mogri.Models;

namespace Mogri.Services;

public class CheckpointSettingsService : ICheckpointSettingsService
{
    private const string PreferenceKeyPrefix = "CheckpointSettings:";
    private readonly IPreferences _preferences;

    public CheckpointSettingsService(IPreferences preferences)
    {
        _preferences = preferences ?? throw new ArgumentNullException(nameof(preferences));
    }

    public void Save(string checkpointKey, CheckpointSettings settings)
    {
        if (string.IsNullOrWhiteSpace(checkpointKey))
        {
            return;
        }

        ArgumentNullException.ThrowIfNull(settings);

        var key = BuildPreferenceKey(checkpointKey);
        var json = JsonSerializer.Serialize(settings, MogriJsonSerializer.Options);

        _preferences.Set(key, json);
    }

    public CheckpointSettings? Load(string checkpointKey)
    {
        if (string.IsNullOrWhiteSpace(checkpointKey))
        {
            return null;
        }

        var key = BuildPreferenceKey(checkpointKey);
        var json = _preferences.Get(key, string.Empty);

        if (string.IsNullOrWhiteSpace(json))
        {
            return null;
        }

        try
        {
            return JsonSerializer.Deserialize<CheckpointSettings>(json, MogriJsonSerializer.Options);
        }
        catch (JsonException)
        {
            return null;
        }
        catch (NotSupportedException)
        {
            return null;
        }
    }

    private static string BuildPreferenceKey(string checkpointKey)
    {
        return $"{PreferenceKeyPrefix}{checkpointKey}";
    }
}

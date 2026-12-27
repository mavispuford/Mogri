using Microsoft.Maui.Storage;

namespace Mogri.Tests.TestSupport;

/// <summary>
/// Simple in-memory implementation of <see cref="IPreferences"/> for unit testing.
/// </summary>
internal sealed class InMemoryPreferences : IPreferences
{
    private readonly Dictionary<string, object> _values = new(StringComparer.Ordinal);

    public bool ContainsKey(string key, string? sharedName = null) => _values.ContainsKey(key);

    public void Remove(string key, string? sharedName = null) => _values.Remove(key);

    public void Clear(string? sharedName = null) => _values.Clear();

    public void Set<T>(string key, T value, string? sharedName = null)
    {
        if (value is null)
        {
            _values.Remove(key);
            return;
        }

        _values[key] = value;
    }

    public T Get<T>(string key, T defaultValue, string? sharedName = null)
    {
        if (_values.TryGetValue(key, out var value) && value is T typed)
        {
            return typed;
        }

        return defaultValue;
    }
}

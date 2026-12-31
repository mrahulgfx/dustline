namespace Dustline.Engine.Resources.Caching;

/// <summary>
/// Deterministic key-normalized asset cache ensuring repeated models, materials, or GPU textures
/// are loaded once and shared across all instances in a scene.
/// </summary>
/// <typeparam name="TAsset">Cached asset type. When <typeparamref name="TAsset"/> implements <see cref="IDisposable"/>,
/// <see cref="Dispose"/> and <see cref="Clear"/> deterministically release all cached values.</typeparam>
public sealed class AssetCache<TAsset> : IDisposable where TAsset : class
{
    private readonly Dictionary<string, TAsset> _entries = new(StringComparer.OrdinalIgnoreCase);
    private bool _disposed;

    /// <summary>Number of unique assets currently held in the cache.</summary>
    public int Count => _entries.Count;

    /// <summary>Total cache hits (reused lookups that avoided reloading).</summary>
    public int HitCount { get; private set; }

    /// <summary>Total cache misses (unique loads executed).</summary>
    public int MissCount { get; private set; }

    /// <summary>
    /// Returns an existing cached asset for <paramref name="key"/> or loads and stores it once via <paramref name="factory"/>.
    /// </summary>
    public TAsset GetOrAdd(string key, Func<string, TAsset> factory)
    {
        ObjectDisposedException.ThrowIf(_disposed, this);
        ArgumentException.ThrowIfNullOrWhiteSpace(key);
        ArgumentNullException.ThrowIfNull(factory);

        string normalizedKey = NormalizeKey(key);
        if (_entries.TryGetValue(normalizedKey, out TAsset? existing))
        {
            HitCount++;
            return existing;
        }

        MissCount++;
        TAsset created = factory(normalizedKey)
            ?? throw new InvalidOperationException($"Asset factory returned null for key '{normalizedKey}'.");
        _entries.Add(normalizedKey, created);
        return created;
    }

    /// <summary> Checks whether <paramref name="key"/> is currently cached.</summary>
    public bool Contains(string key) =>
        !string.IsNullOrWhiteSpace(key) && _entries.ContainsKey(NormalizeKey(key));

    /// <summary>
    /// Disposes any <see cref="IDisposable"/> entries and empties the cache (used on scene unload).
    /// </summary>
    public void Clear()
    {
        foreach (TAsset asset in _entries.Values)
        {
            if (asset is IDisposable disposable)
            {
                disposable.Dispose();
            }
        }

        _entries.Clear();
        HitCount = 0;
        MissCount = 0;
    }

    /// <inheritdoc />
    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        Clear();
    }

    private static string NormalizeKey(string key) =>
        key.Trim().Replace('\\', '/');
}

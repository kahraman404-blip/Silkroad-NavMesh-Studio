using System.Collections.Concurrent;

namespace SilkroadNavMeshStudio;

internal sealed class MapTileCache : IDisposable
{
    private const string Host = "https://cdn.jsdelivr.net/gh/JellyBitz/xSROMap@master/assets/img/silkroad/minimap/";
    private static readonly HttpClient Client = new() { Timeout = TimeSpan.FromSeconds(12) };
    private readonly ConcurrentDictionary<string, Bitmap> _tiles = new();
    private readonly ConcurrentDictionary<string, byte> _pending = new();
    private bool _disposed;

    public Bitmap? Get(int zoom, int x, int y, string? dungeonTileName, Action invalidate)
    {
        string layer = dungeonTileName ?? "world";
        string key = $"{layer}/{zoom}/{x}x{y}";
        if (_tiles.TryGetValue(key, out var bitmap)) return bitmap;
        if (_pending.TryAdd(key, 0))
            _ = LoadAsync(key, zoom, x, y, dungeonTileName, invalidate);
        return null;
    }

    private async Task LoadAsync(string key, int zoom, int x, int y, string? dungeonTileName, Action invalidate)
    {
        try
        {
            string relative = dungeonTileName is null
                ? $"{zoom}/{x}x{y}.jpg"
                : $"d/{zoom}/{dungeonTileName}_{x}x{y}.jpg";
            using var response = await Client.GetAsync(Host + relative);
            if (!response.IsSuccessStatusCode) return;
            await using var stream = await response.Content.ReadAsStreamAsync();
            using var source = new Bitmap(stream);
            if (_disposed) return;
            _tiles.TryAdd(key, new Bitmap(source));
            invalidate();
        }
        catch { }
        finally { _pending.TryRemove(key, out _); }
    }

    public void Dispose()
    {
        _disposed = true;
        foreach (var bitmap in _tiles.Values) bitmap.Dispose();
        _tiles.Clear();
    }
}

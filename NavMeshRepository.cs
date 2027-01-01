using System.IO.Compression;
using System.Text.Json;

namespace SilkroadNavMeshStudio;

internal sealed class NavMeshRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly Dictionary<string, NavNode> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<NavEdge>> _outgoing = new(StringComparer.Ordinal);
    private readonly Dictionary<int, List<NavNode>> _byRegion = [];
    public IReadOnlyDictionary<string, NavNode> Nodes => _nodes;
    public IReadOnlyDictionary<string, List<NavEdge>> Outgoing => _outgoing;
    public int EdgeCount { get; private set; }
    public int RegionCount { get; private set; }
    public bool IsLoaded => _nodes.Count > 0;

    public async Task LoadAsync(string root, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        string indexPath = Path.Combine(root, "index.json");
        if (!File.Exists(indexPath))
            indexPath = Path.Combine(root, "Index.json");
        if (!File.Exists(indexPath))
            throw new FileNotFoundException("index.json / Index.json bulunamadı.", indexPath);

        var index = JsonSerializer.Deserialize<IndexDto>(
            await File.ReadAllTextAsync(indexPath, cancellationToken), JsonOptions)
            ?? throw new InvalidDataException("Index JSON okunamadı.");
        if (index.Regions.Count == 0)
            throw new InvalidDataException("Index.json içinde Regions listesi yok.");

        _nodes.Clear();
        _outgoing.Clear();
        _pendingEdges.Clear();
        _byRegion.Clear();
        EdgeCount = 0;
        RegionCount = index.Regions.Count;

        string regionsPath = Path.Combine(root, "Regions");
        foreach (int region in index.Regions.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(regionsPath, region + ".json.gz");
            if (!File.Exists(path))
                path = Path.Combine(regionsPath, region + ".json");
            if (!File.Exists(path))
                throw new FileNotFoundException($"Region dosyası bulunamadı: {region}.json.gz", path);

            await using var file = File.OpenRead(path);
            await using Stream content = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionMode.Decompress)
                : file;
            var data = await JsonSerializer.DeserializeAsync<RegionDto>(content, JsonOptions, cancellationToken)
                ?? throw new InvalidDataException($"Region JSON okunamadı: {region}");

            foreach (var pair in data.Nodes)
            {
                var n = pair.Value;
                if (!double.IsFinite(n.X) || !double.IsFinite(n.Y) || !double.IsFinite(n.Height))
                    continue;
                int nodeRegion = n.Region == 0 ? region : n.Region & 65535;
                var node = new NavNode(pair.Key, nodeRegion, n.X, n.Y, n.Height,
                    n.Kind ?? "terrain", n.Shape ?? "point", n.Vertices ?? []);
                _nodes[pair.Key] = node;
                _outgoing[pair.Key] = [];
                if (!_byRegion.TryGetValue(nodeRegion, out var list))
                    _byRegion[nodeRegion] = list = [];
                list.Add(node);
            }

            foreach (var e in data.Edges.Values)
            {
                if (string.IsNullOrWhiteSpace(e.From) || string.IsNullOrWhiteSpace(e.To))
                    continue;
                if (!string.Equals(e.Type, "walk", StringComparison.OrdinalIgnoreCase) &&
                    !string.Equals(e.Type, "teleport", StringComparison.OrdinalIgnoreCase))
                    continue;
                // Edge bağlantıları tüm region düğümleri yüklendikten sonra eklenir.
                _pendingEdges.Add(e);
            }
            progress?.Report($"Region {region} yüklendi ({_nodes.Count:N0} düğüm).");
        }

        foreach (var e in _pendingEdges)
        {
            if (!_nodes.TryGetValue(e.From, out var from) || !_nodes.TryGetValue(e.To, out var to))
                continue;
            string type = e.Type.ToLowerInvariant();
            double cost = type == "teleport" ? 1.0 : Distance(from, to);
            _outgoing[e.From].Add(new NavEdge(e.From, e.To, type, e.Npc, e.Dest, e.Line ?? [], cost));
            EdgeCount++;
        }
        _pendingEdges.Clear();
        if (_nodes.Count == 0)
            throw new InvalidDataException("Region dosyalarında geçerli Nodes bulunamadı.");
    }

    private readonly List<EdgeDto> _pendingEdges = [];

    public SnapResult FindNearest(GameCoordinate coordinate, double maxDistance = 30)
    {
        var target = ToWorld(coordinate);
        int region = coordinate.Region & 65535;
        bool dungeon = region > 32767;
        var candidates = new HashSet<int>();
        if (dungeon) candidates.Add(region);
        else
        {
            int sx = region & 255, sy = (region >> 8) & 255;
            for (int dy = -1; dy <= 1; dy++)
                for (int dx = -1; dx <= 1; dx++)
                {
                    int x = sx + dx, y = sy + dy;
                    if (x >= 0 && x <= 255 && y >= 0 && y <= 127)
                        candidates.Add((y << 8) | x);
                }
        }

        SnapResult? best = null;
        foreach (int rid in candidates)
        {
            if (!_byRegion.TryGetValue(rid, out var list)) continue;
            foreach (var node in list)
            {
                var point = ClosestPoint(target, node);
                double d = Math.Sqrt(Math.Pow(target.X - point.X, 2) + Math.Pow(target.Y - point.Y, 2));
                if (best is null || d < best.Distance)
                    best = new SnapResult(node, d, point);
            }
        }
        if (best is null || best.Distance > maxDistance)
            throw new InvalidOperationException(
                $"Seçilen noktanın {maxDistance:0.#} birim yakınında NavMesh hücresi yok." +
                (best is null ? "" : $" En yakın hücre: {best.Distance:0.0}."));
        return best;
    }

    public static PointDto ToWorld(GameCoordinate c)
    {
        int region = c.Region & 65535;
        double x = c.X / 10.0, y = c.Y / 10.0;
        if (region > 32767) return new PointDto { X = x, Y = y };
        int sx = region & 255, sy = (region >> 8) & 255;
        return new PointDto { X = (sx - 135) * 192 + x, Y = (sy - 92) * 192 + y };
    }

    public static GameCoordinate ToGame(NavNode node)
    {
        int region = node.Region & 65535;
        if (region > 32767)
            return new GameCoordinate(node.X * 10, node.Y * 10, node.Height * 10, region);
        int sx = region & 255, sy = (region >> 8) & 255;
        return new GameCoordinate((node.X - (sx - 135) * 192) * 10,
            (node.Y - (sy - 92) * 192) * 10, node.Height * 10, region);
    }

    private static PointDto ClosestPoint(PointDto target, NavNode node)
    {
        var v = node.Vertices;
        if (v.Count < 3) return new PointDto { X = node.X, Y = node.Y };
        bool inside = false;
        for (int i = 0, j = v.Count - 1; i < v.Count; j = i++)
        {
            var a = v[i]; var b = v[j];
            if ((a.Y > target.Y) != (b.Y > target.Y) &&
                target.X < (b.X - a.X) * (target.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        if (inside) return new PointDto { X = target.X, Y = target.Y };
        PointDto best = new() { X = node.X, Y = node.Y };
        double bestDistance = double.PositiveInfinity;
        for (int i = 0; i < v.Count; i++)
        {
            var a = v[i]; var b = v[(i + 1) % v.Count];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = dx * dx + dy * dy;
            double t = length > 0 ? Math.Clamp(((target.X - a.X) * dx + (target.Y - a.Y) * dy) / length, 0, 1) : 0;
            var p = new PointDto { X = a.X + t * dx, Y = a.Y + t * dy };
            double d = Math.Sqrt(Math.Pow(target.X - p.X, 2) + Math.Pow(target.Y - p.Y, 2));
            if (d < bestDistance) { bestDistance = d; best = p; }
        }
        return best;
    }

    private static double Distance(NavNode a, NavNode b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow((a.Height - b.Height) * 0.35, 2));
}

using System.IO.Compression;
using System.Text.Json;

namespace SilkroadNavMeshStudio;

internal sealed class NavMeshRepository
{
    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        NumberHandling = System.Text.Json.Serialization.JsonNumberHandling.AllowReadingFromString
    };

    private readonly Dictionary<string, NavNode> _nodes = new(StringComparer.Ordinal);
    private readonly Dictionary<string, List<NavEdge>> _outgoing = new(StringComparer.Ordinal);
    private readonly Dictionary<int, List<NavNode>> _byRegion = [];
    private readonly Dictionary<int, HashSet<int>> _regionLinks = [];
    public IReadOnlyDictionary<string, NavNode> Nodes => _nodes;
    public IReadOnlyDictionary<string, List<NavEdge>> Outgoing => _outgoing;
    public int EdgeCount { get; private set; }
    public int RegionCount { get; private set; }
    public bool IsLoaded => _nodes.Count > 0;

    public async Task LoadAsync(string root, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!Directory.Exists(root))
            throw new DirectoryNotFoundException("NavData klasörü bulunamadı: " + root);

        string indexPath = Path.Combine(root, "index.json");
        if (!File.Exists(indexPath)) indexPath = Path.Combine(root, "Index.json");
        if (!File.Exists(indexPath))
            throw new FileNotFoundException("index.json / Index.json bulunamadı.", indexPath);

        await using var indexStream = File.OpenRead(indexPath);
        var index = await JsonSerializer.DeserializeAsync<IndexDto>(indexStream, JsonOptions, cancellationToken)
            ?? throw new InvalidDataException("Index JSON okunamadı.");
        if (index.Regions.Count == 0)
            throw new InvalidDataException("Index.json içinde Regions listesi boş.");

        _nodes.Clear();
        _outgoing.Clear();
        _byRegion.Clear();
        _regionLinks.Clear();
        EdgeCount = 0;
        RegionCount = index.Regions.Distinct().Count();

        foreach (var pair in index.Links)
        {
            if (!int.TryParse(pair.Key, out int from)) continue;
            if (!_regionLinks.TryGetValue(from, out var set)) _regionLinks[from] = set = [];
            foreach (int to in pair.Value) set.Add(to);
        }

        string regionsPath = Path.Combine(root, "Regions");
        if (!Directory.Exists(regionsPath))
            throw new DirectoryNotFoundException("Regions klasörü bulunamadı: " + regionsPath);

        var pendingEdges = new List<EdgeDto>();
        int loadedRegions = 0;
        foreach (int region in index.Regions.Distinct())
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(regionsPath, region + ".json.gz");
            if (!File.Exists(path)) path = Path.Combine(regionsPath, region + ".json");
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
                int nodeRegion = (n.Region ?? region) & 65535;
                var vertices = n.Vertices ?? [];
                if (vertices.Any(v => !double.IsFinite(v.X) || !double.IsFinite(v.Y)))
                    continue;
                var node = new NavNode(pair.Key, nodeRegion, n.X, n.Y, n.Height,
                    n.Kind ?? "terrain", n.Shape ?? "point", vertices, n.Blockers);
                _nodes[pair.Key] = node;
                if (!_outgoing.ContainsKey(pair.Key)) _outgoing[pair.Key] = [];
                if (!_byRegion.TryGetValue(nodeRegion, out var list)) _byRegion[nodeRegion] = list = [];
                list.Add(node);
            }

            if (data.Edges is not null) pendingEdges.AddRange(data.Edges);
            loadedRegions++;
            progress?.Report($"Region {region} yüklendi ({loadedRegions}/{RegionCount}) · {_nodes.Count:N0} node");
        }

        foreach (var edge in pendingEdges)
        {
            if (string.IsNullOrWhiteSpace(edge.From) || string.IsNullOrWhiteSpace(edge.To)) continue;
            if (!_nodes.TryGetValue(edge.From, out var from) || !_nodes.TryGetValue(edge.To, out var to)) continue;
            string type = string.Equals(edge.Type, "teleport", StringComparison.OrdinalIgnoreCase) ? "teleport" : "walk";
            double cost = type == "teleport" ? 35.0 : Distance(from, to);
            _outgoing[edge.From].Add(new NavEdge(edge.From, edge.To, type, edge.Npc, edge.Dest, edge.Line ?? [], cost));
            EdgeCount++;
        }

        if (_nodes.Count == 0)
            throw new InvalidDataException("Region dosyalarında geçerli Nodes bulunamadı.");
        progress?.Report($"Tamamlandı · {_nodes.Count:N0} node · {EdgeCount:N0} edge");
    }

    public SnapResult FindNearest(GameCoordinate coordinate, double maxDistance = 30)
    {
        var target = ToWorld(coordinate);
        int region = coordinate.Region & 65535;
        bool dungeon = region > 32767;
        var candidates = new HashSet<int> { region };
        if (!dungeon)
        {
            int sx = region & 255, sy = (region >> 8) & 255;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = sx + dx, y = sy + dy;
                if (x >= 0 && x <= 255 && y >= 0 && y <= 255)
                    candidates.Add((y << 8) | x);
            }
            if (_regionLinks.TryGetValue(region, out var linked))
                foreach (int linkedRegion in linked) candidates.Add(linkedRegion & 65535);
        }

        SnapResult? best = null;
        foreach (int candidateRegion in candidates)
        {
            if (!_byRegion.TryGetValue(candidateRegion, out var list)) continue;
            foreach (var node in list)
            {
                var point = ClosestPoint(target, node);
                double d = Math.Sqrt(Math.Pow(target.X - point.X, 2) + Math.Pow(target.Y - point.Y, 2));
                if (best is null || d < best.Distance) best = new SnapResult(node, d, point);
            }
        }
        if (best is null || best.Distance > maxDistance)
            throw new InvalidOperationException(
                $"Seçilen noktanın {maxDistance:0.#} birim yakınında yürünebilir NavMesh hücresi yok." +
                (best is null ? "" : $" En yakın hücre: {best.Distance:0.0}."));
        return best;
    }

    public static PointDto ToWorld(GameCoordinate c)
    {
        int region = c.Region & 65535;
        if (region > 32767) return new PointDto { X = c.X / 10.0, Y = c.Y / 10.0 };
        int sx = region & 255, sy = (region >> 8) & 255;
        return new PointDto
        {
            X = (sx - 135) * 192 + c.X / 10.0,
            Y = (sy - 92) * 192 + c.Y / 10.0
        };
    }

    private static PointDto ClosestPoint(PointDto target, NavNode node)
    {
        var vertices = node.Vertices;
        if (vertices.Count < 3) return new PointDto { X = node.X, Y = node.Y };

        bool inside = false;
        for (int i = 0, j = vertices.Count - 1; i < vertices.Count; j = i++)
        {
            var a = vertices[i]; var b = vertices[j];
            if ((a.Y > target.Y) != (b.Y > target.Y) &&
                target.X < (b.X - a.X) * (target.Y - a.Y) / (b.Y - a.Y) + a.X)
                inside = !inside;
        }
        if (inside) return new PointDto { X = target.X, Y = target.Y };

        PointDto best = new() { X = node.X, Y = node.Y };
        double bestDistance = double.PositiveInfinity;
        for (int i = 0; i < vertices.Count; i++)
        {
            var a = vertices[i]; var b = vertices[(i + 1) % vertices.Count];
            double dx = b.X - a.X, dy = b.Y - a.Y;
            double length = dx * dx + dy * dy;
            double t = length > 0
                ? Math.Clamp(((target.X - a.X) * dx + (target.Y - a.Y) * dy) / length, 0, 1)
                : 0;
            var p = new PointDto { X = a.X + t * dx, Y = a.Y + t * dy };
            double d = Math.Sqrt(Math.Pow(target.X - p.X, 2) + Math.Pow(target.Y - p.Y, 2));
            if (d < bestDistance) { bestDistance = d; best = p; }
        }
        return best;
    }

    private static double Distance(NavNode a, NavNode b) =>
        Math.Sqrt(Math.Pow(a.X - b.X, 2) + Math.Pow(a.Y - b.Y, 2) + Math.Pow((a.Height - b.Height) * 0.35, 2));
}

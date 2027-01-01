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
    private readonly List<MapMarker> _npcMarkers = [];
    private readonly List<MapMarker> _teleportMarkers = [];
    private readonly List<MapMarker> _objectMarkers = [];
    public IReadOnlyDictionary<string, NavNode> Nodes => _nodes;
    public IReadOnlyDictionary<string, List<NavEdge>> Outgoing => _outgoing;
    public int EdgeCount { get; private set; }
    public int RegionCount { get; private set; }
    public int TeleportLinkCount { get; private set; }
    public int UnresolvedTeleportLinkCount { get; private set; }
    public IReadOnlyList<MapMarker> NpcMarkers => _npcMarkers;
    public IReadOnlyList<MapMarker> TeleportMarkers => _teleportMarkers;
    public IReadOnlyList<MapMarker> ObjectMarkers => _objectMarkers;
    public bool IsLoaded => _nodes.Count > 0;

    public bool IndexLoaded { get; private set; }

    public void KeepRouteOnly(RouteResult route)
    {
        var keep = route.Nodes.Select(node => node.Id).ToHashSet(StringComparer.Ordinal);
        foreach (string id in _nodes.Keys.Where(id => !keep.Contains(id)).ToArray())
            _nodes.Remove(id);
        _outgoing.Clear();
        _byRegion.Clear();
        foreach (var node in _nodes.Values)
        {
            if (!_byRegion.TryGetValue(node.Region, out var list))
                _byRegion[node.Region] = list = [];
            list.Add(node);
        }
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
    }

    public void ClearLoadedRegions()
    {
        _nodes.Clear();
        _outgoing.Clear();
        _byRegion.Clear();
        EdgeCount = 0;
        TeleportLinkCount = 0;
        UnresolvedTeleportLinkCount = 0;
        GC.Collect(GC.MaxGeneration, GCCollectionMode.Optimized, blocking: false);
    }

    public async Task LoadIndexAsync(string root, IProgress<string>? progress = null, CancellationToken cancellationToken = default)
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
        TeleportLinkCount = 0;
        UnresolvedTeleportLinkCount = 0;
        _npcMarkers.Clear();
        _teleportMarkers.Clear();
        _objectMarkers.Clear();
        RegionCount = index.Regions.Distinct().Count();
        IndexLoaded = true;

        foreach (var pair in index.Links)
        {
            if (!int.TryParse(pair.Key, out int from)) continue;
            if (!_regionLinks.TryGetValue(from, out var set)) _regionLinks[from] = set = [];
            foreach (int to in pair.Value) set.Add(to);
        }

        string media = Path.Combine(root, "Media");
        LoadMarkers(Path.Combine(media, "npcpositions.json"), "npc", _npcMarkers);
        LoadMarkers(Path.Combine(media, "teleports.json"), "teleport", _teleportMarkers);
        LoadMarkers(Path.Combine(media, "objectpositions.json"), "object", _objectMarkers);
        IndexLoaded = true;
        progress?.Report($"Index yüklendi · {RegionCount:N0} bölge tanımlı · NavMesh dosyaları henüz açılmadı.");
    }

    public async Task LoadAsync(string root, IProgress<string>? progress = null, CancellationToken cancellationToken = default, IReadOnlyCollection<int>? regionFilter = null)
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
        TeleportLinkCount = 0;
        UnresolvedTeleportLinkCount = 0;
        _npcMarkers.Clear();
        _teleportMarkers.Clear();
        _objectMarkers.Clear();
        RegionCount = index.Regions.Distinct().Count();
        IndexLoaded = true;

        foreach (var pair in index.Links)
        {
            if (!int.TryParse(pair.Key, out int from)) continue;
            if (!_regionLinks.TryGetValue(from, out var set)) _regionLinks[from] = set = [];
            foreach (int to in pair.Value) set.Add(to);
        }

        string regionsPath = Path.Combine(root, "Regions");
        if (!Directory.Exists(regionsPath))
            throw new DirectoryNotFoundException("Regions klasörü bulunamadı: " + regionsPath);

        int loadedRegions = 0;
        var regionsToLoad = index.Regions.Distinct()
            .Where(region => regionFilter is null || regionFilter.Contains(region))
            .ToArray();
        if (regionsToLoad.Length == 0)
            throw new InvalidOperationException("Index bağlantılarında yüklenebilir region bulunamadı.");

        foreach (int region in regionsToLoad)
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

            loadedRegions++;
            progress?.Report($"Region {region} yüklendi ({loadedRegions}/{regionsToLoad.Length}) · {_nodes.Count:N0} node");
        }

        // Edge kayıtlarını ayrı bir ikinci geçişte işle. Bütün region edge DTO'larını
        // aynı anda RAM'de tutmak büyük veri setlerinde bellek tüketimini katlıyordu.
        foreach (int region in regionsToLoad)
        {
            cancellationToken.ThrowIfCancellationRequested();
            string path = Path.Combine(regionsPath, region + ".json.gz");
            if (!File.Exists(path)) path = Path.Combine(regionsPath, region + ".json");
            await using var file = File.OpenRead(path);
            await using Stream content = path.EndsWith(".gz", StringComparison.OrdinalIgnoreCase)
                ? new GZipStream(file, CompressionMode.Decompress)
                : file;
            var data = await JsonSerializer.DeserializeAsync<RegionDto>(content, JsonOptions, cancellationToken)
                ?? throw new InvalidDataException($"Region JSON okunamadı: {region}");
            if (data.Edges is null) continue;

            foreach (var edge in data.Edges)
            {
                if (string.IsNullOrWhiteSpace(edge.From) || string.IsNullOrWhiteSpace(edge.To)) continue;
            if (!_nodes.TryGetValue(edge.From, out var from) || !_nodes.TryGetValue(edge.To, out var to)) continue;

            bool declaredTeleport = string.Equals(edge.Type, "teleport", StringComparison.OrdinalIgnoreCase);
            bool executableTeleport = declaredTeleport && !string.IsNullOrWhiteSpace(edge.Npc) && edge.Dest.HasValue;
            if (declaredTeleport && !executableTeleport)
            {
                // Bot behavior: incomplete teleport metadata is only a walk seam when
                // both endpoints are physically adjacent; otherwise discard it.
                if (Distance(from, to) > 5.0) continue;
                AddEdge(new NavEdge(edge.From, edge.To, "walk", null, null, edge.Line ?? [], Distance(from, to)));
                AddEdge(new NavEdge(edge.To, edge.From, "walk", null, null, [], Distance(from, to)));
                continue;
            }

            if (executableTeleport)
            {
                AddEdge(new NavEdge(edge.From, edge.To, "teleport", edge.Npc, edge.Dest, edge.Line ?? [], 100.0));
            }
            else
            {
                double cost = Distance(from, to);
                AddEdge(new NavEdge(edge.From, edge.To, "walk", null, null, edge.Line ?? [], cost));
                AddEdge(new NavEdge(edge.To, edge.From, "walk", null, null, [], cost));
            }
        }
        }

        if (_nodes.Count == 0)
            throw new InvalidDataException("Region dosyalarında geçerli Nodes bulunamadı.");

        LoadMediaTeleportLinks(root);
        progress?.Report($"Tamamlandı · {regionsToLoad.Length}/{RegionCount} region · {_nodes.Count:N0} node · {EdgeCount:N0} edge · {TeleportLinkCount:N0} teleport link");
    }


    public async Task LoadForRouteAsync(string root, GameCoordinate start, GameCoordinate end,
        IProgress<string>? progress = null, CancellationToken cancellationToken = default)
    {
        if (!IndexLoaded)
            throw new InvalidOperationException("Önce index.json yüklenmeli.");

        int startRegion = start.Region & 65535;
        int endRegion = end.Region & 65535;
        var allowed = new HashSet<int>();
        var queue = new Queue<int>();
        var previous = new Dictionary<int, int>();
        queue.Enqueue(startRegion);
        allowed.Add(startRegion);

        // Index links describe region-to-region adjacency. Search only the
        // region corridor between the selected endpoints, not every region in the index.
        while (queue.Count > 0 && !allowed.Contains(endRegion))
        {
            cancellationToken.ThrowIfCancellationRequested();
            int current = queue.Dequeue();
            if (_regionLinks.TryGetValue(current, out var nextRegions))
            {
                foreach (int next in nextRegions)
                {
                    int id = next & 65535;
                    if (!allowed.Add(id)) continue;
                    previous[id] = current;
                    queue.Enqueue(id);
                }
            }
            // Treat adjacency as undirected too; some packers emit one-way index links.
            foreach (var pair in _regionLinks)
            {
                if (!pair.Value.Contains(current)) continue;
                int id = pair.Key & 65535;
                if (!allowed.Add(id)) continue;
                previous[id] = current;
                queue.Enqueue(id);
            }
        }

        if (!allowed.Contains(endRegion))
        {
            // Do not fall back to loading the entire connected world component.
            // Load only the two endpoint neighborhoods and report a route failure
            // if the index does not describe a corridor between them.
            allowed.Clear();
            allowed.Add(startRegion);
            allowed.Add(endRegion);
        }
        else
        {
            // Retain only the shortest corridor, not every explored branch.
            var corridor = new HashSet<int> { endRegion };
            int cursor = endRegion;
            while (cursor != startRegion && previous.TryGetValue(cursor, out int parent))
            {
                corridor.Add(parent);
                cursor = parent;
            }
            allowed = corridor;
        }

        AddEndpointNeighborhood(allowed, startRegion);
        AddEndpointNeighborhood(allowed, endRegion);
        var selected = allowed.Where(id => RegionExists(root, id)).ToArray();
        progress?.Report($"Rota koridoru seçildi · {selected.Length}/{RegionCount} region okunacak.");
        await LoadAsync(root, progress, cancellationToken, selected);
    }

    private void AddEndpointNeighborhood(HashSet<int> regions, int region)
    {
        if (region > 32767) return;
        int sx = region & 255, sy = (region >> 8) & 255;
        for (int dy = -1; dy <= 1; dy++)
        for (int dx = -1; dx <= 1; dx++)
        {
            int x = sx + dx, y = sy + dy;
            if (x >= 0 && x <= 255 && y >= 0 && y <= 255)
            {
                int candidate = (y << 8) | x;
                if (_regionLinks.ContainsKey(candidate) || _regionLinks.Values.Any(v => v.Contains(candidate)))
                    regions.Add(candidate);
            }
        }
    }

    private static bool RegionExists(string root, int region)
    {
        string folder = Path.Combine(root, "Regions");
        return File.Exists(Path.Combine(folder, region + ".json.gz")) ||
               File.Exists(Path.Combine(folder, region + ".json"));
    }

    private static void LoadMarkers(string path, string kind, List<MapMarker> target)
    {
        if (!File.Exists(path)) return;
        using var document = JsonDocument.Parse(File.ReadAllText(path));
        if (document.RootElement.ValueKind != JsonValueKind.Array) return;
        foreach (var item in document.RootElement.EnumerateArray())
        {
            int region = ReadInt(item, "region") & 65535;
            double x = ReadDouble(item, "x");
            double y = ReadDouble(item, "y");
            double z = ReadDouble(item, "z");
            string id = kind switch
            {
                "npc" => ReadInt(item, "id").ToString(System.Globalization.CultureInfo.InvariantCulture),
                "teleport" => $"{ReadInt(item, "group")}:{ReadInt(item, "id")}",
                _ => ReadString(item, "objectId")
            };
            string name = kind switch
            {
                "npc" => $"NPC {id} · {ReadString(item, "zoneName")}",
                "teleport" => $"{ReadString(item, "name")} · {ReadString(item, "code")}",
                _ => ReadString(item, "name")
            };
            if (string.IsNullOrWhiteSpace(name)) name = $"{kind} {id}";
            if (string.IsNullOrWhiteSpace(id)) continue;
            target.Add(new MapMarker(id, name, kind, new GameCoordinate(x, y, z, region)));
        }
    }

    private void LoadMediaTeleportLinks(string root)
    {
        string media = Path.Combine(root, "Media");
        LoadMarkers(Path.Combine(media, "npcpositions.json"), "npc", _npcMarkers);
        LoadMarkers(Path.Combine(media, "teleports.json"), "teleport", _teleportMarkers);
        LoadMarkers(Path.Combine(media, "objectpositions.json"), "object", _objectMarkers);

        string teleportPath = Path.Combine(media, "teleports.json");
        string linksPath = Path.Combine(media, "teleportlinks.json");
        if (!File.Exists(teleportPath) || !File.Exists(linksPath)) return;

        using var teleportDoc = JsonDocument.Parse(File.ReadAllText(teleportPath));
        using var linksDoc = JsonDocument.Parse(File.ReadAllText(linksPath));
        var points = new Dictionary<string, (int Group, int Id, int Region, string Code, string Npc, string Name, string NodeId)>(StringComparer.Ordinal);

        foreach (var item in teleportDoc.RootElement.EnumerateArray())
        {
            int group = ReadInt(item, "group");
            int id = ReadInt(item, "id");
            int region = ReadInt(item, "region") & 65535;
            if (id <= 0 || !_byRegion.ContainsKey(region)) continue;

            // Media teleport coordinates are local X/Y plus height Z, matching the
            // bot's RefTeleport.GetPosition() coordinate order.
            var coordinate = new GameCoordinate(ReadDouble(item, "x"), ReadDouble(item, "y"), ReadDouble(item, "z"), region);
            var nearest = FindNearestInRegion(coordinate, region);
            if (nearest is null || nearest.Distance > 80.0) continue;

            string code = ReadString(item, "code");
            string npc = ReadString(item, "objectCode");
            string name = ReadString(item, "name");
            points[$"{group}:{id}"] = (group, id, region, code, npc, name, nearest.Node.Id);
        }

        var seen = new HashSet<string>(StringComparer.Ordinal);
        foreach (var link in linksDoc.RootElement.EnumerateArray())
        {
            int group = ReadInt(link, "group");
            int sourceId = ReadInt(link, "sourceId");
            int targetId = ReadInt(link, "targetId");
            string sourceKey = $"{group}:{sourceId}";
            string targetKey = $"{group}:{targetId}";
            if (!points.TryGetValue(sourceKey, out var source) || !points.TryGetValue(targetKey, out var target) ||
                source.NodeId == target.NodeId || string.IsNullOrWhiteSpace(source.Npc))
            {
                UnresolvedTeleportLinkCount++;
                continue;
            }

            string identity = $"{group}:{sourceId}>{targetId}";
            if (!seen.Add(identity)) continue;

            // Keep each directed (group, sourceId, targetId) link independently.
            // Two gates at the same coordinates are not merged into one teleport.
            var edge = new NavEdge(source.NodeId, target.NodeId, "teleport",
                string.IsNullOrWhiteSpace(source.Npc) ? null : source.Npc,
                target.Id, [], 35.0, group, source.Id, target.Id);
            if (!_outgoing.TryGetValue(source.NodeId, out var outgoing))
                _outgoing[source.NodeId] = outgoing = [];
            outgoing.Add(edge);
            EdgeCount++;
            TeleportLinkCount++;
        }
    }

    private SnapResult? FindNearestInRegion(GameCoordinate coordinate, int region)
    {
        if (!_byRegion.TryGetValue(region, out var nodes)) return null;
        var target = ToWorld(coordinate);
        SnapResult? best = null;
        foreach (var node in nodes)
        {
            double distance = Distance(target.X, target.Y, node.X, node.Y);
            if (best is null || distance < best.Distance)
                best = new SnapResult(node, distance, new PointDto { X = node.X, Y = node.Y });
        }
        return best;
    }

    public IReadOnlyList<NodeCandidate> GetNearbyNodeCandidates(GameCoordinate coordinate, double maxDistance = 80, int maxCandidates = 64)
    {
        var target = ToWorld(coordinate);
        int region = coordinate.Region & 65535;
        var allowedRegions = new HashSet<int> { region };
        if (region <= 32767)
        {
            int sx = region & 255, sy = (region >> 8) & 255;
            for (int dy = -1; dy <= 1; dy++)
            for (int dx = -1; dx <= 1; dx++)
            {
                int x = sx + dx, y = sy + dy;
                if (x >= 0 && x <= 255 && y >= 0 && y <= 255)
                    allowedRegions.Add((y << 8) | x);
            }
        }

        return allowedRegions
            .Where(_byRegion.ContainsKey)
            .SelectMany(id => _byRegion[id])
            .Select(node => new NodeCandidate(node, Distance(target.X, target.Y, node.X, node.Y)))
            .Where(candidate => candidate.Distance <= maxDistance)
            .OrderBy(candidate => candidate.Distance)
            .Take(maxCandidates)
            .ToList();
    }

    private void AddEdge(NavEdge edge)
    {
        if (!_outgoing.TryGetValue(edge.From, out var list))
            _outgoing[edge.From] = list = [];
        list.Add(edge);
        EdgeCount++;
    }

    private static int ReadInt(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number) return value.GetInt32();
        return int.TryParse(value.GetString(), out int result) ? result : 0;
    }

    private static double ReadDouble(JsonElement element, string name)
    {
        if (!element.TryGetProperty(name, out var value)) return 0;
        if (value.ValueKind == JsonValueKind.Number) return value.GetDouble();
        return double.TryParse(value.GetString(), System.Globalization.NumberStyles.Float,
            System.Globalization.CultureInfo.InvariantCulture, out double result) ? result : 0;
    }

    private static string ReadString(JsonElement element, string name) =>
        element.TryGetProperty(name, out var value) && value.ValueKind == JsonValueKind.String
            ? value.GetString() ?? "" : "";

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

    public static GameCoordinate ToGameCoordinate(NavNode node)
    {
        int region = node.Region & 65535;
        double z = node.Height * 10.0;
        if (region > 32767)
            return new GameCoordinate(node.X * 10.0, node.Y * 10.0, z, region);

        int sx = region & 255, sy = (region >> 8) & 255;
        double x = (node.X - (sx - 135) * 192.0) * 10.0;
        double y = (node.Y - (sy - 92) * 192.0) * 10.0;
        if (Math.Abs(x) < 0.001) x = 0.001;
        if (Math.Abs(y) < 0.001) y = 0.001;
        return new GameCoordinate(x, y, z, region);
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

    private static double Distance(NavNode a, NavNode b) => Distance(a.X, a.Y, b.X, b.Y);

    private static double Distance(double x1, double y1, double x2, double y2) =>
        Math.Sqrt(Math.Pow(x1 - x2, 2) + Math.Pow(y1 - y2, 2));
}

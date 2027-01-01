namespace SilkroadNavMeshStudio;

// Mirrors the bot's multi-source Dijkstra policy: up to 64 nearby nodes at either
// endpoint, 80-unit connectors, bidirectional walk edges, directed teleport links,
// and a 100-unit teleport execution penalty.
internal sealed class RoutePlanner(NavMeshRepository repository)
{
    public double MaxConnectorDistance { get; set; } = 80.0;
    public int MaxEndpointCandidates { get; set; } = 64;
    public double TeleportPenalty { get; set; } = 100.0;

    public RouteResult Find(GameCoordinate start, GameCoordinate end)
    {
        var starts = repository.GetNearbyNodeCandidates(start, MaxConnectorDistance, MaxEndpointCandidates);
        var ends = repository.GetNearbyNodeCandidates(end, MaxConnectorDistance, MaxEndpointCandidates);
        if (starts.Count == 0)
            throw new InvalidOperationException($"Başlangıç region {start.Region} çevresinde {MaxConnectorDistance:0} birim içinde NavMesh düğümü yok.");
        if (ends.Count == 0)
            throw new InvalidOperationException($"Hedef region {end.Region} çevresinde {MaxConnectorDistance:0} birim içinde NavMesh düğümü yok.");

        var endIds = ends.Select(x => x.Node.Id).ToHashSet(StringComparer.Ordinal);
        var distance = new Dictionary<string, double>(StringComparer.Ordinal);
        var previous = new Dictionary<string, NavEdge>(StringComparer.Ordinal);
        var queue = new PriorityQueue<string, double>();

        foreach (var candidate in starts)
        {
            if (distance.TryGetValue(candidate.Node.Id, out double known) && known <= candidate.Distance) continue;
            distance[candidate.Node.Id] = candidate.Distance;
            queue.Enqueue(candidate.Node.Id, candidate.Distance);
        }

        string? bestEnd = null;
        double bestTotal = double.PositiveInfinity;
        double bestEndConnector = 0;

        while (queue.TryDequeue(out string? current, out double queuedCost))
        {
            if (current is null || !distance.TryGetValue(current, out double currentCost) || queuedCost > currentCost + 1e-9)
                continue;
            if (currentCost >= bestTotal) continue;

            if (endIds.Contains(current) && repository.Nodes.TryGetValue(current, out var endNode))
            {
                double connector = DistanceToCoordinate(endNode, end);
                double finalCost = currentCost + connector;
                if (finalCost < bestTotal)
                {
                    bestTotal = finalCost;
                    bestEnd = current;
                    bestEndConnector = connector;
                }
            }

            if (!repository.Outgoing.TryGetValue(current, out var edges)) continue;
            foreach (var edge in edges)
            {
                double weight = edge.Type == "teleport" ? TeleportPenalty : edge.Cost;
                double next = currentCost + weight;
                if (distance.TryGetValue(edge.To, out double old) && next >= old - 1e-9) continue;
                distance[edge.To] = next;
                previous[edge.To] = edge;
                queue.Enqueue(edge.To, next);
            }
        }

        if (bestEnd is null)
            throw new InvalidOperationException("Rota bulunamadı. Yönlü teleport bağlantıları ve yürünebilir graph zinciri hedefe ulaşmıyor.");

        var routeEdges = new List<NavEdge>();
        string cursor = bestEnd;
        while (previous.TryGetValue(cursor, out var edge))
        {
            routeEdges.Add(edge);
            cursor = edge.From;
        }
        routeEdges.Reverse();

        if (!repository.Nodes.TryGetValue(cursor, out var startNode))
            throw new InvalidOperationException("Rota başlangıç düğümü graph içinde bulunamadı.");

        var routeNodes = new List<NavNode> { startNode };
        foreach (var step in routeEdges)
            if (repository.Nodes.TryGetValue(step.To, out var node))
                routeNodes.Add(node);

        double startConnector = DistanceToCoordinate(startNode, start);
        double walkDistance = startConnector + bestEndConnector +
            routeEdges.Where(x => x.Type == "walk").Sum(x => x.Cost);
        int teleportCount = routeEdges.Count(x => x.Type == "teleport");
        return new RouteResult(routeNodes, routeEdges, walkDistance, teleportCount,
            startConnector, bestEndConnector, bestTotal);
    }

    private static double DistanceToCoordinate(NavNode node, GameCoordinate coordinate)
    {
        var target = NavMeshRepository.ToWorld(coordinate);
        return Math.Sqrt(Math.Pow(node.X - target.X, 2) + Math.Pow(node.Y - target.Y, 2));
    }
}

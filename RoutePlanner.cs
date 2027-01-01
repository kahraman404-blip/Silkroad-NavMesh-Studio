namespace SilkroadNavMeshStudio;

internal sealed class RoutePlanner(NavMeshRepository repository)
{
    public RouteResult Find(GameCoordinate start, GameCoordinate end, double maxSnap = 30)
    {
        var from = repository.FindNearest(start, maxSnap);
        var to = repository.FindNearest(end, maxSnap);
        var distance = new Dictionary<string, double>(StringComparer.Ordinal) { [from.Node.Id] = 0 };
        var previous = new Dictionary<string, NavEdge>(StringComparer.Ordinal);
        var queue = new PriorityQueue<string, double>();
        queue.Enqueue(from.Node.Id, 0);
        var visited = new HashSet<string>(StringComparer.Ordinal);

        while (queue.TryDequeue(out string? current, out double queuedCost))
        {
            if (current is null || !visited.Add(current)) continue;
            if (current == to.Node.Id) break;
            if (!repository.Outgoing.TryGetValue(current, out var edges)) continue;
            foreach (var edge in edges)
            {
                double next = queuedCost + edge.Cost;
                if (distance.TryGetValue(edge.To, out double old) && next >= old) continue;
                distance[edge.To] = next;
                previous[edge.To] = edge;
                queue.Enqueue(edge.To, next);
            }
        }

        if (!distance.ContainsKey(to.Node.Id))
            throw new InvalidOperationException("Rota bulunamadı. Başlangıç ve hedef arasında bağlı walk/teleport bağlantısı yok.");

        var routeEdges = new List<NavEdge>();
        string cursor = to.Node.Id;
        while (cursor != from.Node.Id)
        {
            if (!previous.TryGetValue(cursor, out var edge))
                throw new InvalidOperationException("Rota geri izleme sırasında bağlantı koptu.");
            routeEdges.Add(edge);
            cursor = edge.From;
        }
        routeEdges.Reverse();

        var routeNodes = new List<NavNode> { from.Node };
        foreach (var edge in routeEdges)
            if (repository.Nodes.TryGetValue(edge.To, out var node))
                routeNodes.Add(node);

        double walk = 0;
        foreach (var edge in routeEdges.Where(e => e.Type == "walk"))
            walk += edge.Cost;
        int teleports = routeEdges.Count(e => e.Type == "teleport");
        return new RouteResult(routeNodes, routeEdges, walk, teleports, from.Distance, to.Distance);
    }
}

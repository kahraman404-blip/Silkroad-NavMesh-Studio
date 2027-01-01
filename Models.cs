using System.Text.Json;
using System.Text.Json.Serialization;

namespace SilkroadNavMeshStudio;

internal sealed class IndexDto
{
    public List<int> Regions { get; set; } = [];
    public Dictionary<string, List<int>> Links { get; set; } = new(StringComparer.Ordinal);
}

internal sealed class RegionDto
{
    public Dictionary<string, NodeDto> Nodes { get; set; } = new(StringComparer.Ordinal);
    public List<EdgeDto> Edges { get; set; } = [];
}

internal sealed class NodeDto
{
    public int? Region { get; set; }
    public double X { get; set; }
    public double Y { get; set; }
    public double Height { get; set; }
    public string? Kind { get; set; }
    public string? Shape { get; set; }
    public List<PointDto> Vertices { get; set; } = [];
    public JsonElement? Blockers { get; set; }
}

internal sealed class PointDto
{
    public double X { get; set; }
    public double Y { get; set; }
}

internal sealed class EdgeDto
{
    public string From { get; set; } = "";
    public string To { get; set; } = "";
    public string Type { get; set; } = "walk";
    public string? Npc { get; set; }
    public int? Dest { get; set; }
    public List<PointDto> Line { get; set; } = [];
}

internal sealed record NavNode(
    string Id, int Region, double X, double Y, double Height,
    string Kind, string Shape, IReadOnlyList<PointDto> Vertices, JsonElement? Blockers);

internal sealed record NavEdge(
    string From, string To, string Type, string? Npc, int? Dest,
    IReadOnlyList<PointDto> Line, double Cost,
    int? TeleportGroup = null, int? SourceTeleportId = null, int? TargetTeleportId = null);

internal sealed record GameCoordinate(double X, double Y, double Z, int Region);
internal sealed record MapMarker(string Id, string Name, string Kind, GameCoordinate Coordinate);
internal sealed record SnapResult(NavNode Node, double Distance, PointDto Point);
internal sealed record NodeCandidate(NavNode Node, double Distance);
internal sealed record RouteInstruction(string Type, GameCoordinate? Target, string? Npc, int? Dest, double Distance);

internal sealed record RouteResult(
    IReadOnlyList<NavNode> Nodes,
    IReadOnlyList<NavEdge> Edges,
    IReadOnlyList<RouteInstruction> Instructions,
    double WalkDistance,
    int TeleportCount,
    double StartSnap,
    double EndSnap,
    double TotalCost);

namespace SilkroadNavMeshStudio;

internal readonly record struct MapPoint(double Lat, double Lng);

internal static class MapProjection
{
    public static MapPoint NodeToMap(NavNode node) => VertexToMap(node.Region, new PointDto { X = node.X, Y = node.Y });

    public static MapPoint VertexToMap(int region, PointDto point)
    {
        if ((region & 65535) > 32767)
            return new MapPoint(127 + point.Y / 1920.0, 128 + point.X / 1920.0);
        return new MapPoint(91 + point.Y / 192.0, 135 + point.X / 192.0);
    }

    public static MapPoint CoordinateToMap(GameCoordinate coordinate)
    {
        if ((coordinate.Region & 65535) > 32767)
            return new MapPoint(127 + coordinate.Y / 1920.0, 128 + coordinate.X / 1920.0);
        var world = NavMeshRepository.ToWorld(coordinate);
        return new MapPoint(91 + world.Y / 192.0, 135 + world.X / 192.0);
    }

    public static GameCoordinate MapToGame(MapPoint point, int? dungeonRegion = null, double dungeonZ = 0)
    {
        if (dungeonRegion.HasValue)
        {
            double x = (point.Lng - 128.0) * 1920.0;
            double y = (point.Lat - 127.0) * 1920.0;
            return new GameCoordinate(x, y, dungeonZ, dungeonRegion.Value);
        }

        double worldX = (point.Lng - 135.0) * 192.0;
        double worldY = (point.Lat - 91.0) * 192.0;
        int sx = (int)Math.Floor(worldX / 192.0) + 135;
        int sy = (int)Math.Floor(worldY / 192.0) + 92;
        int xLocal = (int)Math.Round((worldX - (sx - 135) * 192.0) * 10.0, MidpointRounding.AwayFromZero);
        int yLocal = (int)Math.Round((worldY - (sy - 92) * 192.0) * 10.0, MidpointRounding.AwayFromZero);
        if (xLocal < 0) { sx--; xLocal += 1920; }
        if (xLocal >= 1920) { sx++; xLocal -= 1920; }
        if (yLocal < 0) { sy--; yLocal += 1920; }
        if (yLocal >= 1920) { sy++; yLocal -= 1920; }
        int region = ((sy & 255) << 8) | (sx & 255);
        return new GameCoordinate(xLocal, yLocal, 0, region);
    }

    public static PointF ToPixel(MapPoint point, int zoom) =>
        new((float)(point.Lng * Math.Pow(2, zoom)), (float)(-point.Lat * Math.Pow(2, zoom)));

    public static MapPoint FromPixel(PointF pixel, int zoom) =>
        new(-pixel.Y / Math.Pow(2, zoom), pixel.X / Math.Pow(2, zoom));
}

namespace SilkroadNavMeshStudio;

internal readonly record struct MapPoint(double Lat, double Lng);

internal static class MapProjection
{
    // NavPacker node X/Y are already world-space coordinates. The Region field is
    // retained for graph topology and dungeon layer selection, not added a second time.
    public static MapPoint NodeToMap(NavNode node)
    {
        if ((node.Region & 65535) > 32767)
            return new MapPoint(127 + node.Y / 192.0, 128 + node.X / 192.0);
        return new MapPoint(91 + node.Y / 192.0, 135 + node.X / 192.0);
    }

    public static GameCoordinate MapToGame(MapPoint point)
    {
        double worldX = (point.Lng - 135.0) * 192.0;
        double worldY = (point.Lat - 91.0) * 192.0;
        int sx = (int)Math.Round(worldX / 192.0 + 135.0, MidpointRounding.AwayFromZero);
        int sy = (int)Math.Round(worldY / 192.0 + 92.0, MidpointRounding.AwayFromZero);
        int x = (int)Math.Round((worldX - (sx - 135) * 192.0) * 10.0, MidpointRounding.AwayFromZero);
        int y = (int)Math.Round((worldY - (sy - 92) * 192.0) * 10.0, MidpointRounding.AwayFromZero);
        if (x < 0) { sx--; x += 1920; }
        if (x >= 1920) { sx++; x -= 1920; }
        if (y < 0) { sy--; y += 1920; }
        if (y >= 1920) { sy++; y -= 1920; }
        int region = ((sy & 255) << 8) | (sx & 255);
        return new GameCoordinate(x, y, 0, region);
    }

    public static PointF ToPixel(MapPoint point, int zoom) =>
        new((float)(point.Lng * Math.Pow(2, zoom)), (float)(-point.Lat * Math.Pow(2, zoom)));

    public static MapPoint FromPixel(PointF pixel, int zoom) =>
        new(-pixel.Y / Math.Pow(2, zoom), pixel.X / Math.Pow(2, zoom));
}

namespace SilkroadNavMeshStudio;

internal readonly record struct MapPoint(double Lat, double Lng);

internal static class MapProjection
{
    public static MapPoint NodeToMap(NavNode node)
    {
        int region = node.Region & 65535;
        if (region > 32767)
            return new MapPoint(127 + node.Y / 1920.0, 128 + node.X / 1920.0);

        int sx = region & 255;
        int sy = (region >> 8) & 255;
        double worldX = (sx - 135) * 192.0 + node.X / 10.0;
        double worldY = (sy - 92) * 192.0 + node.Y / 10.0;
        return new MapPoint(91 + worldY / 192.0, 135 + worldX / 192.0);
    }

    public static GameCoordinate MapToGame(MapPoint point)
    {
        double worldX = (point.Lng - 135.0) * 192.0;
        double worldY = (point.Lat - 91.0) * 192.0;

        int sx = (int)Math.Round(worldX / 192.0 + 135.0, MidpointRounding.AwayFromZero);
        int sy = (int)Math.Round(worldY / 192.0 + 92.0, MidpointRounding.AwayFromZero);
        int region = ((sy & 255) << 8) | (sx & 255);

        double localX = worldX - (sx - 135) * 192.0;
        double localY = worldY - (sy - 92) * 192.0;
        int x = (int)Math.Round(localX * 10.0, MidpointRounding.AwayFromZero);
        int y = (int)Math.Round(localY * 10.0, MidpointRounding.AwayFromZero);

        if (x < 0) { sx--; region = ((sy & 255) << 8) | (sx & 255); x += 1920; }
        if (x >= 1920) { sx++; region = ((sy & 255) << 8) | (sx & 255); x -= 1920; }
        if (y < 0) { sy--; region = ((sy & 255) << 8) | (sx & 255); y += 1920; }
        if (y >= 1920) { sy++; region = ((sy & 255) << 8) | (sx & 255); y -= 1920; }

        return new GameCoordinate(x, y, 0, region);
    }

    public static PointF ToPixel(MapPoint point, int zoom) =>
        new((float)(point.Lng * Math.Pow(2, zoom)), (float)(-point.Lat * Math.Pow(2, zoom)));

    public static MapPoint FromPixel(PointF pixel, int zoom) =>
        new(-pixel.Y / Math.Pow(2, zoom), pixel.X / Math.Pow(2, zoom));
}

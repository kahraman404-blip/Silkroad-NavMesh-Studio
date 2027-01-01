namespace SilkroadNavMeshStudio;

internal sealed class MapView : Control
{
    private readonly MapTileCache _tileCache = new();
    private IReadOnlyDictionary<string, NavNode> _nodes = new Dictionary<string, NavNode>();
    private IReadOnlyList<NavEdge> _route = [];
    private IReadOnlyList<MapMarker> _npcMarkers = [];
    private IReadOnlyList<MapMarker> _teleportMarkers = [];
    private IReadOnlyList<MapMarker> _objectMarkers = [];
    public bool ShowNavMesh { get; set; }
    public bool ShowNpcMarkers { get; set; }
    public bool ShowTeleportMarkers { get; set; } = true;
    public bool ShowObjectMarkers { get; set; }
    private GameCoordinate? _start;
    private GameCoordinate? _end;
    private int _zoom = 2;
    private int? _dungeonRegion;
    private double _dungeonZ;
    private string? _dungeonTileName;
    private PointF _offset;
    private bool _dragging;
    private Point _last;
    private Point _mouseDown;
    private bool _moved;
    private bool _fitted;
    public Action<GameCoordinate>? MapPointSelected { get; set; }
    public bool PickingStart { get; set; }
    public bool PickingTarget { get; set; }

    public MapView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(18, 23, 31);
        ForeColor = Color.Gainsboro;
        Dock = DockStyle.Fill;
        SetStyle(ControlStyles.ResizeRedraw | ControlStyles.UserPaint | ControlStyles.AllPaintingInWmPaint, true);
    }

    public void SetData(IReadOnlyDictionary<string, NavNode> nodes)
    {
        _nodes = nodes;
        _route = [];
        Fit();
        Invalidate();
    }

    public void SetRoute(IReadOnlyList<NavEdge> edges)
    {
        _route = edges;
        Invalidate();
    }

    public void SetWorldLayer()
    {
        _dungeonRegion = null;
        _dungeonZ = 0;
        _dungeonTileName = null;
        Fit();
    }

    public void SetDungeonLayer(int region, double z, string tileName)
    {
        _dungeonRegion = region & 65535;
        _dungeonZ = z;
        _dungeonTileName = tileName;
        Fit();
    }

    public void SetMarkers(IReadOnlyList<MapMarker> npcs, IReadOnlyList<MapMarker> teleports, IReadOnlyList<MapMarker> objects)
    {
        _npcMarkers = npcs;
        _teleportMarkers = teleports;
        _objectMarkers = objects;
        Invalidate();
    }

    public void SetEndpoints(GameCoordinate? start, GameCoordinate? end)
    {
        _start = start;
        _end = end;
        Invalidate();
    }

    public void Fit()
    {
        if (Width < 10 || Height < 10) return;

        MapPoint centerPoint;
        if (_dungeonRegion.HasValue)
        {
            var points = _nodes.Values
                .Where(node => (node.Region & 65535) == _dungeonRegion.Value)
                .Select(MapProjection.NodeToMap)
                .ToArray();
            if (points.Length > 0)
            {
                double minLat = points.Min(point => point.Lat), maxLat = points.Max(point => point.Lat);
                double minLng = points.Min(point => point.Lng), maxLng = points.Max(point => point.Lng);
                centerPoint = new MapPoint((minLat + maxLat) / 2, (minLng + maxLng) / 2);
                double span = Math.Max(0.02, Math.Max(maxLat - minLat, maxLng - minLng));
                _zoom = Math.Clamp((int)Math.Floor(Math.Log2(Math.Min(Width, Height) / span)), 0, 9);
            }
            else
            {
                centerPoint = new MapPoint(127.5, 128.5);
                _zoom = 8;
            }
        }
        else
        {
            centerPoint = new MapPoint(91, 135);
            _zoom = Math.Clamp((int)Math.Floor(Math.Log2(Math.Max(1, Math.Min(Width, Height) / 256.0))), 0, 8);
        }

        var center = MapProjection.ToPixel(centerPoint, _zoom);
        _offset = new PointF(Width / 2f - center.X, Height / 2f - center.Y);
        _fitted = true;
        Invalidate();
    }

    private PointF ToScreen(MapPoint point)
    {
        var pixel = MapProjection.ToPixel(point, _zoom);
        return new PointF(pixel.X + _offset.X, pixel.Y + _offset.Y);
    }

    private MapPoint FromScreen(PointF point) =>
        MapProjection.FromPixel(new PointF(point.X - _offset.X, point.Y - _offset.Y), _zoom);

    protected override void OnResize(EventArgs e)
    {
        base.OnResize(e);
        if (!_fitted) Fit();
    }

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        int next = Math.Clamp(_zoom + (e.Delta > 0 ? 1 : -1), 0, 9);
        if (next == _zoom) return;
        var mapPoint = FromScreen(e.Location);
        _zoom = next;
        var pixel = MapProjection.ToPixel(mapPoint, _zoom);
        _offset = new PointF(e.X - pixel.X, e.Y - pixel.Y);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left)
        {
            _dragging = true;
            _last = e.Location;
            _mouseDown = e.Location;
            _moved = false;
            Capture = true;
        }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        if (Math.Abs(e.X - _mouseDown.X) > 3 || Math.Abs(e.Y - _mouseDown.Y) > 3) _moved = true;
        _offset.X += e.X - _last.X;
        _offset.Y += e.Y - _last.Y;
        _last = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        if (!_dragging) return;
        _dragging = false;
        Capture = false;
        if (e.Button == MouseButtons.Left && !_moved && MapPointSelected is not null)
        {
            try { MapPointSelected(MapProjection.MapToGame(FromScreen(e.Location), _dungeonRegion, _dungeonZ)); }
            catch { }
        }
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        g.Clear(BackColor);
        DrawTiles(g);
        DrawNavMesh(g);
        DrawMarkers(g, _objectMarkers, Color.Khaki, 3, false, ShowObjectMarkers);
        DrawMarkers(g, _npcMarkers, Color.DeepSkyBlue, 2, false, ShowNpcMarkers);
        DrawMarkers(g, _teleportMarkers, Color.MediumPurple, 5, true, ShowTeleportMarkers);
        DrawRoute(g);
        DrawEndpoints(g);

        string hint = PickingStart ? "HARİTAYA TIKLA: BAŞLANGIÇ NOKTASI" :
            PickingTarget ? "HARİTAYA TIKLA: HEDEF NOKTASI" :
            "HARİTA: Sürükle = kaydır | Tekerlek = yakınlaştır";
        Color hintColor = PickingStart ? Color.LightGreen : PickingTarget ? Color.Orange : Color.Gainsboro;
        TextRenderer.DrawText(g, hint, new Font("Segoe UI", 9, FontStyle.Bold), new Point(14, 12),
            hintColor, Color.FromArgb(180, 20, 25, 32));
    }

    private void DrawTiles(Graphics g)
    {
        int minTileX = (int)Math.Floor(-_offset.X / 256.0);
        int maxTileX = (int)Math.Floor((Width - _offset.X) / 256.0);
        int minTileY = (int)Math.Floor(-_offset.Y / 256.0);
        int maxTileY = (int)Math.Floor((Height - _offset.Y) / 256.0);
        for (int x = minTileX; x <= maxTileX; x++)
        for (int tileY = minTileY; tileY <= maxTileY; tileY++)
        {
            var rect = new RectangleF(x * 256 + _offset.X, tileY * 256 + _offset.Y, 256, 256);
            var tile = _tileCache.Get(_zoom, x, -tileY, _dungeonTileName, Invalidate);
            if (tile is not null) g.DrawImage(tile, rect);
            else
            {
                using var brush = new SolidBrush(Color.FromArgb(32, 43, 52));
                g.FillRectangle(brush, rect);
                using var pen = new Pen(Color.FromArgb(48, 76, 89, 100));
                g.DrawRectangle(pen, rect.X, rect.Y, rect.Width, rect.Height);
            }
        }
    }

    private void DrawNavMesh(Graphics g)
    {
        if (!ShowNavMesh || _nodes.Count == 0) return;
        using var polygonPen = new Pen(Color.FromArgb(120, 58, 176, 164), 1);
        using var fill = new SolidBrush(Color.FromArgb(22, 65, 190, 170));
        foreach (var node in _nodes.Values)
        {
            if (_dungeonRegion.HasValue)
            {
                if ((node.Region & 65535) != _dungeonRegion.Value) continue;
            }
            else if ((node.Region & 65535) > 32767) continue;
            if (_dungeonRegion == 32769 && !IsSelectedDonwhangFloor(node.Height)) continue;
            if (node.Vertices.Count < 3) continue;
            var center = ToScreen(MapProjection.NodeToMap(node));
            if (center.X < -180 || center.X > Width + 180 || center.Y < -180 || center.Y > Height + 180) continue;
            var points = node.Vertices.Select(v => ToScreen(MapProjection.VertexToMap(node.Region, v))).ToArray();
            if (points.Length < 3) continue;
            var bounds = Bounds(points);
            if (!ClientRectangle.IntersectsWith(Rectangle.Ceiling(bounds))) continue;
            g.FillPolygon(fill, points);
            g.DrawPolygon(polygonPen, points);
        }
    }

    private void DrawMarkers(Graphics g, IReadOnlyList<MapMarker> markers, Color color, int radius, bool labels, bool visible)
    {
        if (!visible || markers.Count == 0) return;
        using var brush = new SolidBrush(color);
        using var outline = new Pen(Color.FromArgb(210, 15, 20, 27), 1);
        foreach (var marker in markers)
        {
            bool markerIsDungeon = (marker.Coordinate.Region & 65535) > 32767;
            if (_dungeonRegion.HasValue)
            {
                if (!markerIsDungeon || (marker.Coordinate.Region & 65535) != _dungeonRegion.Value) continue;
                if (_dungeonRegion == 32769 && !IsSelectedDonwhangFloor(marker.Coordinate.Z)) continue;
            }
            else if (markerIsDungeon) continue;
            var p = ToScreen(MapProjection.CoordinateToMap(marker.Coordinate));
            if (p.X < -20 || p.X > Width + 20 || p.Y < -20 || p.Y > Height + 20) continue;
            g.FillEllipse(brush, p.X - radius, p.Y - radius, radius * 2, radius * 2);
            g.DrawEllipse(outline, p.X - radius, p.Y - radius, radius * 2, radius * 2);
            if (labels && _zoom >= 5)
                TextRenderer.DrawText(g, marker.Name, Font, new Point((int)p.X + 7, (int)p.Y - 8), color);
        }
    }

    private void DrawRoute(Graphics g)
    {
        using var walkPen = new Pen(Color.Orange, 3);
        using var teleportPen = new Pen(Color.MediumPurple, 4) { DashStyle = System.Drawing.Drawing2D.DashStyle.Dash };
        foreach (var edge in _route)
        {
            if (!_nodes.TryGetValue(edge.From, out var from) || !_nodes.TryGetValue(edge.To, out var to)) continue;
            if (_dungeonRegion.HasValue)
            {
                if ((from.Region & 65535) != _dungeonRegion.Value || (to.Region & 65535) != _dungeonRegion.Value) continue;
                if (_dungeonRegion == 32769 &&
                    (!IsSelectedDonwhangFloor(from.Height) || !IsSelectedDonwhangFloor(to.Height))) continue;
            }
            else if ((from.Region & 65535) > 32767 || (to.Region & 65535) > 32767) continue;
            var a = ToScreen(MapProjection.NodeToMap(from));
            var b = ToScreen(MapProjection.NodeToMap(to));
            g.DrawLine(edge.Type == "teleport" ? teleportPen : walkPen, a, b);
        }
    }

    private void DrawEndpoints(Graphics g)
    {
        DrawPoint(g, _start, Color.LimeGreen, "BAŞLANGIÇ");
        DrawPoint(g, _end, Color.OrangeRed, "HEDEF");
    }

    private void DrawPoint(Graphics g, GameCoordinate? coordinate, Color color, string label)
    {
        if (coordinate is null) return;
        if (_dungeonRegion.HasValue && (coordinate.Region & 65535) != _dungeonRegion.Value) return;
        if (_dungeonRegion == 32769 && !IsSelectedDonwhangFloor(coordinate.Z)) return;
        if (!_dungeonRegion.HasValue && (coordinate.Region & 65535) > 32767) return;
        var p = ToScreen(MapProjection.CoordinateToMap(coordinate));
        using var brush = new SolidBrush(color);
        using var pen = new Pen(Color.White, 2);
        g.FillEllipse(brush, p.X - 7, p.Y - 7, 14, 14);
        g.DrawEllipse(pen, p.X - 7, p.Y - 7, 14, 14);
        TextRenderer.DrawText(g, label, Font, new Point((int)p.X + 10, (int)p.Y - 9), color);
    }

    private bool IsSelectedDonwhangFloor(double height)
    {
        double lower = _dungeonZ;
        double upper = lower + 115;
        return height >= lower && (_dungeonZ >= 345 || height < upper);
    }

    private static RectangleF Bounds(PointF[] points)
    {
        float minX = points.Min(p => p.X), maxX = points.Max(p => p.X);
        float minY = points.Min(p => p.Y), maxY = points.Max(p => p.Y);
        return RectangleF.FromLTRB(minX, minY, maxX, maxY);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _tileCache.Dispose();
        base.Dispose(disposing);
    }
}

namespace SilkroadNavMeshStudio;

internal sealed class MapView : Control
{
    private IReadOnlyDictionary<string, NavNode> _nodes = new Dictionary<string, NavNode>();
    private IReadOnlyList<NavEdge> _route = [];
    private readonly HashSet<string> _routeIds = new(StringComparer.Ordinal);
    private double _minX, _minY, _scale = 1;
    private PointF _offset;
    private bool _dragging;
    private Point _last;

    public MapView()
    {
        DoubleBuffered = true;
        BackColor = Color.FromArgb(22, 27, 35);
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
        _routeIds.Clear();
        foreach (var e in edges) { _routeIds.Add(e.From); _routeIds.Add(e.To); }
        Invalidate();
    }

    public void Fit()
    {
        if (_nodes.Count == 0 || Width < 10 || Height < 10) return;
        _minX = _nodes.Values.Min(n => n.X);
        _minY = _nodes.Values.Min(n => n.Y);
        double maxX = _nodes.Values.Max(n => n.X), maxY = _nodes.Values.Max(n => n.Y);
        double w = Math.Max(1, maxX - _minX), h = Math.Max(1, maxY - _minY);
        _scale = Math.Min((Width - 50) / w, (Height - 50) / h);
        _scale = Math.Clamp(_scale, 0.0001, 10);
        _offset = new PointF((float)((Width - w * _scale) / 2), (float)((Height - h * _scale) / 2));
        Invalidate();
    }

    private PointF Screen(double x, double y) => new(
        (float)((x - _minX) * _scale + _offset.X),
        (float)(Height - ((y - _minY) * _scale + _offset.Y)));

    protected override void OnMouseWheel(MouseEventArgs e)
    {
        base.OnMouseWheel(e);
        double old = _scale;
        _scale = Math.Clamp(_scale * (e.Delta > 0 ? 1.2 : 1 / 1.2), 0.00005, 100);
        _offset.X = (float)(e.X - (e.X - _offset.X) * _scale / old);
        _offset.Y = (float)(e.Y - (e.Y - _offset.Y) * _scale / old);
        Invalidate();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        if (e.Button == MouseButtons.Left) { _dragging = true; _last = e.Location; Capture = true; }
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (!_dragging) return;
        _offset.X += e.X - _last.X; _offset.Y += e.Y - _last.Y; _last = e.Location;
        Invalidate();
    }

    protected override void OnMouseUp(MouseEventArgs e)
    {
        base.OnMouseUp(e);
        _dragging = false; Capture = false;
    }

    protected override void OnPaint(PaintEventArgs e)
    {
        base.OnPaint(e);
        var g = e.Graphics;
        g.SmoothingMode = System.Drawing.Drawing2D.SmoothingMode.AntiAlias;
        using var grid = new Pen(Color.FromArgb(35, 255, 255, 255));
        for (int x = 0; x < Width; x += 48) g.DrawLine(grid, x, 0, x, Height);
        for (int y = 0; y < Height; y += 48) g.DrawLine(grid, 0, y, Width, y);
        if (_nodes.Count == 0)
        {
            TextRenderer.DrawText(g, "NavMesh verisi yüklenmedi", Font, ClientRectangle, ForeColor,
                TextFormatFlags.HorizontalCenter | TextFormatFlags.VerticalCenter);
            return;
        }

        using var walkPen = new Pen(Color.FromArgb(65, 125, 150), 1);
        using var teleportPen = new Pen(Color.MediumPurple, 2);
        using var routePen = new Pen(Color.Orange, 3);
        foreach (var pair in _nodes)
        {
            if (!_nodes.TryGetValue(pair.Key, out var node)) continue;
            if (node.Vertices.Count >= 3)
            {
                var points = node.Vertices.Select(p => Screen(p.X, p.Y)).ToArray();
                if (points.Length >= 3) g.DrawPolygon(walkPen, points);
            }
        }
        foreach (var edge in _route)
        {
            if (!_nodes.TryGetValue(edge.From, out var a) || !_nodes.TryGetValue(edge.To, out var b)) continue;
            var p1 = Screen(a.X, a.Y); var p2 = Screen(b.X, b.Y);
            g.DrawLine(edge.Type == "teleport" ? teleportPen : routePen, p1, p2);
        }
        foreach (var id in _routeIds)
        {
            if (!_nodes.TryGetValue(id, out var node)) continue;
            var p = Screen(node.X, node.Y);
            g.FillEllipse(Brushes.Orange, p.X - 3, p.Y - 3, 6, 6);
        }
    }
}

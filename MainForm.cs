using System.Text.Json;

namespace SilkroadNavMeshStudio;

internal sealed class MainForm : Form
{
    private readonly NavMeshRepository _repository = new();
    private readonly MapView _map = new();
    private readonly TextBox _dataPath = new();
    private readonly NumericUpDown[] _start = new NumericUpDown[4];
    private readonly NumericUpDown[] _end = new NumericUpDown[4];
    private readonly Label _status = new();
    private readonly Label _stats = new();
    private RouteResult? _lastRoute;

    public MainForm()
    {
        Text = "Silkroad NavMesh Studio";
        Width = 1500; Height = 900; MinimumSize = new Size(1100, 700);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(31, 36, 45);
        ForeColor = Color.Gainsboro;
        BuildUi();
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 1, BackColor = BackColor };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 350));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        Controls.Add(root);

        var side = new FlowLayoutPanel { Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false, AutoScroll = true, Padding = new Padding(14), BackColor = Color.FromArgb(39, 45, 56) };
        root.Controls.Add(side, 0, 0);
        root.Controls.Add(_map, 1, 0);

        AddLabel(side, "NAVMESH VERİSİ", 14, true);
        _dataPath.Width = 300; _dataPath.Text = Path.Combine(AppContext.BaseDirectory, "Data", "NavData");
        side.Controls.Add(_dataPath);
        AddButton(side, "Klasör seç", ChooseFolder);
        AddButton(side, "Veriyi yükle", async () => await LoadDataAsync());

        AddLabel(side, "BAŞLANGIÇ", 12, true);
        AddCoordinateInputs(side, _start);
        AddLabel(side, "HEDEF", 12, true);
        AddCoordinateInputs(side, _end);
        AddButton(side, "ROTAYI HESAPLA", CalculateRoute, true);
        AddButton(side, "JSON dışa aktar", ExportRoute);
        AddButton(side, "Haritayı sığdır", () => _map.Fit());

        _stats.AutoSize = true; _stats.MaximumSize = new Size(310, 0); _stats.Margin = new Padding(3, 18, 3, 3);
        side.Controls.Add(_stats);
        _status.AutoSize = true; _status.MaximumSize = new Size(310, 0); _status.ForeColor = Color.LightSkyBlue;
        side.Controls.Add(_status);
    }

    private static void AddLabel(Control parent, string text, int size, bool bold = false) =>
        parent.Controls.Add(new Label { Text = text, AutoSize = true, Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular), ForeColor = Color.Gainsboro, Margin = new Padding(3, 12, 3, 5) });

    private static void AddButton(Control parent, string text, Action action, bool primary = false)
    {
        var button = new Button { Text = text, Width = 300, Height = 38, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(177, 103, 37) : Color.FromArgb(57, 67, 82),
            ForeColor = Color.White, Margin = new Padding(2, 5, 2, 5) };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => action();
        parent.Controls.Add(button);
    }

    private static void AddCoordinateInputs(Control parent, NumericUpDown[] values)
    {
        var row = new FlowLayoutPanel { Width = 310, Height = 34, WrapContents = false, Margin = new Padding(0, 0, 0, 5) };
        string[] labels = ["X", "Y", "Z", "Region"];
        for (int i = 0; i < 4; i++)
        {
            var group = new FlowLayoutPanel { Width = i == 3 ? 95 : 68, Height = 32, WrapContents = false };
            group.Controls.Add(new Label { Text = labels[i], Width = 23, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.Silver });
            values[i] = new NumericUpDown { Width = i == 3 ? 68 : 44, Minimum = i == 3 ? 0 : -100000, Maximum = i == 3 ? 65535 : 100000, DecimalPlaces = i == 3 ? 0 : 2, Increment = i == 3 ? 1 : 10, BackColor = Color.FromArgb(25, 30, 38), ForeColor = Color.White };
            group.Controls.Add(values[i]); row.Controls.Add(group);
        }
        parent.Controls.Add(row);
    }

    private void ChooseFolder()
    {
        using var dialog = new FolderBrowserDialog { Description = "Data/NavData klasörünü seçin", SelectedPath = _dataPath.Text };
        if (dialog.ShowDialog(this) == DialogResult.OK) _dataPath.Text = dialog.SelectedPath;
    }

    private async Task LoadDataAsync()
    {
        try
        {
            SetStatus("NavMesh dosyaları yükleniyor...");
            UseWaitCursor = true;
            var progress = new Progress<string>(s => _status.Text = s);
            await _repository.LoadAsync(_dataPath.Text, progress);
            _map.SetData(_repository.Nodes);
            _stats.Text = $"Yüklendi\nRegion: {_repository.RegionCount:N0}\nNode: {_repository.Nodes.Count:N0}\nEdge: {_repository.EdgeCount:N0}";
            SetStatus("Veri hazır. Başlangıç ve hedef koordinatlarını girin.");
        }
        catch (Exception ex) { SetStatus("Yükleme hatası: " + ex.Message); }
        finally { UseWaitCursor = false; }
    }

    private GameCoordinate ReadCoordinate(NumericUpDown[] values) =>
        new((double)values[0].Value, (double)values[1].Value, (double)values[2].Value, (int)values[3].Value);

    private void CalculateRoute()
    {
        try
        {
            if (!_repository.IsLoaded) throw new InvalidOperationException("Önce NavMesh verisini yükleyin.");
            _lastRoute = new RoutePlanner(_repository).Find(ReadCoordinate(_start), ReadCoordinate(_end));
            _map.SetRoute(_lastRoute.Edges);
            _stats.Text = $"Rota bulundu\nDüğüm: {_lastRoute.Nodes.Count:N0}\nYürüme: {_lastRoute.WalkDistance:0.0}\nTeleport: {_lastRoute.TeleportCount}\nBaşlangıç snap: {_lastRoute.StartSnap:0.0}\nHedef snap: {_lastRoute.EndSnap:0.0}";
            SetStatus("Rota hesaplandı.");
        }
        catch (Exception ex) { _lastRoute = null; _map.SetRoute([]); SetStatus("Rota bulunamadı: " + ex.Message); }
    }

    private void ExportRoute()
    {
        if (_lastRoute is null) { SetStatus("Dışa aktarılacak rota yok."); return; }
        using var dialog = new SaveFileDialog { Filter = "JSON dosyası|*.json", FileName = "route.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var payload = new
        {
            Start = ReadCoordinate(_start), End = ReadCoordinate(_end),
            WalkDistance = _lastRoute.WalkDistance, TeleportCount = _lastRoute.TeleportCount,
            SnapStart = _lastRoute.StartSnap, SnapEnd = _lastRoute.EndSnap,
            Points = _lastRoute.Nodes.Select(n => new { n.Id, n.Region, n.X, n.Y, n.Height }),
            Edges = _lastRoute.Edges.Select(e => new { e.From, e.To, e.Type, e.Npc, e.Dest, e.Cost })
        };
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        SetStatus("Rota JSON olarak kaydedildi.");
    }

    private void SetStatus(string message) => _status.Text = message;
}

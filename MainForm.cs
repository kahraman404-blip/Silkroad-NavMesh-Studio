using System.Text.Json;

namespace SilkroadNavMeshStudio;

internal sealed class MainForm : Form
{
    private readonly NavMeshRepository _repository = new();
    private readonly MapView _map = new();
    private readonly ComboBox _mapLayer = new();
    private readonly TextBox _dataPath = new();
    private readonly NumericUpDown[] _start = new NumericUpDown[4];
    private readonly NumericUpDown[] _end = new NumericUpDown[4];
    private readonly Label _status = new();
    private readonly Label _stats = new();
    private readonly NumericUpDown _maxConnector = new();
    private readonly NumericUpDown _teleportPenalty = new();
    private readonly ListBox _routeSteps = new();
    private readonly ComboBox _actionType = new();
    private readonly TextBox _actionName = new();
    private readonly NumericUpDown _quantity = new();
    private readonly CheckBox _onlyIfMissing = new();
    private readonly NumericUpDown _waitMs = new();
    private readonly TextBox _inventoryText = new();
    private readonly ListBox _actions = new();
    private readonly ListBox _testLog = new();
    private readonly TestScenario _scenario = new();
    private RouteResult? _lastRoute;
    private GameCoordinate? _selectedStart;
    private GameCoordinate? _selectedEnd;
    private bool _pickStart;

    public MainForm()
    {
        Text = "Silkroad NavMesh Studio · Test Laboratory";
        Width = 1600;
        Height = 960;
        MinimumSize = new Size(1200, 760);
        StartPosition = FormStartPosition.CenterScreen;
        BackColor = Color.FromArgb(25, 30, 38);
        ForeColor = Color.Gainsboro;
        BuildUi();
        _map.MapPointSelected = OnMapPointSelected;
    }

    private void BuildUi()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, ColumnCount = 2, RowCount = 2, BackColor = BackColor };
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Absolute, 390));
        root.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 100));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 32));
        Controls.Add(root);

        var side = new FlowLayoutPanel
        {
            Dock = DockStyle.Fill, FlowDirection = FlowDirection.TopDown, WrapContents = false,
            AutoScroll = true, Padding = new Padding(14), BackColor = Color.FromArgb(35, 41, 51)
        };
        root.Controls.Add(side, 0, 0);
        root.Controls.Add(_map, 1, 0);

        var footer = new Panel { Dock = DockStyle.Fill, BackColor = Color.FromArgb(18, 23, 30), Padding = new Padding(10, 4, 10, 2) };
        _status.Dock = DockStyle.Fill;
        _status.Text = "Hazır · Önce Data/NavData klasörünü yükleyin.";
        _status.ForeColor = Color.LightSkyBlue;
        footer.Controls.Add(_status);
        root.Controls.Add(footer, 0, 1);
        root.SetColumnSpan(footer, 2);

        AddLabel(side, "NAVMESH VERİSİ", 13, true);
        _dataPath.Width = 340;
        _dataPath.Text = Path.Combine(AppContext.BaseDirectory, "Data", "NavData");
        side.Controls.Add(_dataPath);
        AddButton(side, "NavData klasörünü seç", ChooseFolder);
        AddButton(side, "VERİLERİ YÜKLE", async () => await LoadDataAsync(), true);
        _stats.AutoSize = true;
        _stats.MaximumSize = new Size(345, 0);
        _stats.Text = "Henüz veri yüklenmedi.";
        side.Controls.Add(_stats);
        AddButton(side, "Veri / bağlantı denetimi", RunDiagnostics);
        AddButton(side, "OTOMATİK SİSTEM TESTLERİ", async () => await RunSelfTests(), true);
        var layerRow = new FlowLayoutPanel { Width = 350, Height = 28, WrapContents = false };
        var npcLayer = new CheckBox { Text = "NPC", AutoSize = true, Checked = true, ForeColor = Color.DeepSkyBlue };
        var tpLayer = new CheckBox { Text = "Teleport", AutoSize = true, Checked = true, ForeColor = Color.MediumPurple };
        var objectLayer = new CheckBox { Text = "Objeler", AutoSize = true, ForeColor = Color.Khaki };
        npcLayer.CheckedChanged += (_, _) => { _map.ShowNpcMarkers = npcLayer.Checked; _map.Invalidate(); };
        tpLayer.CheckedChanged += (_, _) => { _map.ShowTeleportMarkers = tpLayer.Checked; _map.Invalidate(); };
        objectLayer.CheckedChanged += (_, _) => { _map.ShowObjectMarkers = objectLayer.Checked; _map.Invalidate(); };
        layerRow.Controls.AddRange([npcLayer, tpLayer, objectLayer]);
        side.Controls.Add(layerRow);
        AddLabel(side, "HARİTA KATMANI", 10, true);
        _mapLayer.Width = 340;
        _mapLayer.DropDownStyle = ComboBoxStyle.DropDownList;
        _mapLayer.DisplayMember = nameof(MapLayerOption.Name);
        _mapLayer.Items.AddRange(CreateMapLayers().Cast<object>().ToArray());
        _mapLayer.SelectedIndexChanged += (_, _) =>
        {
            if (_mapLayer.SelectedItem is not MapLayerOption layer) return;
            if (layer.Region.HasValue) _map.SetDungeonLayer(layer.Region.Value, layer.Z, layer.TileName!);
            else _map.SetWorldLayer();
        };
        _mapLayer.SelectedIndex = 0;
        side.Controls.Add(_mapLayer);

        AddDivider(side);
        AddLabel(side, "ROTA TESTİ", 13, true);
        AddLabel(side, "Başlangıç · X / Y / Z / Region", 9);
        AddCoordinateInputs(side, _start);
        AddButton(side, "Haritadan başlangıç seç", () => StartPicking(true));
        AddLabel(side, "Hedef · X / Y / Z / Region", 9);
        AddCoordinateInputs(side, _end);
        AddButton(side, "Haritadan hedef seç", () => StartPicking(false));
        var routeSettings = new FlowLayoutPanel { Width = 350, Height = 34, WrapContents = false };
        routeSettings.Controls.Add(new Label { Text = "Snap", Width = 42, TextAlign = ContentAlignment.MiddleLeft });
        _maxConnector.Minimum = 5; _maxConnector.Maximum = 500; _maxConnector.Value = 80; _maxConnector.Width = 65;
        routeSettings.Controls.Add(_maxConnector);
        routeSettings.Controls.Add(new Label { Text = "Teleport", Width = 62, TextAlign = ContentAlignment.MiddleCenter });
        _teleportPenalty.Minimum = 1; _teleportPenalty.Maximum = 1000; _teleportPenalty.Value = 100; _teleportPenalty.Width = 70;
        routeSettings.Controls.Add(_teleportPenalty);
        side.Controls.Add(routeSettings);
        AddButton(side, "ROTAYI HESAPLA VE TEST ET", async () => await CalculateRouteAsync(), true);
        AddButton(side, "Rota JSON dışa aktar", ExportRoute);
        AddButton(side, "Bot komut dosyası (.rbs) dışa aktar", ExportBotScript);
        AddLabel(side, "BOT ROTA ADIMLARI", 10, true);
        _routeSteps.Width = 340; _routeSteps.Height = 130;
        side.Controls.Add(_routeSteps);
        AddButton(side, "Haritayı sığdır", () => _map.Fit());

        AddDivider(side);
        AddLabel(side, "BOT GÖREV / ŞEHİR DÖNGÜSÜ TESTİ", 13, true);
        _actionType.DropDownStyle = ComboBoxStyle.DropDownList;
        _actionType.Width = 340;
        _actionType.Items.AddRange(Enum.GetValues<TestActionType>().Select(x => x.ToString()).ToArray());
        _actionType.SelectedIndex = 0;
        side.Controls.Add(_actionType);
        _actionName.Width = 340;
        _actionName.PlaceholderText = "İşlem açıklaması / ürün adı";
        side.Controls.Add(_actionName);
        var quantityRow = new FlowLayoutPanel { Width = 340, Height = 32, WrapContents = false };
        quantityRow.Controls.Add(new Label { Text = "Miktar", Width = 55, TextAlign = ContentAlignment.MiddleLeft });
        _quantity.Minimum = 1; _quantity.Maximum = 9999; _quantity.Value = 1; _quantity.Width = 80;
        quantityRow.Controls.Add(_quantity);
        quantityRow.Controls.Add(new Label { Text = "Bekleme ms", Width = 85, TextAlign = ContentAlignment.MiddleCenter });
        _waitMs.Minimum = 0; _waitMs.Maximum = 3600000; _waitMs.Increment = 100; _waitMs.Width = 100;
        quantityRow.Controls.Add(_waitMs);
        side.Controls.Add(quantityRow);
        _onlyIfMissing.Text = "Ürün zaten varsa satın alma";
        _onlyIfMissing.AutoSize = true;
        _onlyIfMissing.Checked = true;
        side.Controls.Add(_onlyIfMissing);
        AddLabel(side, "Test başlangıç envanteri (Ürün=Adet)", 9);
        _inventoryText.Width = 340;
        _inventoryText.Height = 64;
        _inventoryText.Multiline = true;
        _inventoryText.ScrollBars = ScrollBars.Vertical;
        _inventoryText.PlaceholderText = "HP Potion=50\nMP Potion=20";
        side.Controls.Add(_inventoryText);
        AddButton(side, "Görevi senaryoya ekle", AddScenarioAction);
        _actions.Width = 340; _actions.Height = 125;
        side.Controls.Add(_actions);
        AddButton(side, "Seçili görevi sil", RemoveScenarioAction);
        AddButton(side, "SENARYOYU DOĞRULA / SİMÜLE ET", ValidateScenario, true);
        AddButton(side, "Senaryoyu JSON kaydet", ExportScenario);

        AddDivider(side);
        AddLabel(side, "TEST ÇIKTISI", 13, true);
        _testLog.Width = 340;
        _testLog.Height = 180;
        side.Controls.Add(_testLog);
    }

    private static IReadOnlyList<MapLayerOption> CreateMapLayers() =>
    [
        new("Dünya Haritası", null, 0, null),
        new("Donwhang Cave · 1F", 32769, 0, "dh_a01_floor01"),
        new("Donwhang Cave · 2F", 32769, 115, "dh_a01_floor02"),
        new("Donwhang Cave · 3F", 32769, 230, "dh_a01_floor03"),
        new("Donwhang Cave · 4F", 32769, 345, "dh_a01_floor04"),
        new("Qui-Shin · B1", 32775, 0, "qt_a01_floor01"),
        new("Qui-Shin · B2", 32774, 0, "qt_a01_floor02"),
        new("Qui-Shin · B3", 32773, 0, "qt_a01_floor03"),
        new("Qui-Shin · B4", 32772, 0, "qt_a01_floor04"),
        new("Qui-Shin · B5", 32771, 0, "qt_a01_floor05"),
        new("Qui-Shin · B6", 32770, 0, "qt_a01_floor06"),
        new("Job Temple", 32784, 0, "rn_sd_egypt1_01"),
        new("Sanctum of Seth", 32783, 0, "rn_sd_egypt1_02"),
        new("Sanctum of Haroeris", 32782, 0, "rn_sd_egypt1_01"),
        new("Sanctum of Isis", 32781, 0, "rn_sd_egypt1_01"),
        new("Sanctum of Anubis", 32780, 0, "rn_sd_egypt1_01"),
        new("Sanctum of Blue Eye", 32779, 0, "rn_sd_egypt1_01"),
        new("Cave of Meditation", 32785, 0, "fort_dungeon01"),
        new("Flame Mountain", 32786, 0, "flame_dungeon01"),
        new("The Earth's Room", 32787, 0, "rn_jupiter_02"),
        new("Yuno's Room", 32788, 0, "rn_jupiter_03"),
        new("Jupiter's Room", 32789, 0, "rn_jupiter_04"),
        new("Zealots Hideout", 32790, 0, "rn_jupiter_01"),
        new("Kalia's Hideout", 32793, 0, "RN_ARABIA_FIELD_02_BOSS")
    ];

    private sealed record MapLayerOption(string Name, int? Region, double Z, string? TileName);

    private static void AddLabel(Control parent, string text, int size, bool bold = false) =>
        parent.Controls.Add(new Label
        {
            Text = text, AutoSize = true,
            Font = new Font("Segoe UI", size, bold ? FontStyle.Bold : FontStyle.Regular),
            ForeColor = Color.Gainsboro, Margin = new Padding(3, 10, 3, 4)
        });

    private static void AddDivider(Control parent)
    {
        parent.Controls.Add(new Panel { Width = 345, Height = 1, BackColor = Color.FromArgb(75, 85, 100), Margin = new Padding(2, 10, 2, 3) });
    }

    private static void AddButton(Control parent, string text, Action action, bool primary = false)
    {
        var button = new Button
        {
            Text = text, Width = 340, Height = 35, FlatStyle = FlatStyle.Flat,
            BackColor = primary ? Color.FromArgb(155, 91, 38) : Color.FromArgb(53, 63, 78),
            ForeColor = Color.White, Margin = new Padding(2, 4, 2, 4)
        };
        button.FlatAppearance.BorderSize = 0;
        button.Click += (_, _) => action();
        parent.Controls.Add(button);
    }

    private static void AddCoordinateInputs(Control parent, NumericUpDown[] values)
    {
        var row = new FlowLayoutPanel { Width = 350, Height = 32, WrapContents = false, Margin = new Padding(0, 0, 0, 4) };
        string[] labels = ["X", "Y", "Z", "Region"];
        for (int i = 0; i < 4; i++)
        {
            var group = new FlowLayoutPanel { Width = i == 3 ? 105 : 75, Height = 30, WrapContents = false };
            group.Controls.Add(new Label { Text = labels[i], Width = 27, TextAlign = ContentAlignment.MiddleLeft, ForeColor = Color.Silver });
            values[i] = new NumericUpDown
            {
                Width = i == 3 ? 75 : 48, Minimum = i == 3 ? 0 : -100000,
                Maximum = i == 3 ? 65535 : 100000, DecimalPlaces = i == 3 ? 0 : 2,
                Increment = i == 3 ? 1 : 10, BackColor = Color.FromArgb(22, 27, 34), ForeColor = Color.White
            };
            group.Controls.Add(values[i]);
            row.Controls.Add(group);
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
            SetStatus("Index yükleniyor...");
            UseWaitCursor = true;
            var progress = new Progress<string>(s => _status.Text = s);
            await _repository.LoadIndexAsync(_dataPath.Text, progress);
            _map.SetData(new Dictionary<string, NavNode>());
            _map.SetMarkers(_repository.NpcMarkers, _repository.TeleportMarkers, _repository.ObjectMarkers);
            _stats.Text = $"INDEX HAZIR\nRegion: {_repository.RegionCount:N0}\nNavMesh node/edge: henüz yüklenmedi\nNPC: {_repository.NpcMarkers.Count:N0}\nTeleport: {_repository.TeleportMarkers.Count:N0}\n\nNavMesh dosyaları rota hesaplanırken arka planda okunacak.";
            SetStatus("Index yüklendi. NavMesh dosyaları rota hesaplanana kadar kapalı.");
        }
        catch (Exception ex) { SetStatus("Veri yükleme hatası: " + ex.Message); }
        finally { UseWaitCursor = false; }
    }

    private GameCoordinate ReadCoordinate(NumericUpDown[] values) =>
        new((double)values[0].Value, (double)values[1].Value, (double)values[2].Value, (int)values[3].Value);

    private void WriteCoordinate(NumericUpDown[] values, GameCoordinate c)
    {
        values[0].Value = Clamp(c.X, values[0]);
        values[1].Value = Clamp(c.Y, values[1]);
        values[2].Value = Clamp(c.Z, values[2]);
        values[3].Value = Clamp(c.Region, values[3]);
    }

    private static decimal Clamp(double value, NumericUpDown input) =>
        Math.Clamp((decimal)value, input.Minimum, input.Maximum);

    private void StartPicking(bool start)
    {
        _pickStart = start;
        _map.PickingStart = start;
        _map.PickingTarget = !start;
        SetStatus(start ? "Haritada başlangıç noktasına tıklayın." : "Haritada hedef noktasına tıklayın.");
        _map.Focus();
        _map.Invalidate();
    }

    private void OnMapPointSelected(GameCoordinate coordinate)
    {
        if (_pickStart)
        {
            WriteCoordinate(_start, coordinate);
            _selectedStart = coordinate;
        }
        else
        {
            WriteCoordinate(_end, coordinate);
            _selectedEnd = coordinate;
        }
        _map.SetEndpoints(_selectedStart, _selectedEnd);
        _map.PickingStart = false;
        _map.PickingTarget = false;
        SetStatus($"Koordinat seçildi · Region {coordinate.Region} · X {coordinate.X:0} · Y {coordinate.Y:0}");
    }

    private async Task CalculateRouteAsync()
    {
        try
        {
            if (!_repository.IndexLoaded) throw new InvalidOperationException("Önce index.json dosyasını yükleyin.");
            var start = ReadCoordinate(_start);
            var end = ReadCoordinate(_end);
            UseWaitCursor = true;
            SetStatus("Yalnızca rota için gerekli region verileri arka planda yükleniyor...");
            var progress = new Progress<string>(message => _status.Text = message);
            await Task.Run(async () => await _repository.LoadForRouteAsync(_dataPath.Text, start, end, progress));
            var planner = new RoutePlanner(_repository)
            {
                MaxConnectorDistance = (double)_maxConnector.Value,
                TeleportPenalty = (double)_teleportPenalty.Value
            };
            SetStatus("Rota graph üzerinde hesaplanıyor...");
            _lastRoute = await Task.Run(() => planner.Find(start, end));
            _repository.KeepRouteOnly(_lastRoute);
            _map.SetData(_repository.Nodes);
            _map.SetEndpoints(start, end);
            _routeSteps.Items.Clear();
            for (int i = 0; i < _lastRoute.Instructions.Count; i++)
            {
                var instruction = _lastRoute.Instructions[i];
                string detail = instruction.Type == "teleport"
                    ? $"TELEPORT · NPC {instruction.Npc ?? "?"} · hedef {instruction.Dest}"
                    : $"MOVE · X {instruction.Target!.X:0.##} Y {instruction.Target.Y:0.##} Z {instruction.Target.Z:0.##} R {instruction.Target.Region} · {instruction.Distance:0.0}m";
                _routeSteps.Items.Add($"{i + 1:000}  {detail}");
            }
            _map.SetRoute(_lastRoute.Edges);
            _stats.Text = $"ROTA HESAPLANDI\nDüğüm: {_lastRoute.Nodes.Count:N0}\nKenar: {_lastRoute.Edges.Count:N0}\nYürüme: {_lastRoute.WalkDistance:0.0}\nTeleport: {_lastRoute.TeleportCount}\nToplam maliyet: {_lastRoute.TotalCost:0.0}\nBaşlangıç snap: {_lastRoute.StartSnap:0.0}\nHedef snap: {_lastRoute.EndSnap:0.0}";
            SetStatus("Rota bulundu ve harita üzerinde gösterildi.");
            _testLog.Items.Add($"[ROUTE] {_lastRoute.Nodes.Count} node / {_lastRoute.TeleportCount} teleport / maliyet {_lastRoute.TotalCost:0.0}");
        }
        catch (Exception ex)
        {
            _repository.ClearLoadedRegions();
            _map.SetData(new Dictionary<string, NavNode>());
            _lastRoute = null;
            _routeSteps.Items.Clear();
            _map.SetRoute([]);
            SetStatus("Rota bulunamadı: " + ex.Message);
            _testLog.Items.Add("[ROUTE ERROR] " + ex.Message);
        }
        finally { UseWaitCursor = false; }
    }

    private void AddScenarioAction()
    {
        if (!Enum.TryParse<TestActionType>(_actionType.SelectedItem?.ToString(), out var type)) return;
        var action = new TestAction
        {
            Type = type,
            Name = _actionName.Text.Trim(),
            Target = type is TestActionType.MoveTo or TestActionType.VisitNpc or TestActionType.UseTeleport ? ReadCoordinate(_end) : null,
            ItemName = type == TestActionType.BuyItem ? _actionName.Text.Trim() : null,
            Quantity = (int)_quantity.Value,
            OnlyIfMissing = _onlyIfMissing.Checked,
            WaitMilliseconds = (int)_waitMs.Value
        };
        if (type == TestActionType.CityLoop && string.IsNullOrWhiteSpace(action.Name))
            action.Name = "Otomatik şehir döngüsü";
        _scenario.Actions.Add(action);
        RefreshActions();
        SetStatus($"Senaryoya eklendi: {type}");
    }

    private void RemoveScenarioAction()
    {
        int index = _actions.SelectedIndex;
        if (index < 0 || index >= _scenario.Actions.Count) return;
        _scenario.Actions.RemoveAt(index);
        RefreshActions();
    }

    private void RefreshActions()
    {
        _actions.Items.Clear();
        for (int i = 0; i < _scenario.Actions.Count; i++)
        {
            var a = _scenario.Actions[i];
            string detail = a.Type == TestActionType.BuyItem ? $"{a.ItemName} x{a.Quantity}" :
                a.Target is not null ? $"Region {a.Target.Region}" : a.Name;
            _actions.Items.Add($"{i + 1}. {a.Type} · {detail}");
        }
    }

    private Dictionary<string, int> ParseInventory()
    {
        var inventory = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        foreach (string line in _inventoryText.Lines)
        {
            string[] parts = line.Split(['=', ':'], 2, StringSplitOptions.TrimEntries);
            if (parts.Length != 2 || string.IsNullOrWhiteSpace(parts[0])) continue;
            if (int.TryParse(parts[1], out int count) && count >= 0)
                inventory[parts[0]] = count;
        }
        return inventory;
    }

    private async Task RunSelfTests()
    {
        _testLog.Items.Clear();
        SetStatus("Otomatik testler çalıştırılıyor...");
        UseWaitCursor = true;
        try
        {
            var results = await SelfTestRunner.RunAsync();
            foreach (string result in results) _testLog.Items.Add(result);
            SetStatus(results.Any(x => x.StartsWith("[FAIL]", StringComparison.Ordinal))
                ? "Otomatik test başarısız."
                : "Otomatik testler başarılı.");
        }
        finally { UseWaitCursor = false; }
    }

    private void RunDiagnostics()
    {
        _testLog.Items.Clear();
        foreach (string line in DataDiagnostics.Run(_repository, _dataPath.Text))
            _testLog.Items.Add(line);
        SetStatus("Veri ve graph denetimi tamamlandı.");
    }

    private void ValidateScenario()
    {
        _testLog.Items.Clear();
        var inventory = ParseInventory();
        foreach (var entry in new ScenarioSimulator().Validate(_scenario, inventory))
            _testLog.Items.Add($"[{entry.Level}] {entry.Message}");
        SetStatus("Senaryo doğrulama tamamlandı. Bu simülasyon gerçek oyun içi işlem yürütmez.");
    }

    private void ExportRoute()
    {
        if (_lastRoute is null) { SetStatus("Dışa aktarılacak rota yok."); return; }
        using var dialog = new SaveFileDialog { Filter = "JSON dosyası|*.json", FileName = "route-test.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        var payload = new
        {
            Start = ReadCoordinate(_start), End = ReadCoordinate(_end),
            _lastRoute.WalkDistance, _lastRoute.TeleportCount, _lastRoute.TotalCost,
            SnapStart = _lastRoute.StartSnap, SnapEnd = _lastRoute.EndSnap,
            Points = _lastRoute.Nodes.Select(n => new { n.Id, n.Region, n.X, n.Y, n.Height }),
            Edges = _lastRoute.Edges.Select(e => new { e.From, e.To, e.Type, e.Npc, e.Dest, e.Cost, e.TeleportGroup, e.SourceTeleportId, e.TargetTeleportId }),
            Instructions = _lastRoute.Instructions
        };
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(payload, new JsonSerializerOptions { WriteIndented = true }));
        SetStatus("Rota test raporu JSON olarak kaydedildi.");
    }

    private void ExportBotScript()
    {
        if (_lastRoute is null) { SetStatus("Dışa aktarılacak rota yok."); return; }
        using var dialog = new SaveFileDialog { Filter = "OasisBot rota komutu|*.rbs", FileName = "navmesh-route-test.rbs" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;

        var lines = new List<string>();
        foreach (var instruction in _lastRoute.Instructions)
        {
            if (instruction.Type == "teleport")
            {
                if (string.IsNullOrWhiteSpace(instruction.Npc) || !instruction.Dest.HasValue)
                    throw new InvalidOperationException("NPC veya hedef ID bilgisi eksik teleport komutu dışa aktarılamaz.");
                lines.Add($"teleport {instruction.Npc} {instruction.Dest.Value}");
                continue;
            }

            if (instruction.Target is null) continue;
            var p = instruction.Target;
            int regionX = p.Region & 255;
            int regionY = (p.Region >> 8) & 255;
            lines.Add(FormattableString.Invariant($"move {p.X:0.###} {p.Y:0.###} {p.Z:0.###} {regionX} {regionY}"));
        }

        File.WriteAllLines(dialog.FileName, lines);
        SetStatus($"Bot rota komut dosyası kaydedildi · {lines.Count} komut. Çalıştırmadan önce bot verisiyle karşılaştırın.");
    }

    private void ExportScenario()
    {
        using var dialog = new SaveFileDialog { Filter = "JSON dosyası|*.json", FileName = "city-scenario.json" };
        if (dialog.ShowDialog(this) != DialogResult.OK) return;
        File.WriteAllText(dialog.FileName, JsonSerializer.Serialize(_scenario, new JsonSerializerOptions { WriteIndented = true }));
        SetStatus("Test senaryosu JSON olarak kaydedildi.");
    }

    private void SetStatus(string message) => _status.Text = message;
}

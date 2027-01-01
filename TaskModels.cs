namespace SilkroadNavMeshStudio;

internal enum TestActionType
{
    MoveTo,
    VisitNpc,
    BuyItem,
    UseTeleport,
    Wait,
    CityLoop
}

internal sealed class TestAction
{
    public Guid Id { get; set; } = Guid.NewGuid();
    public TestActionType Type { get; set; }
    public string Name { get; set; } = "";
    public GameCoordinate? Target { get; set; }
    public string? ItemName { get; set; }
    public int Quantity { get; set; } = 1;
    public bool OnlyIfMissing { get; set; }
    public int WaitMilliseconds { get; set; }
}

internal sealed class TestScenario
{
    public string Name { get; set; } = "Yeni test senaryosu";
    public List<TestAction> Actions { get; set; } = [];
}

internal sealed record SimulationLog(DateTime Timestamp, string Level, string Message);

internal sealed class ScenarioSimulator
{
    public IReadOnlyList<SimulationLog> Validate(
        TestScenario scenario,
        IReadOnlyDictionary<string, int>? startingInventory = null)
    {
        var log = new List<SimulationLog>();
        var inventory = new Dictionary<string, int>(StringComparer.OrdinalIgnoreCase);
        if (startingInventory is not null)
            foreach (var pair in startingInventory) inventory[pair.Key] = Math.Max(0, pair.Value);

        if (scenario.Actions.Count == 0)
            log.Add(new(DateTime.Now, "WARN", "Senaryoda henüz işlem yok."));

        for (int i = 0; i < scenario.Actions.Count; i++)
        {
            var action = scenario.Actions[i];
            string prefix = $"{i + 1}. {action.Type}: ";
            switch (action.Type)
            {
                case TestActionType.MoveTo:
                case TestActionType.VisitNpc:
                    log.Add(new(DateTime.Now, action.Target is null ? "ERROR" : "PLAN",
                        prefix + (action.Target is null
                            ? "Hedef koordinat eksik."
                            : $"{action.Name} · Region {action.Target.Region}, X {action.Target.X:0}, Y {action.Target.Y:0}; rota hesaplanacak.")));
                    break;

                case TestActionType.BuyItem:
                {
                    if (string.IsNullOrWhiteSpace(action.ItemName) || action.Quantity <= 0)
                    {
                        log.Add(new(DateTime.Now, "ERROR", prefix + "Ürün adı veya miktarı geçersiz."));
                        break;
                    }

                    inventory.TryGetValue(action.ItemName, out int current);
                    int missing = action.OnlyIfMissing ? Math.Max(0, action.Quantity - current) : action.Quantity;
                    if (missing == 0)
                    {
                        log.Add(new(DateTime.Now, "SKIP", prefix + $"'{action.ItemName}' yeterli miktarda var ({current}/{action.Quantity}); NPC'ye gitmeye gerek yok."));
                        break;
                    }

                    log.Add(new(DateTime.Now, "PLAN", prefix + $"'{action.ItemName}' için {missing} adet satın alma gerekiyor. NPC/mağaza eşlemesi tamamlanınca rota oluşturulacak."));
                    inventory[action.ItemName] = action.OnlyIfMissing ? current + missing : current + action.Quantity;
                    break;
                }

                case TestActionType.UseTeleport:
                    log.Add(new(DateTime.Now, action.Target is null ? "ERROR" : "PLAN",
                        prefix + (action.Target is null ? "Teleport hedefi seçilmemiş." : $"Hedef region {action.Target.Region}; yönlü teleport bağlantısı aranacak.")));
                    break;

                case TestActionType.Wait:
                    log.Add(new(DateTime.Now, "OK", prefix + $"Bekleme: {action.WaitMilliseconds} ms."));
                    break;

                case TestActionType.CityLoop:
                {
                    int needed = scenario.Actions
                        .Where(x => x.Type == TestActionType.BuyItem && !string.IsNullOrWhiteSpace(x.ItemName))
                        .Sum(x =>
                        {
                            inventory.TryGetValue(x.ItemName!, out int count);
                            return x.OnlyIfMissing ? Math.Max(0, x.Quantity - count) : x.Quantity;
                        });
                    log.Add(new(DateTime.Now, needed == 0 ? "SKIP" : "PLAN",
                        prefix + (needed == 0
                            ? "Alışveriş ihtiyacı yok; mağaza NPC'sine gidilmeyecek."
                            : $"Alışveriş için toplam {needed} adet ürün eksiği var; gerekli mağaza NPC'sine tek ziyaret planlanacak.")));
                    break;
                }
            }
        }

        if (log.All(x => x.Level != "ERROR"))
            log.Add(new(DateTime.Now, "PASS", "Senaryo yapısal kontrolden geçti. Bu sonuç oyun içi yürütme kanıtı değildir."));
        return log;
    }
}

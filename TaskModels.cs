namespace SilkroadNavMeshStudio;

internal enum TestActionType
{
    MoveTo,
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
    public IReadOnlyList<SimulationLog> Validate(TestScenario scenario)
    {
        var log = new List<SimulationLog>();
        if (scenario.Actions.Count == 0)
            log.Add(new(DateTime.Now, "WARN", "Senaryoda henüz işlem yok."));

        for (int i = 0; i < scenario.Actions.Count; i++)
        {
            var action = scenario.Actions[i];
            string prefix = $"{i + 1}. {action.Type}: ";
            switch (action.Type)
            {
                case TestActionType.MoveTo:
                    log.Add(new(DateTime.Now, action.Target is null ? "ERROR" : "OK",
                        prefix + (action.Target is null ? "Hedef koordinat eksik." : $"Hedef {action.Target.Region} / {action.Target.X:0} / {action.Target.Y:0}.")));
                    break;
                case TestActionType.BuyItem:
                    bool valid = !string.IsNullOrWhiteSpace(action.ItemName) && action.Quantity > 0;
                    log.Add(new(DateTime.Now, valid ? "OK" : "ERROR",
                        prefix + (valid ? $"'{action.ItemName}' x{action.Quantity}; yalnızca eksikse: {action.OnlyIfMissing}." : "Ürün adı veya miktarı geçersiz.")));
                    break;
                case TestActionType.UseTeleport:
                    log.Add(new(DateTime.Now, action.Target is null ? "ERROR" : "INFO",
                        prefix + (action.Target is null ? "Teleport hedefi seçilmemiş." : $"Hedef region {action.Target.Region}; bağlantı doğrulaması rota motorunda yapılacak.")));
                    break;
                case TestActionType.Wait:
                    log.Add(new(DateTime.Now, action.WaitMilliseconds >= 0 ? "OK" : "ERROR",
                        prefix + $"Bekleme: {action.WaitMilliseconds} ms."));
                    break;
                case TestActionType.CityLoop:
                    log.Add(new(DateTime.Now, "INFO", prefix + "Şehir döngüsü kapsayıcı işlem; alt görevler sırayla yürütülecek."));
                    break;
            }
        }

        if (log.All(x => x.Level != "ERROR"))
            log.Add(new(DateTime.Now, "PASS", "Senaryo yapısal kontrolden geçti. Bu sonuç oyun içi yürütme kanıtı değildir."));
        return log;
    }
}

using System.IO.Compression;
using System.Text.Json;

namespace SilkroadNavMeshStudio;

internal static class SelfTestRunner
{
    public static async Task<IReadOnlyList<string>> RunAsync()
    {
        var results = new List<string>();
        string root = Path.Combine(Path.GetTempPath(), "SilkroadNavMeshStudio.SelfTest." + Guid.NewGuid().ToString("N"));
        try
        {
            string regions = Path.Combine(root, "Regions");
            string media = Path.Combine(root, "Media");
            Directory.CreateDirectory(regions);
            Directory.CreateDirectory(media);

            const int region = 24934;
            double originX = ((region & 255) - 135) * 192.0;
            double originY = (((region >> 8) & 255) - 92) * 192.0;

            var index = new { Version = "self-test", Regions = new[] { region }, links = new Dictionary<string, int[]>() };
            await File.WriteAllTextAsync(Path.Combine(root, "index.json"), JsonSerializer.Serialize(index));

            var regionData = new
            {
                Nodes = new Dictionary<string, object>
                {
                    ["A"] = new { Region = region, X = originX + 10, Y = originY + 10, Height = 0, Kind = "terrain", Shape = "point", Vertices = Array.Empty<object>(), Blockers = Array.Empty<object>() },
                    ["B"] = new { Region = region, X = originX + 90, Y = originY + 90, Height = 0, Kind = "terrain", Shape = "point", Vertices = Array.Empty<object>(), Blockers = Array.Empty<object>() },
                    ["C"] = new { Region = region, X = originX + 180, Y = originY + 180, Height = 0, Kind = "terrain", Shape = "point", Vertices = Array.Empty<object>(), Blockers = Array.Empty<object>() }
                },
                Edges = new[]
                {
                    new { From = "A", To = "B", Type = "walk" },
                    new { From = "B", To = "C", Type = "walk" }
                }
            };

            string regionJson = JsonSerializer.Serialize(regionData);
            await using (var file = File.Create(Path.Combine(regions, region + ".json.gz")))
            await using (var gzip = new GZipStream(file, CompressionLevel.SmallestSize))
            await using (var writer = new StreamWriter(gzip))
                await writer.WriteAsync(regionJson);

            var teleports = new[]
            {
                new { group = 1, id = 11, code = "GATE_TEST_A", objectCode = "NPC_TEST_A", name = "Test Gate A", region, x = 100, y = 100, z = 0 },
                new { group = 1, id = 12, code = "GATE_TEST_C", objectCode = "NPC_TEST_C", name = "Test Gate C", region, x = 1800, y = 1800, z = 0 }
            };
            var links = new[] { new { group = 1, sourceId = 11, targetId = 12 } };
            await File.WriteAllTextAsync(Path.Combine(media, "teleports.json"), JsonSerializer.Serialize(teleports));
            await File.WriteAllTextAsync(Path.Combine(media, "teleportlinks.json"), JsonSerializer.Serialize(links));

            var repository = new NavMeshRepository();
            await repository.LoadAsync(root);
            if (repository.Nodes.Count != 3 || repository.RegionCount != 1)
                throw new InvalidOperationException("GZip region / node sayısı testi başarısız.");
            results.Add("[PASS] GZip region okuma ve NavPacker Nodes/Edges şeması.");

            if (repository.TeleportLinkCount != 1)
                throw new InvalidOperationException($"Yönlü teleport link testi başarısız: {repository.TeleportLinkCount} bağlantı.");
            results.Add("[PASS] (group,id) teleport eşleştirmesi ve yönlü link üretimi.");

            var start = new GameCoordinate(100, 100, 0, region);
            var end = new GameCoordinate(1800, 1800, 0, region);
            var planner = new RoutePlanner(repository);
            var forward = planner.Find(start, end);
            if (forward.TeleportCount != 1 || forward.Edges.Count != 1 || forward.Edges[0].Npc != "NPC_TEST_A")
                throw new InvalidOperationException("İleri yön teleport rota testi başarısız.");
            results.Add("[PASS] Multi-source Dijkstra ve ileri yön teleport seçimi.");

            var reverse = planner.Find(end, start);
            if (reverse.TeleportCount != 0 || reverse.Edges.Count != 2)
                throw new InvalidOperationException("Teleport yönlülüğü testi başarısız; ters yönde olmayan link kullanıldı.");
            if (reverse.Instructions.Any(step => step.Type == "move" && step.Distance > 35.001))
                throw new InvalidOperationException("Bot move segment sınırı testi başarısız.");
            results.Add("[PASS] Ters yön için olmayan teleport linki kullanılmıyor.");
            results.Add("[PASS] Bot rota komutları 35 birimlik hareket segmentlerine bölünüyor.");

            var world = NavMeshRepository.ToWorld(start);
            var mapPoint = new MapPoint(91 + world.Y / 192.0, 135 + world.X / 192.0);
            var roundTrip = MapProjection.MapToGame(mapPoint);
            if (roundTrip.Region != start.Region || Math.Abs(roundTrip.X - start.X) > 0.1 || Math.Abs(roundTrip.Y - start.Y) > 0.1)
                throw new InvalidOperationException("Harita / oyun koordinat dönüşümü testi başarısız.");
            results.Add("[PASS] Harita ↔ oyun koordinat dönüşümü.");

            var sectorEdgeMap = new MapPoint(91 + 50.0 / 192.0, 135 + 191.99 / 192.0);
            var sectorEdge = MapProjection.MapToGame(sectorEdgeMap);
            if ((sectorEdge.Region & 255) != 135 || sectorEdge.X != 1920)
                throw new InvalidOperationException("Bölge sınırı koordinat dönüşümü testi başarısız.");
            results.Add("[PASS] Bölge sınırı koordinat dönüşümü.");

            var dungeonCoordinate = new GameCoordinate(960, 960, 0, 32769);
            var dungeonMap = MapProjection.CoordinateToMap(dungeonCoordinate);
            var dungeonRoundTrip = MapProjection.MapToGame(dungeonMap, 32769, 0);
            if (Math.Abs(dungeonRoundTrip.X - dungeonCoordinate.X) > 0.1 ||
                Math.Abs(dungeonRoundTrip.Y - dungeonCoordinate.Y) > 0.1 ||
                dungeonRoundTrip.Region != 32769)
                throw new InvalidOperationException("Dungeon koordinat dönüşümü testi başarısız.");
            results.Add("[PASS] Dungeon harita / oyun koordinat dönüşümü.");

            var scenario = new TestScenario
            {
                Actions =
                [
                    new TestAction { Type = TestActionType.CityLoop },
                    new TestAction { Type = TestActionType.BuyItem, ItemName = "HP Potion", Quantity = 10, OnlyIfMissing = true }
                ]
            };
            var simulation = new ScenarioSimulator().Validate(scenario, new Dictionary<string, int> { ["HP Potion"] = 10 });
            if (!simulation.Any(x => x.Level == "SKIP" && x.Message.Contains("mağaza NPC", StringComparison.OrdinalIgnoreCase)) ||
                !simulation.Any(x => x.Level == "SKIP" && x.Message.Contains("NPC'ye gitmeye gerek yok", StringComparison.OrdinalIgnoreCase)))
                throw new InvalidOperationException("Koşullu satın alma / şehir döngüsü testi başarısız.");
            results.Add("[PASS] Envanter yeterliyse şehir döngüsü mağaza NPC'sini ziyaret etmiyor.");

            results.Add("[PASS] Tüm otomatik testler tamamlandı.");
            return results;
        }
        catch (Exception ex)
        {
            results.Add("[FAIL] " + ex.Message);
            return results;
        }
        finally
        {
            try { if (Directory.Exists(root)) Directory.Delete(root, true); } catch { }
        }
    }
}

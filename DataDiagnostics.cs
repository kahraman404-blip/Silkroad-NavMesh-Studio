namespace SilkroadNavMeshStudio;

internal static class DataDiagnostics
{
    public static IReadOnlyList<string> Run(NavMeshRepository repository, string dataRoot)
    {
        var lines = new List<string>();
        if (!repository.IsLoaded)
            return ["[ERROR] Önce NavMesh verisini yükleyin."];

        int walk = repository.Outgoing.Values.Sum(list => list.Count(e => e.Type == "walk"));
        int teleport = repository.Outgoing.Values.Sum(list => list.Count(e => e.Type == "teleport"));
        int nodesWithoutOutgoing = repository.Nodes.Keys.Count(id =>
            !repository.Outgoing.TryGetValue(id, out var list) || list.Count == 0);
        int incomingCount = repository.Outgoing.Values.SelectMany(x => x).GroupBy(x => x.To)
            .ToDictionary(x => x.Key, x => x.Count()).Count;
        int noIncoming = repository.Nodes.Keys.Count(id =>
            !repository.Outgoing.Values.Any(list => list.Any(edge => edge.To == id)));

        lines.Add("[INFO] NavMesh yüklemesi tamamlandı.");
        lines.Add($"[INFO] Region: {repository.RegionCount:N0}");
        lines.Add($"[INFO] Node: {repository.Nodes.Count:N0}");
        lines.Add($"[INFO] Yönlü edge: {repository.EdgeCount:N0} (walk {walk:N0}, teleport {teleport:N0})");
        lines.Add($"[INFO] Giriş kenarı olmayan node: {noIncoming:N0}");
        lines.Add($"[INFO] Çıkış kenarı olmayan node: {nodesWithoutOutgoing:N0}");
        lines.Add($"[INFO] NPC marker: {repository.NpcMarkers.Count:N0}");
        lines.Add($"[INFO] Teleport marker: {repository.TeleportMarkers.Count:N0}");
        lines.Add($"[INFO] Object marker: {repository.ObjectMarkers.Count:N0}");
        lines.Add($"[INFO] Eşleşen yönlü Media teleport bağlantısı: {repository.TeleportLinkCount:N0}");
        lines.Add($"[WARN] Eşleşmeyen / NPC kodu eksik teleport bağlantısı: {repository.UnresolvedTeleportLinkCount:N0}");

        string media = Path.Combine(dataRoot, "Media");
        foreach (string file in new[] { "npcpositions.json", "teleports.json", "teleportlinks.json", "teleportbuildings.json", "objectpositions.json" })
            lines.Add(File.Exists(Path.Combine(media, file))
                ? $"[OK] Media/{file}"
                : $"[WARN] Media/{file} bulunamadı.");

        int tested = 0;
        int failed = 0;
        foreach (var node in repository.Nodes.Values.Take(500))
        {
            if ((node.Region & 65535) > 32767) continue;
            var map = MapProjection.NodeToMap(node);
            var game = MapProjection.MapToGame(map);
            var world = NavMeshRepository.ToWorld(game);
            if (Math.Abs(world.X - node.X) > 0.11 || Math.Abs(world.Y - node.Y) > 0.11) failed++;
            tested++;
        }
        lines.Add(failed == 0
            ? $"[OK] Harita/oyun koordinat dönüşümü: {tested:N0} örnek başarılı."
            : $"[ERROR] Harita/oyun koordinat dönüşümünde {failed:N0}/{tested:N0} örnek uyuşmadı.");

        if (noIncoming > repository.Nodes.Count * 0.8)
            lines.Add("[WARN] Graph içinde çok sayıda giriş bağlantısız node var; route testleriyle bölge bağlantılarını doğrulayın.");
        if (repository.TeleportLinkCount == 0)
            lines.Add("[WARN] Kullanılabilir teleport edge yok. Media dosyalarını ve NPC objectCode eşleşmelerini kontrol edin.");

        return lines;
    }
}

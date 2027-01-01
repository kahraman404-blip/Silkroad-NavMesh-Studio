# Silkroad NavMesh Studio

Silkroad Online için OasisBot'tan bağımsız NavMesh inceleme ve rota test aracı.

## Gereksinimler
- Windows 10/11 x64
- .NET 8 Desktop Runtime (geliştirme için .NET 8 SDK)

## Veri klasörü
Programın yanına aşağıdaki yapıyı yerleştirin:

```
Data/
  NavData/
    index.json
    Regions/
      14660.json.gz
      ...
    Media/
      npcpositions.json
      teleports.json
      teleportlinks.json
      teleportbuildings.json
      objectpositions.json
```

NavMesh dosyaları uygulamaya gömülmez ve GitHub deposuna yüklenmez.

## Çalıştırma
Visual Studio ile `SilkroadNavMeshStudio.sln` açın veya proje klasöründe:
```powershell
dotnet run --project SilkroadNavMeshStudio.csproj
```

## İlk sürüm kapsamı
- Index.json ve region başına GZip JSON yükleme
- Region, X, Y, Z ile başlangıç/hedef belirleme
- Walk ve teleport kenarlarını ayrı gösterme
- Dijkstra ile rota arama ve JSON dışa aktarma
- Yüklenen veri istatistikleri ve snap uzaklıkları

> Not: İlk sürüm, web rota motorundaki region koordinat dönüşümünü ve graph şemasını esas alan bağımsız masaüstü test ortamıdır. Teleport giriş/çıkış hücrelerinin web motoruyla birebir portal eşlemesi sonraki doğrulama adımında tamamlanacaktır.

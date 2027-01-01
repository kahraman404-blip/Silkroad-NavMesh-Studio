# Silkroad NavMesh Studio

Silkroad Online için OasisBot'tan bağımsız NavMesh / hareket / şehir görevi test laboratuvarı.

## Şu anki özellikler

- Silkroad dünya haritası ve xSROMap tile düzeni
- Donwhang Cave katları, Qui-Shin B1–B6, Job Temple, Jupiter odaları, Flame Mountain, Cave of Meditation ve Kalia dungeon katmanları
- Haritayı sürükleyerek kaydırma, fare tekerleğiyle yakınlaştırma
- Haritadan başlangıç ve hedef noktası seçme
- NavMesh polygon katmanını harita üstünde gösterme
- NPC, teleport ve object marker katmanları (ayrı ayrı açılıp kapatılabilir)
- Açılışta yalnızca index.json / Index.json yükleme; Region NavMesh verilerini rota hesaplanana kadar belleğe almama
- Rota hesaplanırken Regions/*.json.gz dosyalarını arka planda yükleme ve sonraki rotalar için bellekte tutma
- NavPacker biçimindeki Nodes sözlüğü ve Edges dizisini okuma
- Walk bağlantılarını iki yönlü, teleport bağlantılarını yönlü tutma
- Media/teleports.json + Media/teleportlinks.json üzerinden (group,id) kimlikli teleport grafı oluşturma
- Botun çoklu başlangıç/hedef adayı kullanan Dijkstra yaklaşımıyla rota testi
- 80 birim bağlantı mesafesi, 64 aday ve 100 birim teleport maliyetini bot davranışıyla eşleme
- Botun komut biçimine uygun 35 birimlik move segmentleri ve teleport adımları üretme
- Rota raporu JSON, OasisBot uyumlu .rbs komut dosyası ve görev senaryosu JSON dışa aktarma
- Veri / graph / koordinat dönüşümü tanılama
- Sentetik GZip veri kümesiyle otomatik rota, yönlü teleport, koordinat ve koşullu alışveriş self-testleri
- GitHub Actions üzerinden Windows x64 publish artifact
- Şehir döngüsü, gitme, satın alma, teleport ve bekleme adımlarından test senaryosu oluşturma

## Veri klasörü

Programın yanında veya istediğiniz bir dizinde aşağıdaki yapıyı kullanın:

```text
Data/
└── NavData/
    ├── index.json
    ├── Regions/
    │   ├── 14660.json.gz
    │   └── ...
    └── Media/
        ├── npcpositions.json
        ├── teleports.json
        ├── teleportlinks.json
        ├── teleportbuildings.json
        └── objectpositions.json
```

index.json içindeki Regions listesi ve links bölge komşuluk haritası desteklenir. Region dosyalarında Nodes object ve Edges array formatı beklenir. Veriler GitHub'a eklenmez.

## Çalıştırma

- Windows 10/11 x64
- .NET 8 SDK veya .NET 8 Desktop Runtime

Visual Studio ile SilkroadNavMeshStudio.sln açın veya:

```powershell
dotnet run --project SilkroadNavMeshStudio.csproj
```

## Test akışı

1. Data/NavData klasörünü seçip **Verileri yükle**. Bu aşamada yalnızca index.json ve harita marker dosyaları okunur; NavMesh polygon/node verileri ekrana çizilmez.
2. **Otomatik sistem testleri** ile uygulamanın GZip okuyucu, rota algoritması, teleport yönü ve koordinat dönüşümü testlerini çalıştır.
3. **Veri / bağlantı denetimi** ile kendi dosyalarını, marker'ları ve teleport bağlantılarını kontrol et.
4. **Haritadan başlangıç seç** ve haritaya tıkla.
5. **Haritadan hedef seç** ve haritaya tıkla.
6. **Rotayı hesapla ve test et**. Region NavMesh dosyaları bu aşamada arka planda yüklenir; sonraki hesaplamalarda bellekteki graph kullanılır. Turuncu çizgi yürüyüşü, mor kesikli çizgi teleport geçişini gösterir.
7. **Bot komut dosyası (.rbs) dışa aktar** ile OasisBot'un kullandığı move / teleport komut biçimini al.
8. İstersen şehir döngüsü / satın alma / gitme adımlarını ekleyip senaryoyu doğrula ve JSON olarak kaydet.

## Önemli sınırlar

- Harita tile'ları internetten JellyBitz/xSROMap CDN adresinden alınır; çevrimdışı kullanım için tile cache / yerel tile paketi sonraki aşamada eklenebilir.
- Donwhang Cave için Z katı seçimi bulunur; GM Room ve Fortress Prison gibi haritası kaynakta bulunmayan özel katmanlar listede yoktur.
- Görev senaryosu şu an yapısal simülasyondur; oyun istemcisine bağlanıp NPC ile konuşmaz, eşya satın almaz veya gerçek karakter hareket ettirmez.
- NPC hizmet türleri / mağaza envanteri ve alışveriş koşulları, botun mevcut veri/ayar yapısıyla eşleştirildikten sonra gerçek rota görevlerine bağlanacaktır.
- Rota motoru botun mevcut multi-source Dijkstra ve teleport-link davranışını temel alır; web reposunun rota motoru kullanılmaz.

## Windows uygulamasını indirme

GitHub Actions tamamlandığında son başarılı Build çalışmasının **SilkroadNavMeshStudio-win-x64** artifact dosyasını Actions sayfasından indirebilirsiniz. Kaynak ZIP: https://github.com/kahraman404-blip/Silkroad-NavMesh-Studio/archive/refs/heads/main.zip

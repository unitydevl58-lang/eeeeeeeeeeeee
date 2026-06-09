# Codex Proje Geliştirme Dokümanı

Tarih: 2026-06-07  
Proje kökü: `/Users/mertcanoncul/Documents/Works/01GameProjects/Active/sss-main`

Bu dosya, proje üzerinde tekrar çalışırken Codex'in ve geliştiricinin hızlıca bağlam kazanması için yazılmış canlı geliştirme notudur. Refactor başlamadan önce mevcut projenin nasıl kodlandığını, ne yapmaya çalıştığını, hangi dosyaların aktif omurga olduğunu ve hangi yerlerin kırılgan olduğunu özetler.

## 1. Projenin Ana Amacı

Bu Unity projesi, temel tasarım eğitimindeki "yüzeyden hacme geçiş" çalışmasını MR/XR ortamında deneyimlenebilir hale getirmeye çalışıyor. Kullanıcı metin, HUD veya konuşma girdisiyle temel geometrik formlar üretmek istiyor; sistem de bu girdiyi LLM üzerinden JSON komutlarına çevirip sahnede voxel tabanlı üç boyutlu biçimler oluşturuyor.

Projenin hedef ürünü şu şekilde okunmalı:

- Temel geometrik formlar: küp/kare/dikdörtgen karşılığı, silindir/daire karşılığı, üçgen prizma/üçgen karşılığı, küre vb.
- Yüzey ilişkileri: temas, örtüşme, içe girme, birleşme, eksilme, kesişme, kopma, denk gelme.
- Hacimsel çıktı: Unity sahnesinde yakalanabilir, taşınabilir, çarpışabilir, hizalanabilir MR nesneleri.
- Öğrenme desteği: LLM'nin sahne durumunu okuyup kullanıcıya üretim, kompozisyon ve fizik/CSG sonucu hakkında geri bildirim vermesi.
- Deneyim modları: ana menü, showcase üretimleri, sandbox prototipi ve aktif geometri üretim akışı.

## 2. PDF Kaynağı ve Akademik Dayanak

Kullanıcının verdiği PDF:

`/Users/mertcanoncul/Downloads/ISAS2018-ProceedingsBook2-2.pdf`

PDF'deki makale:

`Temel Tasarım Eğitiminde Yüzeyden Hacime Geçiş Çalışmalarının Biçim Üretimi Bağlamında Değerlendirilmesi`  
Handan Özsırkıntı Kasap, Anday Türkmen, SETSCI Conference Indexing System, Volume 3, 2018, s.155-162.

Makalenin projeye çevrilen ana fikri:

1. Öğrenciler sınırlı bir iki boyutlu düzlemde temel geometrik formlarla kompozisyon kurar.
2. Kompozisyon en az iki temel tasarım ilkesi taşır.
3. İki boyutlu yüzey ilişkileri üç boyutlu hacimsel makete dönüştürülür.
4. Son ürün, form ilişkileri, organizasyon biçimi, renk, malzeme ve tasarım ilkeleri üzerinden değerlendirilir.

Projede desteklenmesi gereken kavramsal set:

- Wong form ilişkileri: detachment/kopma, touching/temas, overlapping/örtüşme, penetration/içe girme, union/birleşme, subtraction/eksilme, intersection/kesişme, coinciding/denk gelme.
- Ching organizasyon şemaları: linear/çizgisel, clustered/kümeli, gridal/grid, radial/ışınsal, centralized/merkezi.
- Temel tasarım ilkeleri: uyum/harmoni, proporsiyon/orantı, denge, hiyerarşi, hakimiyet/vurgu, benzerlik ve karşıtlık.
- Alt ilkeler: tekrar, ritim, asimetri, boyut, parçalar, kümeler, renk, süreklilik, oran, simetri, açık-koyu, şekil, kalınlık, form.
- Renk/malzeme mantığı: fiziksel makette siyah-beyaz-gri baskın; kırmızı/mavi/sarı çoğunlukla vurgu için kullanılıyor. Dijital projede bu renkler materyal karşılıkları ve vurgu sistemi olarak ele alınmalı.

## 3. Teknik Ortam

- Unity sürümü: `6000.3.8f1`
- Önemli paketler:
  - `com.unity.render-pipelines.universal` 17.4.0
  - `com.unity.xr.interaction.toolkit` 3.4.1
  - `com.unity.xr.hands` 1.7.3
  - `com.unity.xr.openxr` 1.16.1
  - `com.unity.xr.arfoundation` 6.4.2
  - `com.unity.xr.androidxr-openxr` 1.2.0
  - `com.unity.xr.meta-openxr` 2.5.0
  - `com.unity.inputsystem` 1.19.0
  - `com.unity.nuget.newtonsoft-json` 3.2.2
  - `com.unity.probuilder` 6.0.9
  - `com.unity.test-framework` 1.6.0
  - DOTween, TextMesh Pro, XR Interaction Toolkit örnekleri ve başka vendor/sample assetleri.

Özel proje kodu:

- `Assets/_Assets/Scripts` altında 121 C# dosyası var.
- Toplam özel C# satırı yaklaşık 17.261.
- En büyük dosyalar:
  - `Assets/_Assets/Scripts/GeometryManager.cs` - 2000 satır
  - `Assets/_Assets/Scripts/GeminiConnection.cs` - 1220 satır
  - `Assets/_Assets/Scripts/UI/GlobalHUDManager.cs` - 821 satır
  - `Assets/_Assets/Scripts/Core/SpatialFormPipeline.cs` - 693 satır
  - `Assets/_Assets/Scripts/InteractionMath/ShapeInteractionManager.cs` - 594 satır

## 4. Sahne Durumu

Mevcut gerçek sahne dosyaları:

- `Assets/_Assets/Scenes/MainMenu_Scene.unity`
- `Assets/_Assets/Scenes/Showcase_Scene.unity`
- `Assets/_Assets/Scenes/Sandbox_Scene.unity`

İlk taramada Build Settings içinde ayrıca şu sahneler kayıtlı görünüyordu, fakat dosyaları mevcut değildi:

- `Assets/_Assets/Scenes/Core_XR_Setup.unity`
- `Assets/_Assets/Scenes/Core_Managers.unity`
- `Assets/_Assets/Scenes/Environment_And_Logic.unity`

2026-06-07 stabilizasyonunda `ProjectSettings/EditorBuildSettings.asset` yalnızca gerçekten var olan üç sahneye indirildi. `HoloLensApp.Core.GameManager` core additive sahneler yüklenemezse runtime manager bootstrap yoluna düşüyor; ileride additive core mimariye dönülecekse bu üç core sahne `Assets/_Assets/Scripts/Editor/MultiSceneArchitectureSetup.cs` üzerinden yeniden üretilmeli.

## 5. Aktif Çalışma Akışı

Aktif akış kabaca şu zincirle çalışıyor:

```mermaid
flowchart TD
    A["HUD / Speech / UI Input"] --> B["GeminiConnection"]
    B --> C["Prompt normalize + local command detection"]
    C --> D{"Komut lokal mi?"}
    D -->|"Evet"| E["Reset / Showcase / SpatialOp / CSG"]
    D -->|"Hayır"| F["Local OpenAI-compatible endpoint"]
    F --> G["LLM JSON response extraction"]
    G --> H["GeometryManager.ProcessCommandJson"]
    H --> I["DesignCommand parse + validation-lite"]
    I --> J["Voxel object creation"]
    J --> K["Rigidbody + Collider + XRGrabInteractable + GridSnapper"]
    K --> L["ShapeInteractionManager / CSGFormManager / SpatialFormPipeline"]
    L --> M["Physics and design feedback back to LLM/HUD"]
```

### 5.1 Input ve UI

- `Assets/_Assets/Scripts/UI/GlobalHUDManager.cs`
  - Runtime world-space MR HUD oluşturuyor.
  - Ana menü, showcase, sandbox, chat input, status text, feedback kartı ve Türkçe sanal klavye gibi parçaları yönetiyor.
  - `GeminiConnection.SetHUDReferences(...)` çağırıp chat girdi/çıktılarını bağlıyor.

- `Assets/_Assets/Scripts/SpeechInputManager.cs`
  - Windows `DictationRecognizer` ile konuşma girdisini alıyor.
  - Sonuçları `GeminiConnection.SubmitSpeechInput(...)` ile aynı LLM/geometri akışına sokuyor.
  - Platform bağımlı olduğu için Windows dışı buildlerde dikkatli ele alınmalı.

### 5.2 LLM Katmanı

- `Assets/_Assets/Scripts/GeminiConnection.cs`
  - Adı Gemini olsa da aktif transport şu an yerel OpenAI-compatible LM Studio benzeri endpoint:
    - `http://localhost:1234/v1/chat/completions`
  - 2026-06-07: Endpoint, model adı, temperature ve max token ayarları Inspector’dan değiştirilebilir hale getirildi.
  - `LOCAL_LLM_API_KEY` ve `GEMINI_API_KEY` environment fallbackleri destekleniyor; fakat aktif transport Gemini API değil.
  - Prompt temizleme, Türkçe/İngilizce komut normalizasyonu, sahne geçmişini prompta ekleme, JSON çıkarma, cooldown/rate-limit benzeri davranışlar, HUD feedback ve spatial operation dispatch aynı sınıfta toplanmış.

- `Assets/_Assets/Scripts/API/*`
  - Daha temiz ve modüler bir Gemini API katmanı var.
  - `GeminiApiClient` gerçek Google Gemini endpoint'ine gidiyor:
    - `https://generativelanguage.googleapis.com/v1beta/models/gemini-2.5-flash:generateContent?key=`
  - `GeminiRequestFactory`, `GeminiPromptComposer`, `GeminiResponseParser`, `EnvironmentApiKeyProvider` gibi daha iyi ayrıştırılmış parçalar mevcut.
  - Ancak aktif sahne akışında ana omurga hâlâ `GeminiConnection`.

Refactor kararı: Yerel LLM akışı artık ayarlanabilir hale getirildi, fakat sınıf adı ve eski Gemini terminolojisi hâlâ karışıklık yaratıyor. Uzun vadede provider abstraction yazılmalı; gerçek Gemini hedeflenecekse `API/*` katmanı aktif akışa bağlanmalı.

### 5.3 Geometri Katmanı

- `Assets/_Assets/Scripts/GeometryManager.cs`
  - Şu an aktif geometri motoru.
  - `DesignCommand` modelini aynı dosyada tutuyor.
  - JSON parse ediyor, renk/şekil aliaslarını çözüyor, additive veya rebuild scene mantığını uyguluyor.
  - `cube`, `sphere`, `cylinder`, `triangularPrism` gibi voxel tabanlı formlar üretiyor.
  - `count`, `rotation`, `scale`, `scaleVector`, `positionOffset`, `binaryPartition`, `formInteraction`, `organizationSchema`, `designPrinciple`, `subPrinciple` gibi ISAS 2018 pedagojik alanlarını kısmen destekliyor.
  - Nesneleri `AI_Scene` altında oluşturuyor.
  - Her voxel için primitive GameObject üretme eğilimi var; çok parçalı sahnelerde performans riski yüksek.
  - Oluşan objelere physics, collider, grab, snap ve etkileşim componentleri ekleniyor.

- `Assets/_Assets/Scripts/Geometry/*`
  - Daha temiz, modüler bir ikinci geometri mimarisi var.
  - `GeometryCommand`, parser, validator, command processor, layout servisleri, voxel generatorlar, `VoxelMeshBuilder`, `VoxelSceneBuilder`, `MaterialCache` gibi parçalar ayrılmış.
  - Bu mimari refactor için iyi hedef ama şu an aktif monolitik akışın tüm özelliklerini taşımıyor. Özellikle `DesignCommand` içindeki ISAS alanları, count, rotation, scaleVector, world position gibi alanlarla eşitlenmeli.

Refactor kararı: `GeometryManager` bir anda silinmemeli. Önce aktif davranış testlenip `Geometry/*` katmanına parça parça taşınmalı.

### 5.4 MR Etkileşim, Snapping ve CSG

- `Assets/_Assets/Scripts/Snapping/GridSnapper.cs`
  - Objeleri grid mantığına oturtuyor.

- `Assets/_Assets/Scripts/Snapping/SpatialAlignmentManager.cs`
  - Spatial alignment ve occupancy mantığını yönetiyor.

- `Assets/_Assets/Scripts/InteractionMath/ShapeInteractionManager.cs`
  - Form kayıtları, yakınlık/temas ilişkileri, CSG istekleri ve seçme eventleriyle ilgileniyor.

- `Assets/_Assets/Scripts/InteractionMath/CSGFormManager.cs`
  - Union, subtraction, intersection gibi CSG operasyonları için ana manager.
  - ProBuilder CSG sağlayıcısıyla çalışıyor.

- `Assets/_Assets/Scripts/Core/SpatialFormPipeline.cs`
  - CSG, fragmentation, scaling, slicing, merge gibi daha yüksek seviye spatial operasyonları koordine ediyor.
  - Operasyon sonuçlarını LLM/HUD tarafına geri bildirebiliyor.

- `Assets/_Assets/Scripts/InteractionMath/WongMathUtility.cs`
  - Wong form ilişkilerinin ölçümü/yorumlanması için matematik yardımcıları içeriyor.

CSG tarafında kritik nokta: `GeometryManager` voxel objelerinde mesh çoğu zaman child voxel objelerinde duruyor. `CSGFormManager.ProcessCSGOperation` root üzerinde `MeshFilter` beklediğinde erken hata verebiliyor. `PbCSGProvider` child meshlerden proxy üretebiliyor ama erken guard yüzünden oraya ulaşamama riski var.

### 5.5 Showcase ve Sandbox

- `Assets/_Assets/Scripts/Showcase/*`
  - Abstract City, Radial Monument, Deconstruction gibi hazır gösterim sahneleri/animasyonları üretiyor.
  - Kullanıcıya projenin "tasarım üretimi" potansiyelini hızlı göstermeye yarıyor.

- `Assets/_Assets/Scripts/Sandbox/*`
  - Daha bağımsız bir prototip akışı.
  - `SandboxEngine`, `SandboxUIManager`, `BlueprintManager`, `NLPCommandParser`, `FormInteractionSolver`, `SandboxBaker`, `SandboxObject` gibi parçalar var.
  - Doghouse/table gibi blueprint örnekleri ve ayrı CSG kopyası bulunuyor.

Bu iki mod ana LLM/geometri omurgasından ayrı gelişmiş görünüyor. Refactor sırasında "aktif ürün akışı" ile "demo/prototip akışı" ayrımı netleştirilmeli.

## 6. Şu An Proje Neler Yapabiliyor?

Mevcut koddan görülen kabiliyetler:

- MR/XR tabanlı Unity sahnesi kurma.
- Runtime HUD ve menü oluşturma.
- Metin veya konuşma girdisini LLM komutuna dönüştürme.
- Yerel OpenAI-compatible LLM endpoint'ine istek gönderme.
- LLM cevabından JSON komut çıkarma.
- JSON ile voxel tabanlı küp/küre/silindir/üçgen prizma üretme.
- Renk, ölçek, konum, rotasyon, adet ve bazı pedagojik metadata alanlarını işleme.
- Additive sahne mantığıyla önceki objeleri koruyarak yeni objeler ekleme.
- `rebuildScene`/reset gibi sahne yenileme davranışları.
- Objeye Rigidbody, Collider, XRGrabInteractable, GridSnapper ekleme.
- Grid snapping ve spatial alignment denemeleri.
- Wong ilişkileri ve CSG operasyonları için matematik/manager katmanı.
- Showcase jeneratörleriyle hazır kompozisyon gösterimleri.
- Sandbox içinde blueprint ve form interaction prototipi.

## 7. Bilinen Kırılganlıklar ve Muhtemel Hatalar

1. LLM provider kimliği karışık.
   - Dosya ve alan adları Gemini diyor.
   - Aktif istek yerel OpenAI-compatible endpoint'e gidiyor.
   - `API/*` Gemini katmanı daha temiz ama aktif değil.

2. İki ayrı geometri mimarisi var.
   - Aktif: `GeometryManager.cs`.
   - Modüler aday: `Assets/_Assets/Scripts/Geometry/*`.
   - İkisi aynı model alanlarına sahip değil.

3. Monolitik sınıflar çok büyük.
   - `GeometryManager`, `GeminiConnection`, `GlobalHUDManager`, `SpatialFormPipeline` sınıfları refactor önceliği.

4. Build Settings eksik sahnelere referans veriyordu.
   - 2026-06-07: Eksik core sahne kayıtları kaldırıldı.
   - Runtime fallback hâlâ var; additive core mimari istenirse sahneler yeniden üretilmeli.

5. CSG root/child mesh uyumsuzluğu riski var.
   - Voxel meshleri child objelerdeyse root `MeshFilter` guard'ı CSG'yi durdurabilir.

6. `GeometryManager.CloneCommand()` alan kaybı riski taşıyor.
   - `ScaleVector`, `Count`, `WorldPosition` gibi alanlar kopyalanmazsa split/history/rebuild davranışı bozulabilir.

7. `ShapeInteractionManager` event listener temizliği riskli.
   - Lambda ile eklenen select listenerlar unregister sırasında kaldırılmayabilir.

8. Per-voxel GameObject üretimi performans sorunu yaratabilir.
   - Çok subdivision veya çok count kullanıldığında sahne ağırlaşabilir.
   - `VoxelMeshBuilder` gibi tek mesh yaklaşımı uzun vadede daha doğru.

9. CSG kodu iki yerde kopyalanmış görünüyor.
   - `InteractionMath/pb_CSG`
   - `Sandbox/CSG`
   - Tek kaynak haline getirilmeli.

10. Test altyapısı yok denecek kadar zayıf.
    - Unity Test Framework paketi var, ama özel kod için belirgin EditMode/PlayMode testleri yok.
    - Özel asmdef de görünmüyor.

## 8. Refactor Sırasında Korunacak Davranışlar

Refactor yaparken şu davranışlar bozulmamalı:

- HUD'dan yazılan komut `GeminiConnection.SubmitFromHUD(...)` ile çalışmalı.
- Konuşma girdisi `GeminiConnection.SubmitSpeechInput(...)` ile aynı yola girmeli.
- LLM cevabı JSON blok içinde veya düz metin içinde gelse bile JSON çıkarılabilmeli.
- `AI_Scene` root mantığı korunmalı veya geçiş adapterı sağlanmalı.
- Eski Türkçe JSON alan adları ve yeni İngilizce alan adları birlikte desteklenmeli.
- Objeler kameranın önünde tutarlı session anchor ile oluşmalı.
- Reset ve rebuild davranışları önceki sahneyi beklenen şekilde temizlemeli.
- Üretilen objeler grab edilebilir, collider/physics sahibi ve snapping'e uygun kalmalı.
- CSG ve spatial operation sonuçları LLM/HUD tarafına geri bildirim olarak dönebilmeli.
- Showcase ve Sandbox sahneleri ana refactor yüzünden kırılmamalı.

Unity sahne referansları nedeniyle class/field isimleri rastgele değiştirilmemeli. Serialized field rename gerekiyorsa `[FormerlySerializedAs]` kullanılmalı.

## 9. Önerilen Refactor Yol Haritası

### Aşama 0 - Stabilizasyon

- Unity editor compile hatalarını çıkar.
- Build Settings ile gerçek sahne dosyalarını eşitle.
- `README.md` yerine bu dokümanı referans alan kısa proje açıklaması ekle.
- LLM provider kararını netleştir:
  - Yerel LLM ise `GeminiConnection` adı ve config sadeleşsin.
  - Gerçek Gemini ise `API/*` katmanı aktif hale gelsin.

### Aşama 1 - Hata Düzeltmeleri

- CSG root/child mesh guard hatasını düzelt.
- `CloneCommand()` tüm `DesignCommand` alanlarını kopyalasın.
- `ShapeInteractionManager` listener ekleme/çıkarma mantığını güvenli hale getir.
- Build Settings'teki eksik core scene referanslarını ya üret ya kaldır. 2026-06-07: Kaldırıldı.
- Prompt/response logging'i geliştir, geçersiz JSON'da kullanıcıya net hata ver.

### Aşama 2 - Model Birleştirme

- `DesignCommand` ve `GeometryCommand` tek bir ortak modele indirgensin.
- Ortak model şu alanları taşımalı:
  - `Action`
  - `Shape`
  - `Subdivision`
  - `ColorValue`
  - `PositionOffset`
  - `WorldPosition`
  - `Scale`
  - `ScaleVector`
  - `Rotation`
  - `Count`
  - `BinaryPartition`
  - `FormInteraction`
  - `OrganizationSchema`
  - `DesignPrinciple`
  - `SubPrinciple`

### Aşama 3 - Geometri Motorunu Parçalama

`GeometryManager` şu alt servislere ayrılabilir:

- Command parsing
- Command validation
- Scene history/session anchor
- Layout/count expansion
- Voxel generation
- Material/color resolving
- Unity object building
- Interaction component attachment
- CSG dispatch

Mevcut `Assets/_Assets/Scripts/Geometry/*` klasörü bu hedef için iyi başlangıç, ama aktif davranış eşitlenmeden monolit silinmemeli.

### Aşama 4 - UI ve Deneyim Modları

- `GlobalHUDManager` içinden:
  - navigation/menu
  - chat panel
  - virtual keyboard
  - status/feedback
  - scene-specific controls
  ayrı componentlere bölünsün.

- Showcase ve Sandbox için bağımsız facade yazılsın. Ana LLM/geometri akışıyla ortaklaşacak parçalar netleştirilsin.

### Aşama 5 - Testler

Öncelikli test adayları:

- JSON parser:
  - English/Turkish aliaslar
  - wrapped commands
  - invalid JSON
  - `count`, `rotation`, `scaleVector`, `binaryPartition`
- Color resolver:
  - Türkçe/İngilizce renkler
  - fallback renk
- Shape parser:
  - cube/sphere/cylinder/triangularPrism aliasları
- Command expansion:
  - count ile çoklu obje
  - rebuild/additive farkı
- Wong relation mapping:
  - touching, overlapping, intersection, subtraction vb.
- CSG:
  - child meshli voxel root üzerinden işlem başlatabilme.

## 10. PDF'den Ürüne Çevrilecek Özellik Listesi

Bu proje sadece "şekil oluşturma" olarak kalmamalı. PDF'deki eğitim mantığına göre ürün deneyimi şu akışı desteklemeli:

1. Kullanıcı iki temel form seçer veya komutla söyler.
   - Örnek: "iki kare ile temas eden çizgisel bir kompozisyon oluştur"

2. Kullanıcı Wong ilişkisini belirtir.
   - temas, kesişme, eksilme, içe girme, birleşme vb.

3. Kullanıcı organizasyon şemasını belirtir.
   - çizgisel, kümeli, gridal, ışınsal, merkezi.

4. Kullanıcı tasarım ilkesini belirtir.
   - denge, ritim, tekrar, oran, vurgu vb.

5. Sistem üç boyutlu hacimsel karşılık üretir.
   - Voxel tabanlı veya mesh tabanlı.

6. Sistem kullanıcıya pedagojik feedback verir.
   - "Bu kompozisyon çizgisel organizasyonu ve tekrar ilkesini güçlendiriyor."
   - "Kesişme ilişkisi hacimde ortak hacim üretir; CSG intersection ile görünür kılınabilir."

7. Kullanıcı MR ortamında objeleri taşır, yaklaştırır, çarpıştırır veya CSG uygular.

8. Sistem son durumu analiz edip LLM'ye veya HUD'a geri bildirir.

## 11. Komut ve Prompt Tasarım Notları

LLM'den istenecek JSON mümkün olduğunca dar ve deterministik olmalı. Örnek hedef şema:

```json
{
  "commands": [
    {
      "action": "create",
      "shape": "cube",
      "color": "white",
      "subdivision": 3,
      "position": [0, 0, 0],
      "scale": 1,
      "scaleVector": [1, 1, 1],
      "rotation": [0, 0, 0],
      "count": 2,
      "formInteraction": "touching",
      "organizationSchema": "linear",
      "designPrinciple": "harmony",
      "subPrinciple": "repetition"
    }
  ],
  "rebuildScene": false
}
```

LLM'ye fazla serbestlik verilirse Unity tarafında parser ve sahne davranışı kırılıyor. Prompt; desteklenen şekil, renk, ilişki ve organizasyon listelerini açıkça sınırlandırmalı.

## 12. Geliştirirken Kullanılacak Hızlı Kontrol Komutları

Özel scriptleri listele:

```bash
rg --files Assets/_Assets/Scripts
```

En büyük C# dosyalarını bul:

```bash
find Assets/_Assets/Scripts -name '*.cs' -print0 | xargs -0 wc -l | sort -nr | head -30
```

LLM provider referanslarını bul:

```bash
rg "localhost:1234|generativelanguage|GEMINI_API_KEY|chat/completions" Assets/_Assets/Scripts
```

Sahne dosyalarını kontrol et:

```bash
find Assets/_Assets/Scenes -maxdepth 1 -type f | sort
```

Build Settings'i kontrol et:

```bash
sed -n '1,220p' ProjectSettings/EditorBuildSettings.asset
```

## 13. Kodlama Üslubu İçin Notlar

- Büyük davranış değişiklikleri küçük adapterlar arkasında yapılmalı.
- Unity serialized fieldları korunmalı; gerekirse `[FormerlySerializedAs]` kullanılmalı.
- Runtime sahne objesi isimleri (`AI_Scene`, manager singleton adları vb.) değiştirilirse bütün referanslar taranmalı.
- Parser ve validator saf C# sınıflarına taşınmalı; Unity bağımlı kod builder/scene tarafında kalmalı.
- LLM response parsing, geometri üretimi ve UI feedback birbirinden ayrılmalı.
- Yeni test yazılacaksa önce parser/validator gibi Unity sahnesi gerektirmeyen katmandan başlanmalı.
- Performans refactorunda per-voxel GameObject yerine combined mesh yaklaşımı hedeflenmeli, ama grab/CSG/snapping davranışı doğrulanmadan geçiş yapılmamalı.

## 14. Sonraki Refactor İçin İlk İş Listesi

1. Unity compile durumunu gör.
2. Build Settings sahne sorununu düzelt. 2026-06-07: Gerçekten var olan sahnelerle eşitlendi.
3. LLM provider kararını netleştir. 2026-06-07: Yerel OpenAI-compatible provider configurable yapıldı; isimlendirme/provider abstraction hâlâ yapılmalı.
4. `CSGFormManager` root/child mesh problemini düzelt. 2026-06-07: Root yerine hierarchy mesh kontrolüne geçildi.
5. `CloneCommand()` alanlarını tamamla. 2026-06-07: `ScaleVector`, `WorldPosition`, `Count` ve null guard eklendi.
6. `DesignCommand` ile `GeometryCommand` modelini birleştirme planını uygula.
7. `GeometryManager` için parser/validator extraction ile küçük refactor başlat.
8. Parser ve command mapping için EditMode testleri ekle.

Bu doküman refactor ilerledikçe güncellenmeli. Büyük bir parça taşındığında "aktif akış hangi dosyadan geçiyor?" sorusunun cevabı burada güncel kalmalı.

## 15. Yapılan Stabilizasyonlar

2026-06-07 ilk geliştirme turu:

- `ProjectSettings/EditorBuildSettings.asset`
  - Dosya olarak var olmayan `Core_XR_Setup`, `Core_Managers`, `Environment_And_Logic` sahne kayıtları kaldırıldı.
  - Build Settings artık `MainMenu_Scene`, `Showcase_Scene`, `Sandbox_Scene` ile gerçek dosya durumuna uyumlu.

- `Assets/_Assets/Scripts/GeometryManager.cs`
  - `CloneCommand()` null guard aldı.
  - `ScaleVector`, `WorldPosition`, `Count` kopyalanır hale geldi.
  - Split/history/rebuild/count akışlarında alan kaybı riski azaltıldı.

- `Assets/_Assets/Scripts/InteractionMath/CSGFormManager.cs`
  - CSG ön kontrolü root `MeshFilter` zorunluluğundan çıkarıldı.
  - Artık operand hierarchy içinde herhangi bir geçerli `MeshFilter.sharedMesh` varsa işlem provider'a bırakılıyor.

- `Assets/_Assets/Scripts/InteractionMath/PbCSGProvider.cs`
  - Child mesh combine listesi yalnızca geçerli meshlerden kuruluyor.
  - Boş `CombineInstance` slotlarının CSG proxy üretimini bozma riski kaldırıldı.

- `Assets/_Assets/Scripts/InteractionMath/ShapeInteractionManager.cs`
  - Grab event listener lambdaları referanslı `UnityAction` olarak saklanıyor.
  - `UnregisterForm`, `RefreshTrackedForms` ve `OnDestroy` artık listenerları temizliyor.
  - Disable/enable veya scene reload sonrası duplicate callback riski azaltıldı.

- `Assets/_Assets/Scripts/GeminiConnection.cs`
  - Yerel OpenAI-compatible endpoint, model adı, temperature ve max token değerleri Inspector’dan ayarlanabilir hale getirildi.
  - `LOCAL_LLM_API_KEY` ve `GEMINI_API_KEY` environment fallbackleri kullanılabilir hale geldi.
  - Prompt örnekleri artık PDF/ISAS pedagojik alanlarını JSON’a da yazdırıyor: `formInteraction`, `organizationSchema`, `designPrinciple`, `subPrinciple`.

2026-06-07 PDF özellik tamamlama turu:

- `Assets/_Assets/Scripts/GeometryManager.cs`
  - Wong ilişkileri artık gerçek obje ölçeğine göre merkez mesafesi hesaplıyor. `scale [1,1,1]` için temas mesafesi 1m kabul ediliyor.
  - Ching organizasyon şemaları fiziksel layout üretiyor: `linear`, `grid`, `central`, `radial`, `clustered`.
  - `detachment`, `touching`, `overlapping`, `penetration`, `union`, `subtraction`, `intersection`, `coinciding` için ayrı mesafe davranışı eklendi.
  - Masa/kulübe gibi çok parçalı, özel pozisyonlu kompozit üretimler layout tarafından ezilmesin diye koruma eklendi.
  - PDF’deki üçgen formu için `TriangularPrism` aktif voxel üretimi eklendi.
  - Lokal `kare/dikdortgen/daire/ucgen` komutları için yüzeyden hacme ölçek profilleri eklendi; split işlemi artık gerçek voxel shape partition kullanıyor.

- `Assets/_Assets/Scripts/Core/Symbols/KeywordSymbolicInputAnalyzer.cs`
  - PDF’de geçen temel yüzey formları tanınıyor: `kare`, `dikdortgen`, `daire`, `ucgen`.
  - Alt ilkeler ayrı yakalanıyor: `repetition`, `rhythm`, `symmetry`, `asymmetry`, `ratio`, `parts`, `color`, `value`, vb.

- `Assets/_Assets/Scripts/Geometry/Data/VoxelShape.cs`
  - `TriangularPrism` eklendi.

- `Assets/_Assets/Scripts/Geometry/Generation/TriangularPrismVoxelShapeGenerator.cs`
  - Modüler geometri mimarisi için X/Y üçgen kesitli, Z yönünde ekstrüde voxel prizma generatoru eklendi.

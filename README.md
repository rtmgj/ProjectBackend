# ProjectBackend

Lazer kesim teklif platformunun **CAD analiz servisi**. Yüklenen bir `.dxf` dosyasını **FreeCAD + Python** ile analiz eder; parçanın en/boy ölçüsünü, toplam kesim uzunluğunu ve pierce (dalış) sayısını döner. ASP.NET Core (.NET 10) minimal Web API'dir; asıl işi bir Python scriptini (`analyze_dxf.py`) FreeCAD headless (`freecadcmd`) ile çalıştırarak yapar.

Bu, üç repodan biridir:

| Repo | Rol |
|------|-----|
| **ProjectBackend** (bu repo) | `.dxf` → geometri analizi (FreeCAD) |
| umbraco-project | CMS, üyelik, malzeme/fiyat verisi, teklif hesabı |
| laser-cutting-configurator | Next.js müşteri arayüzü |

Umbraco, bu servise typed `HttpClient` ile bağlanır; frontend ise proxy ile. **Sözleşmenin sahibi bu repodur** — DTO alanı silmek/yeniden adlandırmak breaking değişikliktir, alan eklemek güvenlidir.

---

## Gereksinimler

- **.NET 10 SDK**
- **FreeCAD 1.1** — `freecadcmd` (headless) çalıştırılabilir olmalı
  - Windows'ta tipik yol: `C:\Program Files\FreeCAD 1.1\bin\freecadcmd.exe`
  - macOS'ta: `/Applications/FreeCAD.app/Contents/Resources/bin/freecadcmd`
- Python paketi ayrıca kurulmaz — FreeCAD kendi Python'unu ve `importDXF` modülünü içerir.

## Kurulum ve çalıştırma

`freecadcmd` yolunu `FREECAD_CMD` ortam değişkeniyle bildirin, sonra çalıştırın:

```bash
# Windows (PowerShell) — kalıcı User env değişkeni olarak ayarla:
setx FREECAD_CMD "C:\Program Files\FreeCAD 1.1\bin\freecadcmd.exe"
# ⚠️ setx sonrası YENİ bir terminal aç, aksi halde değişken görünmez.

dotnet run
```

Servis **http://localhost:5080** adresinde ayağa kalkar. Development ortamında Swagger UI şurada açılır:

> **http://localhost:5080/swagger**

### Doğrulama

Repoda test dosyaları vardır:

- `test.dxf` → toplam uzunluk **141.42 mm**
- `test_circle.dxf` → toplam uzunluk **188.5 mm**

```bash
curl -F "file=@test.dxf" http://localhost:5080/api/cad/analyze
```

---

## Mimari

```
İstemci ──multipart(file)──> CadApiController
                                  │  dosyayı temp'e yazar
                                  ▼
                          CadProcessingService
                                  │  freecadcmd analyze_dxf.py çalıştırır
                                  │  (DXF_FILE / OUTPUT_FILE env ile)
                                  ▼
                      FreeCAD (importDXF) ──> sonuç JSON
                                  │
                                  ▼
                         CadAnalysisResult (JSON yanıt)
```

- **`CadApiController`** — `.dxf` doğrulaması yapar, dosyayı geçici bir yola yazar, `CadProcessingService`'i çağırır ve `finally` bloğunda temp dosyayı temizler. Maks. istek boyutu 50 MB.
- **`CadProcessingService`** — `freecadcmd`'yi bir alt-süreç olarak başlatır. Script yolu (`analyze_dxf.py`) ve dosya yolları ortam değişkenleriyle (`DXF_FILE`, `OUTPUT_FILE`) geçirilir. Script sonucu bir JSON dosyasına yazar; servis onu okuyup deserialize eder. Stateless olduğu için singleton kayıtlıdır.
- **`analyze_dxf.py`** — FreeCAD içinde çalışır. DXF'i içe aktarır, tüm shape'lerin kenar uzunluklarını toplar, bounding box'tan en/boy çıkarır. **Pierce sayısı** = kapalı kontur (dış çevre + delikler) sayısı; kapalı kontur yoksa ama geometri varsa tek dalış sayılır.

### Neden Python script + FreeCAD alt-süreci?

FreeCAD'in DXF işleme yetenekleri kendi Python ortamında yaşar. Servis, FreeCAD'i her istek için headless bir süreç olarak tetikler; böylece .NET süreci FreeCAD'e process-içi bağlanmak zorunda kalmaz.

---

## API endpoint'i

### `POST /api/cad/analyze`

`multipart/form-data` ile `file` alanında bir `.dxf` gönderilir.

| Durum | HTTP | Koşul |
|-------|------|-------|
| Başarılı | `200` | Analiz tamamlandı |
| Analiz hatası | `422` | FreeCAD çalıştı ama analiz başarısız |
| Geçersiz istek | `400` | Dosya yok / `.dxf` değil |
| İptal | `499` | İstemci bağlantıyı kapattı |

**İstek:**

```bash
curl -F "file=@part.dxf" http://localhost:5080/api/cad/analyze
```

**Yanıt (`CadAnalysisResult`, snake_case):**

```json
{
  "success": true,
  "width": 100.0,
  "height": 100.0,
  "total_length_mm": 400.0,
  "pierce_count": 1,
  "error": null
}
```

Hata durumunda gövde aynı şekildedir; `success: false` ve `error` doludur. İstemciler (Umbraco `CadAnalysisClient`, frontend proxy) hem başarı hem hata yanıtını aynı şekle deserialize edebilir.

> **Sözleşme notu:** Alan adları snake_case'tir ve tüketicilerle (Umbraco `CadAnalysisResult`, frontend `lib/analysis.ts`) birebir eşleşir. Alan silme/yeniden adlandırma breaking'dir; alan ekleme güvenlidir.

---

## Yapılandırma (ortam değişkenleri)

| Değişken | Varsayılan | Açıklama |
|----------|-----------|----------|
| `FREECAD_CMD` | macOS FreeCAD yolu | `freecadcmd` çalıştırılabilirinin tam yolu |
| `CAD_ANALYZE_SCRIPT` | `analyze_dxf.py` (build çıktısında) | Analiz scriptinin yolu (isteğe bağlı override) |

`analyze_dxf.py`, `.csproj` içinde `CopyToOutputDirectory: PreserveNewest` ile işaretlidir; build sırasında çıktı dizinine kopyalanır ve `AppContext.BaseDirectory` içinden bulunur.

## Proje yapısı

```
Controllers/CadApiController.cs      HTTP giriş noktası, doğrulama, temp dosya yönetimi
Services/CadProcessingService.cs     FreeCAD alt-sürecini tetikler, sonucu okur
Services/CadAnalysisResult.cs        Yanıt DTO'su (snake_case)
analyze_dxf.py                       FreeCAD içinde çalışan analiz scripti
test.dxf, test_circle.dxf            Doğrulama için örnek dosyalar
```

## Notlar

- Servisler arası API key henüz yok (prod'a ertelendi).
- Şu an yalnız lazer kesim (`.dxf`) analizi yapılır. Alan/geometri metrikleri genişletildikçe yanıt DTO'suna güvenle yeni alan eklenebilir.

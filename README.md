# Dükkan Paneli

[![CI](https://github.com/ahmetarifcesur/dukkan-paneli/actions/workflows/ci.yml/badge.svg)](https://github.com/ahmetarifcesur/dukkan-paneli/actions/workflows/ci.yml)

Bakkal, küçük market ve şarküterilerin yazar kasanın yanında kullandığı **dükkan yönetim defteri**. Her dükkan
siteden kendi hesabını açar (14 gün ücretsiz deneme); bütün dükkanlar aynı sunucuda, birbirinin verisini görmeden çalışır.
- satış (sepet ve fiş),
- stok ve kapasite, stok hareketleri,
- gelir-gider, tedarikçiler, borç-alacak,
- takvim ve raporlar,
- **her değişikliğin geri alınabildiği işlem geçmişi**.

| Genel bakış | Satış ekranı |
|---|---|
| ![Genel bakış](docs/screenshots/genel-bakis.png) | ![Satış](docs/screenshots/satis.jpg) |
| **Raporlar** | **İşlem geçmişi (geri al / yeniden uygula)** |
| ![Raporlar](docs/screenshots/raporlar.png) | ![Geçmiş](docs/screenshots/gecmis.png) |

## Teknolojiler

- **Backend:** C#, ASP.NET Core 10 Minimal API, Entity Framework Core 10 (migrations), PostgreSQL 17 (Npgsql)
- **Frontend:** HTML, CSS ve kütüphanesiz JavaScript; telefona kurulabilen PWA
- **Test:** xUnit, 144 test (entegrasyon: `WebApplicationFactory` + her test için geçici PostgreSQL veritabanı; dükkanlar arası sızıntı testleri dahil)
- **CI:** GitHub Actions; her push'ta derleme (uyarılar hata sayılır) ve testler çalışır

## Çalıştırma

Gereken: [.NET 10 SDK](https://dotnet.microsoft.com/download) ve [PostgreSQL 17](https://www.postgresql.org/download/)
(Windows: `winget install PostgreSQL.PostgreSQL.17`).

1. PostgreSQL'de uygulama için bir kullanıcı ve veritabanı açın (`psql -U postgres`):

   ```sql
   CREATE ROLE dukkan LOGIN CREATEDB PASSWORD '<güçlü-bir-şifre>';
   CREATE DATABASE dukkan OWNER dukkan;
   ```

   `CREATEDB` yetkisi testler içindir: her test kendi geçici veritabanını açıp siler.

2. Bağlantıyı **kullanıcı sırlarına** yazın (repoya girmez):

   ```powershell
   cd dukkan-paneli/src/DukkanPaneli.Api
   dotnet user-secrets set "ConnectionStrings:Default" "Host=localhost;Database=dukkan;Username=dukkan;Password=<şifre>"
   ```

3. Çalıştırın:

   ```powershell
   dotnet run --project src/DukkanPaneli.Api --urls http://localhost:5080
   ```

Tarayıcıda `http://localhost:5080` adresini açın ve **"Dükkanını aç"** ile kayıt olun. Tablolar ilk açılışta
migration'larla oluşturulur. Geliştirmede e-postalar gönderilmez, `App_Data/mails/` klasörüne dosya olarak yazılır
("Şifremi unuttum" bağlantısını oradan açabilirsiniz).

Testler (veritabanı oluşturabilen bir kullanıcıyla):

```powershell
$env:DUKKAN_TEST_PG = "Host=localhost;Database=postgres;Username=dukkan;Password=<şifre>"
dotnet test
```

Kodu öğrenmek için: **[docs/OGRENME-REHBERI.md](docs/OGRENME-REHBERI.md)**. Rehberde okuma sırası, bir isteğin uçtan uca
yolculuğu, tasarım kararlarının nedenleri ve alıştırmalar var.

## Mimari

```
src/DukkanPaneli.Api/
  Program.cs                 başlangıç: servisler → ara katmanlar → uç noktalar
  Infrastructure/            kimlik doğrulama, güvenlik başlıkları/CSRF, DI kayıtları
  Common/                    OpResult, Actor, para/KDV hesabı, biçimlendirme
  Data/
    Entities/                veri modeli (her varlık ayrı dosyada)
    AppDb.cs                 EF Core bağlamı ve ilişkiler
    AppDb.Audit.cs           işlem geçmişi ve çakışma kontrollü geri alma
    AppDb.Shops.cs           çok dükkanlılık: her sorgu oturumdaki dükkana süzülür
    Migrations/              şema geçmişi
  Features/                  özelliğe göre klasörler
    Sales/                   SalesEndpoints (HTTP) → SaleService (iş kuralları) + modeller
    Catalog/  Finance/  Calendar/  Reports/  History/  Dashboard/  Auth/  Admin/  Platform/
  wwwroot/                   arayüz (js/core, views-ops, views-admin, forms, main) + PWA
tests/DukkanPaneli.Tests/
  Api/                       uç noktaları gerçek HTTP ile test eder
  Unit/                      saf fonksiyonlar ve servisler
  Support/                   TestApp, TestDatabase, ApiTestBase
```

**Katmanlar:**
- **Uç noktalar** incedir: isteği alır, servisi çağırır, sonucu HTTP yanıtına çevirir.
- **İş kuralları** servislerdedir. Servisler HTTP'yi bilmez ve doğrulama hatasını exception yerine `OpResult` ile döndürür.
- **API sözleşmesi** tipli `record` DTO'larla tanımlıdır. Kod adları İngilizcedir; JSON'daki Türkçe değerler (`"Gelir"`, `"Veresiye"` gibi) `JsonStringEnumMemberName` ile korunur.

## Özellikler

| Bölüm | Ne yapar |
|---|---|
| Genel Bakış | Bu ayki ve geçen ayki kazanç, bugünkü satış, borç-alacak, stok değeri, 6 aylık grafik; geciken ödeme, kritik stok ve bugünkü etkinlik uyarıları |
| Satış | Dokunmatik ürün kartları, sepet, indirim, KDV dahil toplam, nakit / kart / veresiye, yazdırılabilir fiş |
| Veresiye Defteri | Müşteri kartları (telefon, borç sınırı), yürüyen bakiye, tahsilat (kasaya gelir), hesap dökümü ve yazdırma, WhatsApp'la hatırlatma bağlantısı, sınır aşımı uyarısı, 30/60/90 gün ödemeyen bildirimi |
| Satışlar & Fişler | Gün, ay, yıl ya da tarih aralığına göre satış listesi, fiş tekrar yazdırma, satış iptali (stok geri gelir) |
| Gelir & Gider | Dönem seçimi, KDV'li gider girişi, CSV. Satıştan ve ödemeden otomatik oluşan kayıtlar kilitlidir |
| Ürünler & Stok | Kapasite doluluğu, kritik stok, stok girişi (peşin ya da tedarikçiye vadeli), fire / iade / sayım / düzeltme |
| Stok Hareketleri | Her stok değişikliğinin kaydı; ürün bazında geçmiş ve **istenen tarihteki stok** |
| Borç & Alacak | Vade takibi, kısmi ödeme ve tahsilat, ödeme iptali |
| Takvim | Etkinlikler, borç ve alacak vadeleri, aylık tekrar |
| Raporlar | Ciro, brüt kâr ve marj, ortalama sepet, en çok satan ürünler, ödeme türleri, kasiyer bazında satış, tahmini KDV, fire kaybı; **Excel** ve **Yazdır / PDF** |
| İşlem Geçmişi | Kim, ne zaman, neyi değiştirdi (önceki ve sonraki değerleriyle). **Geri al** ve **Yeniden uygula** |
| Çalışanlar | Kullanıcı ekleme, düzenleme, devre dışı bırakma; her kişinin bugünkü ve bu ayki satışı, son satışı ve son girişi |
| Ayarlar | Dükkan bilgileri ve **dükkan kodu**, şifre değiştirme, bildirimler, üyelik durumu, tüm veriyi Excel'e aktarma |
| Dükkanlar | Yalnız platform yöneticisi: bütün dükkanlar, deneme uzatma, aboneliği elle açma/kapatma |

### Dükkanlar, hesaplar ve üyelik

- **Kayıt:** dükkan adı, ad, e-posta ve şifreyle dükkan açılır; 14 gün ücretsiz deneme başlar. Dükkana addan bir
  **dükkan kodu** verilir ("Şarküteri Çiçek" → `sarkuteri-cicek`).
- **Giriş:** sahip e-posta + şifreyle; çalışan dükkan kodu + kullanıcı adı + şifreyle girer (çalışanların e-postası olmayabilir).
- **Şifremi unuttum:** sahibin e-postasına 1 saat geçerli, tek kullanımlık bağlantı gider. Çalışanın şifresini sahip sıfırlar.
- **Süre bitince:** veriler silinmez; panel **salt okunur** olur (değişiklik istekleri `402`), görüntüleme ve Excel açık kalır.
- **Yalıtım:** bütün dükkanlar aynı veritabanını paylaşır. Dükkana ait her tablo `ShopId` taşır; `AppDb` her sorguyu
  otomatik olarak oturumdaki dükkana süzer (EF Core global query filter) ve başka dükkanın kaydına yazmayı engeller.
  Dükkan belli değilse hiçbir kayıt görünmez. `TenantIsolationTests` bunu her uç nokta için kanıtlar (Id tahmini dahil).
- **Platform yöneticisi:** "Dükkanlar" ekranını görür. Yetki yalnızca sunucuda verilir: önce siteden kayıt olun, sonra
  `dotnet run --project src/DukkanPaneli.Api -- platform-admin <e-posta>`. (Kayıtta e-posta doğrulanmadığı için
  "şu e-postayla kaydolan yöneticidir" demek, adresi önce kaydettiren yabancıya yetki verirdi.)

### Roller

- **Sahip:** her şeyi görür ve yapar.
- **Çalışan:** satış, stok girişi ve düzeltme, takvim, fişler, müşteri ekleme.
  - Çalışan başına yetkiler (Çalışanlar sayfasında kutucuklar): veresiye yazabilir, tahsilat alabilir,
    müşterilerin borcunu ve dökümünü görebilir, sınırı aşan müşteriye veresiye verebilir. Yeni çalışanda ilk ikisi açık.
  - Göremez: gelir-gider, borçlar, raporlar, maliyetler, geçmiş, kullanıcı yönetimi.
  - Yapamaz: geçmiş tarihe satış girmek, satış iptal etmek.
  - Bu kurallar **sunucuda** uygulanır; arayüzde gizlemek tek başına yeterli sayılmaz.

### Geçmiş ve geri alma

Her değişiklik `AppDb.SaveAuditedAsync` üzerinden kaydedilir. EF Core'un değişiklik izleyicisinden alınan
etkilenen satırların **önceki ve sonraki** hâli, aynı veritabanı işleminde (transaction) `AuditLogs` tablosuna JSON olarak yazılır.

**Geri al** (`AppDb.UndoAsync`) üç şey yapar:
- eklenen satırları siler,
- silinenleri geri ekler,
- değişenleri eski değerine döndürür.

Etkilenen bir satır sonradan başka bir işlemle değiştiyse veri bozulmasın diye geri almayı **reddeder** ve önce
geri alınması gereken işlemleri listeler. Geri alma da geçmişe yazılır ve **yeniden uygulanabilir**.

### Tutarlılık kuralları

- Stok sadece hareketlerle değişir: stok = hareketlerin toplamı.
- Satışa, ödemeye ya da stok girişine bağlı gelir-gider kayıtları elle silinemez veya düzenlenemez.
- Ürün ve tedarikçi silme aslında arşivlemedir; eski satışlar ve hareketler bozulmaz.
- Nakit esası: veresiye satış ve vadeli alım, tahsil edildiğinde ya da ödendiğinde gelir veya gider olur.

### Güvenlik

- Şifreler ASP.NET Core Identity `PasswordHasher` (PBKDF2) ile saklanır.
- Oturum çerezi `HttpOnly` ve `SameSite=Strict`. Şifre ya da rol değişince veya hesap kapatılınca açık oturumlar hemen düşer.
- Değişiklik isteklerinde özel başlık zorunludur (CSRF koruması).
- Giriş, kayıt, şifre sıfırlama ve şifre değiştirme denemeleri sınırlıdır: IP başına dakikada 10.
- Giriş yanıtı ve süresi, e-postanın ya da kullanıcı adının var olup olmadığını belli etmez; "şifremi unuttum" da her e-postaya aynı yanıtı verir.
- Şifre sıfırlama belirtecinin yalnızca SHA-256 özeti saklanır; bağlantı tek kullanımlıktır ve 1 saatte geçersiz olur.
- Fiyatı sadece sahip değiştirebilir; çalışanın API'ye gönderdiği fiyat yok sayılır.
- CSV dışa aktarımında formül gibi başlayan metinler etkisizleştirilir (CSV enjeksiyonu).
- Güvenlik başlıkları gönderilir (CSP, Permissions-Policy, HSTS vb.).

### Yayına alırken

- **HTTPS zorunlu:** uygulamayı Caddy, nginx ya da Cloudflare Tunnel gibi bir ters vekilin (reverse proxy) arkasında çalıştırın.
  Vekil aynı makinedeyse gerçek IP ve HTTPS bilgisi (`X-Forwarded-*`) otomatik kullanılır.
- Ortam değişkenleri:

  | Ayar | Ne için |
  |---|---|
  | `ConnectionStrings__Default` | PostgreSQL bağlantısı (zorunlu) |
  | `App__PublicUrl` | Sitenin adresi, ör. `https://dukkan.example` (yayında zorunlu; yoksa uygulama açılmaz). E-postadaki bağlantılar buna göre kurulur |
  | `Email__Smtp__Host`, `__Port`, `__User`, `__Password`, `Email__From` | E-posta gönderimi. Host boşsa e-postalar `App_Data/mails/` klasörüne yazılır |

- `App_Data/keys/` (oturum anahtarları) kalıcı bir diskte olmalı.
- Veritabanı yedeğini kurun: **[docs/YEDEKLEME.md](docs/YEDEKLEME.md)**.

## Yedekleme ve bakım komutları

Veritabanı yedeği sunucu düzeyindedir (`pg_dump`): **[docs/YEDEKLEME.md](docs/YEDEKLEME.md)**. Dükkan sahibi kendi
verisini Ayarlar'dan Excel'e aktarabilir.

Sunucuda çalıştırılan komutlar (web'den çağrılamaz):

```powershell
dotnet run --project src/DukkanPaneli.Api -- help
```

| Komut | Ne yapar |
|---|---|
| `reset-password <e-posta>` | Dükkan sahibine geçici şifre üretir; açık oturumlarını kapatır |
| `reset-password <dükkan-kodu> <kullanıcı-adı>` | Çalışana geçici şifre üretir |
| `platform-admin <e-posta> [--remove]` | Kayıtlı kullanıcıyı platform yöneticisi yapar (ya da çıkarır) |

## Uzaktan erişim

- **Aynı ağda:** `--urls http://0.0.0.0:5080` ile çalıştırın, telefondan `http://<bilgisayarın-ip-adresi>:5080` adresini açın.
- **İnternetten:** uygulamayı bir sunucuya yükleyin (VPS + Caddy ya da Cloudflare Tunnel). **Mutlaka HTTPS** kullanın.

Telefonda tarayıcı menüsündeki **"Ana ekrana ekle"** ile uygulama gibi kurulur.

## Bilinen sınırlar / sonraki adımlar

- Aynı anda iki kasiyer aynı son ürünü satarsa ikisi de geçebilir. Ürüne eşzamanlılık belirteci (concurrency token) eklenmeli.
- Arayüz için otomatik test yok.
- Bildirimler panel açıkken ya da arka planda çalışırken gelir. Uygulama tamamen kapalıyken bildirim için Web Push (VAPID) gerekir.
- Fiş bir **bilgi fişidir**; e-Arşiv fatura ya da ÖKC entegrasyonu yok. KDV rakamları tahminidir.
- Geçici şifreyle girişten sonra şifre değiştirmek zorunlu tutulmuyor; kullanıcıya hatırlatılıyor.
- Ödeme alma yok: abonelik şimdilik platform yöneticisi tarafından elle açılır (iyzico entegrasyonu sonraki adım).
- Bir hesap tek dükkana bağlı; şube (birden fazla dükkan) desteği yok.
- E-posta adresi doğrulanmıyor (kayıtta onay bağlantısı yok).

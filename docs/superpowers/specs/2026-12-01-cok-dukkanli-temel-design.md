# Çok dükkanlı temel — tasarım

Tarih: 2026-12-01 · Durum: onay bekliyor · SaaS dönüşümünün 1. parçası (6 parçadan)

## Neden

Dükkan Paneli tek dükkanlık, kendi bilgisayarında çalışan bir uygulamaydı. Hedef artık bakkal, küçük market ve
şarküterilere aylık abonelikle satılan bir web sitesi: yazar kasanın (ÖKC) yanında çalışan "dükkan yönetim defteri"
(veresiye, toptancı borcu, stok/son kullanma, kasa, sahibin telefondan takibi). Yasal fiş / e-Arşiv yok.

Bunun için önce aynı sunucuda birçok dükkanın birbirinin verisini görmeden çalışabilmesi gerekiyor. Bu parça
sadece o temeli kurar; veresiye defteri, barkod, yeni tasarım, ödeme ve yayına alma sonraki parçalardır.

## Hedefler

- Herkes siteden kendi dükkanını açabilir (14 gün deneme), sahibi e-postayla, çalışanları dükkan kodu + kullanıcı
  adıyla girer.
- Bir dükkanın verisi başka bir dükkana hiçbir uç noktadan görünmez ve değiştirilemez (Id tahmin edilse bile).
  Bunu testler kanıtlar.
- Bugünkü bütün özellikler (satış, stok, borç/alacak, kasa, takvim, işlem geçmişi ve geri alma, çalışanlar,
  raporlar, Excel) dükkan bazında aynen çalışır.
- Deneme/abonelik bitince veri silinmez; panel salt okunur olur, dışa aktarma açık kalır.
- Platform sahibi (Ahmet) bütün dükkanları görüp deneme süresini uzatabilir, aboneliği elle açıp kapatabilir.

## Hedef dışı (bu parçada yok)

- Ödeme alma (iyzico) → 5. parça. Abonelik şimdilik platform ekranından elle açılır.
- Yeni arayüz tasarımı, tanıtım/fiyat sayfası, KVKK metinleri → 4. parça. Bu parçada yeni ekranlar (kayıt, giriş,
  şifremi unuttum, platform) mevcut görünümle, sade yapılır.
- Şubeler (bir hesapla birden fazla dükkan). Bir hesap = bir dükkan.
- Eski SQLite verisini taşımak (sadece deneme verisi var).
- Yayına alma, HTTPS, alan adı → 6. parça.

## Anti-hedefler (çalışsa bile başarısızlık sayılır)

- Bir sorguya "ShopId'yi unutmak" yüzünden başka dükkanın verisinin görünebilmesi. Süzme her sorguda elle değil,
  otomatik olmalı; unutulursa varsayılan sonuç "hiçbir şey görünmez" olmalı.
- E-posta adresinin kayıtlı olup olmadığının giriş ya da "şifremi unuttum" ekranından anlaşılabilmesi.
- Süresi biten dükkanın verisinin silinmesi ya da dışa aktarılamaması.

## Yaklaşımlar

1. **Paylaşımlı veritabanı + ShopId + EF global query filter (SEÇİLDİ).** Tek PostgreSQL veritabanı, iş
   tablolarına `ShopId`. Süzme `AppDb`'de tek yerde. Yüzlerce dükkana kadar tek sunucu, tek yedek, tek migration.
   Risk: süzme hatası sızıntıya yol açar → sızıntı testleri ve "dükkan yoksa hiçbir şey görünmez" varsayılanı.
2. *Her dükkana ayrı SQLite dosyası.* Yalıtım güçlü ama yüzlerce dosyaya migration, yedek ve platform raporu
   zahmetli; tek sunucuya bağlı kalır. Reddedildi.
3. *Baştan yeniden yazım.* Çalışan, testli kodu çöpe atar. Reddedildi.

Veritabanı PostgreSQL 17 (yerelde winget ile kuruldu; CI'da GitHub Actions `services: postgres`).

## Tasarım

### Veri modeli

- **Yeni `Shop`**: `Id`, `Name`, `Code` (benzersiz kısa ad, ör. `merkez-sarkuteri`; çalışan girişinde kullanılır),
  `CreatedAt`, `TrialEndsAt`, `SubscriptionEndsAt?`. Dükkanın açık olup olmadığı hesaplanır:
  `şimdi < TrialEndsAt` ya da `şimdi < SubscriptionEndsAt`. Ayrı bir "durum" sütunu tutulmaz (iki kaynak
  birbirini tutmaz hâle gelmesin). *Claude'un kararı.*
- **`IShopOwned` arayüzü (`int ShopId`)**: User, Supplier, Product, Sale, SaleLine, StockMovement, CashEntry, Debt,
  DebtPayment, CalendarEvent, AuditLog, Setting. Hepsinde `ShopId` → Shop yabancı anahtarı ve dizin.
- **User**: `Email?` eklenir (küçük harfe çevrilmiş; veritabanında global benzersiz, boş olabilir — çalışanların
  e-postası yok). `UserName` benzersizliği `(ShopId, UserName)` olur. Sahibin kullanıcı adı kayıtta `sahip`
  verilir, böylece sahip de dükkan kodu + kullanıcı adıyla girebilir. *Claude'un kararı.*
- **Setting**: anahtar `(ShopId, Key)`. Dükkan adı artık `Shop.Name`'de durur (`shopName` ayarı kalkar);
  `defaultVatRate` Setting'te kalır.
- **Fiş numarası dükkan başına**: bugün fiş no = `Sale.Id` (`F-000042`). Paylaşımlı veritabanında yeni bir dükkanın
  ilk fişi `F-004213` olurdu ve rakiplerin hacmini ele verirdi. `Sale.Number` eklenir, dükkan içinde 1'den artar,
  `(ShopId, Number)` benzersiz; aynı anda iki satış aynı numarayı alırsa benzersizlik hatasında bir kez yeniden
  denenir. *Claude'un kararı.*
- **Yeni `PasswordResetToken`** (dükkana bağlı değil): `UserId`, `TokenHash` (SHA-256), `ExpiresAt`, `UsedAt?`.
- Para alanları PostgreSQL `numeric(18,4)`; `ScaledDecimalConverter` kalkar. `UtcDateTimeConverter` kalır
  (Npgsql `timestamptz` için UTC ister). Enum'lar metin olarak kalır.
- Migration'lar sıfırlanır: eski SQLite migration'ları ve `MigrationTests` (SQLite'a özel veri taşıma testi)
  silinir, tek yeni `InitialCreate` üretilir.

### Dükkana süzme

- Scoped `ShopContext` servisi: isteğin oturum çerezindeki `shop` claim'inden `ShopId`'yi okur (yoksa `null`).
- `AppDb` her `IShopOwned` türe `ShopId == _shopContext.ShopId` query filter'ı uygular. `ShopId` `null` ise
  filtre hiçbir satırı geçirmez → unutulan durumda varsayılan "boş".
- `SaveChanges` (ve dolayısıyla `SaveAuditedAsync`) öncesinde: eklenen `IShopOwned` kayıtlara `ShopId` otomatik
  atanır; dükkan bağlamı yoksa ya da var olan bir kaydın `ShopId`'si değiştirilmeye/başka dükkana yazılmaya
  çalışılıyorsa istisna fırlatılır.
- Filtreyi bilerek aşan yerler sadece şunlar ve `IgnoreQueryFilters()` ile açıkça yazılır: giriş (e-posta /
  dükkan kodu ile kullanıcı bulma), kayıt (e-posta ve kod benzersizliği), şifre sıfırlama, platform yöneticisi
  ekranı, oturum doğrulama.
- `ExecuteDelete/ExecuteUpdate` (ör. "tüm veriyi temizle") filtreye uyar; testle doğrulanır.
- Geri alma: `AuditLog` da dükkana ait olduğu için başka dükkanın geçmiş kaydı bulunamaz; geri yüklenen
  (silinmişken geri eklenen) kayıtlar da `SaveChanges` kontrolünden geçer.

### Kimlik ve hesaplar

- **Kayıt** (`POST /api/auth/register`): dükkan adı, ad, e-posta, şifre (+ "örnek verilerle başla" seçeneği).
  Dükkan kodu addan üretilir (Türkçe harfler sadeleştirilir, `-2`, `-3` ile benzersiz yapılır), 14 gün deneme
  başlar, oturum açılır. Giriş denemesi sınırına tabi. Tek seferlik kurulum ekranı, `SetupGuard`, `Setup__Token`
  kalkar.
- **Giriş** (`POST /api/auth/login`): ya `email + password` (sahip) ya `shopCode + userName + password` (çalışan).
  Hata mesajı hangisinin yanlış olduğunu söylemez; kullanıcı yokken de sahte özet doğrulanır (mevcut zamanlama
  koruması korunur).
- **Oturum çerezi**: mevcut claim'lere `shop` (ShopId) eklenir. `ValidateSessionAsync` kullanıcının hâlâ o
  dükkanda, etkin ve damgasının aynı olduğunu kontrol eder.
- **Şifremi unuttum**: `POST /api/auth/forgot-password {email}` her zaman aynı yanıtı verir; kullanıcı varsa
  1 saat geçerli, tek kullanımlık bağlantı (`/#sifre-sifirla?token=...`) e-postalanır. `POST
  /api/auth/reset-password {token, password}` şifreyi değiştirir, damgayı yeniler (açık oturumlar kapanır).
  Çalışanların şifresini sahip Çalışanlar sayfasından sıfırlar (bugünkü gibi).
- **E-posta**: `IEmailSender` arayüzü. Geliştirmede `FileEmailSender` iletiyi `App_Data/mails/` altına dosya
  olarak yazar ve loglar; `Email:Smtp:Host` ayarlıysa `SmtpEmailSender` (.NET'in yerleşik `SmtpClient`'ı, ek paket
  yok) gönderir. *Claude'un kararı.*
- **Sunucu komutu** `reset-password <e-posta>` ya da `reset-password <dükkan-kodu> <kullanıcı-adı>` kalır;
  `backup`, `list-backups`, `restore-backup` kalkar.

### Abonelik ve salt okunur mod

- Dükkan kapalıysa (deneme ve abonelik bitti) `/api` altındaki GET dışı istekler **402 Payment Required** ve
  "Deneme süreniz bitti. Verileriniz duruyor; görüntüleyebilir ve Excel'e aktarabilirsiniz. Devam etmek için
  aboneliği başlatın." mesajı döner. Muaf: giriş/çıkış, kayıt, şifre işlemleri, platform uç noktaları.
  Tek bir ara katmanda yapılır, servislere dağılmaz.
- `/api/auth/status` ve `/api/bootstrap` dükkanın durumunu (`trialEndsAt`, `subscriptionEndsAt`, `readOnly`)
  döndürür; arayüz üstte bir şerit gösterir ("Deneme sürenizin bitmesine 5 gün var" / "Salt okunur").

### Platform yöneticisi

- ~~`Platform:AdminEmails` listesindeki e-postayla giren kullanıcı platform yöneticisidir.~~ İncelemede değişti:
  kayıtta e-posta doğrulanmadığı için listedeki adresi önce kaydettiren yabancı yönetici olabilirdi. Yetki
  `User.IsPlatformAdmin` bayrağıdır ve yalnızca sunucu komutuyla verilir (`platform-admin <e-posta>`).
  Yöneticinin kendi dükkanı da olur (kayıtla açılır).
- `GET /api/platform/shops`: ad, kod, sahibin e-postası, açılış, deneme ve abonelik bitişi, kullanıcı sayısı,
  son işlem tarihi. `POST /api/platform/shops/{id}/extend-trial {days}`, `POST /api/platform/shops/{id}/subscription
  {until | null}`. Bu işlemler platform düzeyinde loglanır (dükkanın işlem geçmişine yazılmaz).
- Arayüzde yalnızca platform yöneticisine görünen "Dükkanlar" sayfası.

### Yedekleme

- Uygulama içi SQLite yedeği (`Backups.cs`, `AdminService.BackupAsync`, `AutoBackupService`, Ayarlar'daki yedek
  bölümü, `/api/admin/backup(s)`) kalkar. Yedek sunucu düzeyindedir: `docs/YEDEKLEME.md`'de `pg_dump` ile günlük
  yedek ve geri yükleme anlatılır (Windows görev zamanlayıcı / Linux cron örneği).
- Dükkan sahibi kendi verisini Ayarlar'dan "Tüm veriyi Excel'e aktar" ile indirir (mevcut `ExcelExporter`).

### Yapılandırma ve sırlar

- `ConnectionStrings:Default` zorunlu; yoksa uygulama açılışta anlaşılır bir hata verir. Yerelde `dotnet
  user-secrets` ile tutulur, repoya girmez. Uygulama süper kullanıcıyla değil, kendi `dukkan` rolüyle bağlanır
  (veritabanı oluşturma yetkili; testler için gerekli). *Claude'un kararı.*
- Testler: her test sınıfı örneği kendi geçici veritabanını açar (`dukkan_test_<guid>`), bitince siler. Bağlantı
  `DUKKAN_TEST_PG` ortam değişkeninden okunur. CI'da `services: postgres:17` ile.

### Arayüz (mevcut görünümle, sade)

- Giriş ekranı: "Dükkan sahibi" (e-posta + şifre) / "Çalışan" (dükkan kodu + kullanıcı adı + şifre) sekmeleri,
  "Şifremi unuttum" ve "Dükkanını aç (14 gün ücretsiz)" bağlantıları.
- Kayıt ekranı, şifre sıfırlama ekranı, deneme/salt okunur şeridi, Ayarlar'da dükkan kodu ("çalışanlarınız bu
  kodla girer"), platform yöneticisine "Dükkanlar" sayfası.

### Testler

- Mevcut 73 testin dükkan bazında çalışmaya uyarlanması (SQLite'a özel yedek ve migration testleri kalkar).
- **Sızıntı testleri**: iki dükkan kurulur; A, B'nin ürün, tedarikçi, satış, borç, ödeme, kasa kaydı, etkinlik,
  kullanıcı ve geçmiş kaydını Id'siyle okuyamaz, güncelleyemez, silemez, iptal edemez, geri alamaz; listelerde,
  raporlarda, Excel'de ve panoda B'nin verisi görünmez; "tüm veriyi temizle" B'ye dokunmaz.
- Kayıt, iki giriş türü, şifremi unuttum (e-posta dosyasından token okunarak), salt okunur mod (402, GET ve Excel
  açık), platform uç noktalarına yetkisiz erişimin reddi.

## Kurucuya bırakılanlar

- Dosya ve sınıf adları, migration ayrıntıları, ara katmanın tam yeri, şerit metinleri.
- Commit'ler mantıklı parçalara bölünür; commit ve push kullanıcıya sorulur.
- README ve `docs/OGRENME-REHBERI.md`'nin yeni yapıya göre güncellenmesi.

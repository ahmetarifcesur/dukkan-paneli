# Öğrenme Rehberi

Bu rehber projeyi **baştan sona anlamak** için hazırlandı. Amaç, mülakatta herhangi bir dosyayı açıp
"bu ne yapıyor, neden böyle?" sorusuna kendi cümlelerinizle cevap verebilmek.

Önerilen yol: her bölümü okuyun, ilgili dosyayı açın, sonra sondaki **alıştırmaları kendiniz** yapın.
Alıştırmalar aynı zamanda depoya *sizin yazdığınız* commit'ler ekler.

---

## 1. Büyük resim

```
Tarayıcı (wwwroot/js)  ──HTTP/JSON──►  Uç nokta (Features/*/…Endpoints.cs)
                                            │  isteği alır, servisi çağırır
                                            ▼
                                       Servis (Features/*/…Service.cs)
                                            │  iş kurallarını uygular
                                            ▼
                                       AppDb (EF Core) ──► PostgreSQL (bütün dükkanlar tek veritabanında)
                                            │
                                            ├─ her sorgu oturumdaki dükkana süzülür (AppDb.Shops.cs)
                                            └─ SaveAuditedAsync: değişikliği + geçmiş kaydını tek işlemde yazar
```

Üç katman var ve her birinin tek bir işi var:

| Katman | Bilir | Bilmez |
|---|---|---|
| **Uç nokta** (Endpoints) | HTTP: URL, yetki, durum kodu | İş kuralları |
| **Servis** (Service) | İş kuralları: "stok eksiye düşemez" | HTTP, çerez, JSON |
| **AppDb** | Tablolar, ilişkiler, geçmiş kaydı | Hangi kuralın neden var olduğu |

Bu ayrım sayesinde servisleri HTTP olmadan test edebiliyoruz (bkz. `tests/.../Unit/SaleServiceTests.cs`).

## 2. Okuma sırası

1. **`Program.cs`**: 50 satır civarı. Uygulama nasıl ayağa kalkıyor?
2. **`Infrastructure/ServiceRegistration.cs`**: Servisler DI'a nasıl kaydediliyor, uç noktalar nasıl bağlanıyor?
3. **`Data/Entities/*.cs`**: Veri modeli. Önce `Product`, `Sale`, `StockMovement`, `CashEntry`, `Debt`.
4. **`Data/AppDb.cs`**: Tablolar ve ilişkiler. Neden hiçbir ilişkide zincirleme silme (cascade) yok?
5. **`Features/Sales/SaleService.cs` → `CreateAsync`**: Projenin kalbi. Aşağıdaki 3. bölümde adım adım anlatılıyor.
6. **`Data/AppDb.Shops.cs`**: Çok dükkanlılık. Neden hiçbir serviste "WHERE ShopId = …" yazmıyoruz?
7. **`Data/AppDb.Audit.cs`**: Geçmiş ve geri alma. En zor dosya, en sona bırakın.
8. **`Infrastructure/AuthSetup.cs` + `SecurityMiddleware.cs` + `ReadOnlyGuard.cs`**: Giriş, roller, güvenlik, süresi biten dükkan.
9. **`tests/`**: Testleri okumak, kodun *ne yapması gerektiğini* anlamanın en hızlı yolu. Önce `TenantIsolationTests`.

## 3. Bir isteğin yolculuğu: "Satışı tamamla" düğmesi

1. **Tarayıcı**: `wwwroot/js/views-ops.js` → `completeSale()` fonksiyonu
   `POST /api/sales` isteği gönderir. Gövdesi şöyle:
   `{ paymentType: "Nakit", lines: [{ productId: 3, quantity: 2 }] }`
   `core.js` → `api()` her isteğe `X-Requested-With: dukkan` başlığını ekler (CSRF koruması).
2. **Ara katmanlar** (`Program.cs` sırasıyla):
   - `UseDukkanSecurity`: başlık kontrolü.
   - `UseAuthentication`: çerezden kullanıcıyı okur.
   - `AuthSetup.ValidateSessionAsync`: hesap kapatıldıysa ya da çerezdeki dükkan kullanıcının dükkanı değilse oturumu düşürür.
   - `UseShopReadOnlyGuard`: deneme/abonelik bittiyse değişiklik isteğini 402 ile durdurur.
3. **Uç nokta**: `SalesEndpoints.cs` → `MapPost("/")`.
   - ASP.NET Core JSON'u `SaleRequest` kaydına çevirir. `"Nakit"` değeri, `Enums.cs`'teki `[JsonStringEnumMemberName]` sayesinde `PaymentType.Cash` olur.
   - `SaleService` nesnesini DI verir.
   - `Actor.From(ctx.User)` çerezdeki bilgilerden kimin satış yaptığını çıkarır.
4. **Servis**: `SaleService.CreateAsync` sırayla şunları yapar:
   - Doğrulama: sepet boş mu, çalışan geçmiş tarih girmiş mi, stok yetiyor mu?
   - `Sale` ve `SaleLine` nesneleri oluşturur. Toplamı, indirimi ve KDV'yi hesaplar.
   - Her kalem için `Product.Stock` değerini düşürür ve bir `StockMovement` ekler.
   - Peşin satışta `CashEntry` (gelir), veresiye satışta `Debt` (alacak) ekler.
   - Hepsini **tek** `SaveAuditedAsync` çağrısıyla kaydeder.
5. **AppDb.SaveAuditedAsync**:
   - Bir transaction açar.
   - EF Core'un ChangeTracker'ından eklenen beş-on satırın görüntüsünü alır.
   - Kaydeder ve bu görüntüleri JSON olarak `AuditLogs` tablosuna yazar.
   - Bir hata olursa **hiçbiri** kaydedilmez.
6. **Yanıt**: `OpResult.Ok(log, …)` → `HttpResults.ToHttp()` → `{ auditId, undoable, summary, data }`.
   Tarayıcı bu `auditId` ile bildirimdeki **Geri al** düğmesini çalıştırır.

## 4. Kavramlar ve "neden böyle?"

**Stok neden doğrudan düzenlenemiyor?**
Stok değiştiğinde nedeni (satış, fire, sayım…) kaybolursa "stok neden 3 eksik?" sorusunun cevabı olmaz.
Her değişiklik bir `StockMovement` olduğu için **stok = hareketlerin toplamı** kuralı her zaman geçerli. Bu kural
`ReportAndDemoTests.Ornek_veride_stoklar_hareketlerle_tutarli` testiyle kontrol ediliyor. Bonus olarak geçmişteki
herhangi bir tarihteki stok hesaplanabiliyor (`StockService.ProductMovementsAsync`).

**Para için neden `decimal`?**
`double` ikili tabanda çalışır: `0.1 + 0.2 = 0.30000000000000004`. Para hesaplarında kuruş kayması kabul edilemez.

**Bir dükkan başka dükkanın verisini nasıl göremiyor?** (`Data/AppDb.Shops.cs`, `Common/ShopContext.cs`)
Bütün dükkanlar aynı tabloları paylaşır; dükkana ait her satırda `ShopId` var. Her sorguya elle
`.Where(x => x.ShopId == …)` yazmak, bir gün bir yerde unutulur ve o gün başka dükkanın verisi görünür. Bu yüzden:
- `ShopContext` isteğin dükkanını oturum çerezindeki `shop` claim'inden okur.
- `AppDb` her `IShopOwned` türe **global query filter** ekler: `db.Products.ToListAsync()` kendiliğinden süzülür.
  Dükkan belli değilse filtre `-1` ile karşılaştırır, yani hiçbir satır gelmez: hata "boş liste" olur, "sızıntı" değil.
- `SaveChanges` öncesinde eklenen kayıtlara `ShopId` atanır; başka dükkanın kaydını değiştirme girişimi istisna fırlatır.
- Filtreyi bilerek aşan az sayıda yer (giriş, kayıt, platform ekranı) `IgnoreQueryFilters()` yazar; aramak kolaydır.
- `TenantIsolationTests` iki dükkan kurar ve A'nın B'nin kayıtlarına Id tahminiyle bile dokunamadığını kanıtlar.

**Veresiye defteri nasıl tutuluyor?** (`Features/Customers`, `Data/Entities/Customer.cs`)
Müşterinin bakiyesi bir sütun değil, `CustomerEntry` hareketlerinin toplamıdır: alışveriş (+), ödeme (−), satış iptali (−),
düzeltme ve devir. Stoktaki "stok = hareketlerin toplamı" kuralının aynısı. Satış iptal edilince hareket silinmez,
ters kayıt düşülür; döküm geçmişi bozulmaz. Tahsilat aynı işlemde kasaya "Tahsilat" geliri yazar ve o kasa kaydı
elle silinemez (bağlı kayıt). Hesap dökümü bu hareketlerin tarih sırasıyla yürüyen toplamıdır.

**Çalışan yetkileri neden bayrak (flags) enum?** (`Data/Entities/StaffPermissions.cs`, `Actor.Can`)
Dört evet/hayır yetkisi tek bir sayıda bit olarak tutulur (`CreditSale = 1, CollectPayment = 2, …`); oturum
çerezine de tek sayı olarak yazılır. `actor.Can(StaffPermissions.CollectPayment)` sahip için hep doğrudur. Yetki
değişince `SecurityStamp` yenilenir, yani eski yetkiyle açılmış oturum hemen düşer. Kontroller serviste: arayüz
düğmeyi gizlese de API doğrudan çağrılırsa 403 döner.

**Fiş numarası neden `Sale.Id` değil?**
Id bütün dükkanlarda ortak sayaçtır; yeni açılan dükkanın ilk fişi `F-004213` olurdu ve diğer dükkanların ne kadar
satış yaptığını ele verirdi. `Sale.Number` dükkan içinde 1'den başlar; `(ShopId, Number)` benzersizdir.
Numara `MAX(Number)+1` ile değil, `Shop.LastSaleNumber` sayacını tek bir `UPDATE … RETURNING` ile artırarak alınır:
geri alınan satışın numarası yeni satışa verilmez ve aynı anda iki kasa aynı numarayı alamaz.

**Para veritabanında nasıl saklanıyor?**
PostgreSQL `numeric(18,4)`: 4 ondalık basamakla tam sayısal tür. `SUM` ve `ORDER BY` doğru çalışır.

**Neden exception yerine `OpResult`?**
"Yetersiz stok" bir hata değil, beklenen bir durum. Exception, gerçekten beklenmeyen durumlar (veritabanı
kapandı gibi) içindir. `OpResult` ile her metodun nasıl başarısız olabileceği koddan okunur.

**Neden DTO? Entity'yi doğrudan döndürsek olmaz mı?**
- `User` nesnesinde `PasswordHash` var; dışarı sızmamalı.
- Çalışan `Cost` (alış fiyatı) alanını görmemeli.
- API'nin şekli veritabanı şemasından bağımsız olmalı: bir sütun eklemek arayüzü bozmamalı.

**Nakit esası nedir?**
Gelir, para kasaya girdiğinde yazılır. Veresiye satış anında gelir değil **alacak** oluşur; gelir, tahsilat
yapıldığında yazılır. Küçük esnaf "kasada ne var" diye düşündüğü için bu yöntem seçildi.

**Bağlı kayıt nedir?** (`CashService.LockReason`)
Satıştan otomatik oluşan gelir kaydı elle silinirse satış duruyor ama parası kayboluyor; veri tutarsız
hâle geliyor. Bu yüzden bu kayıtlar kilitli. Değiştirmenin yolu ana işlemi (satışı) iptal etmek ya da geri almak.

**Geri alma nasıl çalışıyor?** (`AppDb.Audit.cs`)
1. Kaydetmeden önce ve sonra her satırın tüm alanlarının JSON görüntüsü alınır.
2. Geri almak için:
   - eklenen satırlar silinir,
   - silinenler geri eklenir,
   - değişenlere eski değerleri yazılır.
3. **Çakışma kontrolü**: Satır o işlemden sonra başka bir işlemle değiştiyse (ör. aynı ürüne ikinci satış),
   körü körüne geri almak ikinci satışın stok düşüşünü de silerdi. Bu durumda geri alma reddedilir ve
   önce hangi işlemin geri alınması gerektiği söylenir.

**Oturum anında nasıl düşüyor?** (`User.SecurityStamp`)
Çerezde bir "damga" var. Şifre, rol ya da aktiflik değişince veritabanındaki damga yenilenir. Her istekte
ikisi karşılaştırılır; tutmazsa oturum kapanır.

**CSRF nedir, nasıl korunuyoruz?**
Kötü niyetli bir site, sizin tarayıcınızdan bizim API'ye form gönderebilir; tarayıcı çerezi otomatik ekler.
Ama başka bir site özel bir HTTP başlığı (`X-Requested-With`) ekleyemez. Bu yüzden bu başlığı zorunlu tutuyoruz.
Ek olarak çerez `SameSite=Strict`.

**Kural neden sunucuda?** (`SaleService.CreateAsync`, `SecurityTests`)
Arayüz çalışana fiyat alanını göstermiyor, ama bu güvenlik değildir: herkes tarayıcının geliştirici
araçlarından API'ye istediği isteği gönderebilir. Bu yüzden "fiyatı sadece sahip değiştirir" kuralı sunucuda.
Genel ilke: **istemciye asla güvenme**; arayüzdeki kontroller sadece kullanım kolaylığı içindir.

**"Şifremi unuttum" nasıl güvenli?** (`Features/Auth/PasswordResetService.cs`)
- Kayıtlı olsun olmasın her e-postaya aynı yanıt: bu ekrandan hangi e-postaların kayıtlı olduğu öğrenilemez.
- Belirteç 32 rastgele bayt; veritabanında yalnızca SHA-256 özeti durur. Veritabanı sızsa bile bağlantılar kullanılamaz.
- 1 saat geçerli, tek kullanımlık; yeni istek eskisini geçersiz kılar; şifre değişince açık oturumlar kapanır.
- E-posta `IEmailSender` arayüzünün arkasında: geliştirmede dosyaya, yayında SMTP ile. Testler bellekteki bir
  sahte göndericiyle bağlantıyı okur (`CapturingEmailSender`).

**Süresi biten dükkan** (`Infrastructure/ReadOnlyGuard.cs`)
Kural servislere dağılmasın diye tek ara katmanda: oturum açık, istek GET değil ve dükkan kapalıysa `402`.
Veri silinmez; okumak ve Excel'e aktarmak açık kalır.

**Bakım komutları** (`Infrastructure/Commands.cs`)
Şifre sıfırlama web'den de yapılabilir (e-postayla), ama sunucuya erişimi olan kişi `dotnet run -- reset-password …`
ile de yapabilir. `Program.cs`, ilk argüman bir komutsa web sunucusunu hiç başlatmadan komutu çalıştırıp çıkar.
Veritabanı yedeği uygulamanın değil sunucunun işidir (`pg_dump`, bkz. `docs/YEDEKLEME.md`).

## 5. Sık kullanılan komutlar

```powershell
dotnet run --project src/DukkanPaneli.Api --urls http://localhost:5080   # çalıştır
dotnet test                                                              # tüm testler
dotnet test --filter "FullyQualifiedName~Unit"                           # sadece birim testleri
dotnet tool restore                                                      # dotnet-ef aracını kur (ilk sefer)
dotnet ef migrations add YeniAlan --project src/DukkanPaneli.Api -o Data/Migrations   # şema değişikliği
dotnet ef migrations list --project src/DukkanPaneli.Api                 # migration listesi
dotnet run --project src/DukkanPaneli.Api -- help                       # bakım komutları (şifre sıfırlama)
```

## 6. Alıştırmalar (kolaydan zora)

Her alıştırmadan sonra `dotnet test` çalıştırın ve **ayrı bir commit** atın.

1. **Isınma: metin değiştirme.** Satış iptal edilirken yazılan özet metnini değiştirin
   (`SaleService.CancelAsync`). Bir testin bozulup bozulmadığını kontrol edin.

2. **Yeni doğrulama.** Ürün adı en az 2 karakter olsun (`ProductService.Validate`).
   Bunun için `StockTests` sınıfına bir test yazın: önce test, sonra kod (TDD).

3. **Yeni alan + migration.** `Product` varlığına `Barcode` (string, boş olabilir) ekleyin:
   - `Product.cs`, `ProductRequest`, `ProductDto` ve `ProductService` içinde alanı ekleyin.
   - `dotnet ef migrations add AddProductBarcode …` ile migration oluşturun ve oluşan dosyayı okuyun.
   - Arayüzde ürün formuna alanı ekleyin (`wwwroot/js/forms.js` → `productForm`).

4. **Yeni uç nokta.** `GET /api/products/low-stock`: kritik stoktaki ürünleri döndürsün. Adımlar:
   - Servise bir metot yazın.
   - Uç noktayı `CatalogEndpoints`'e ekleyin.
   - Bir entegrasyon testi yazın.

5. **İş kuralı.** Aynı müşterinin toplam açık veresiyesi 5.000 ₺'yi geçemesin.
   `SaleService.CreateAsync` içinde kontrol edin ve `SaleServiceTests` sınıfına test ekleyin.

6. **Zor: geri alma senaryosu.** Bir ürünün fiyatını değiştirin, sonra bir satış yapın, sonra fiyat
   değişikliğini geri almayı deneyin. Çakışma var mı? Neden? (İpucu: satış `Product` satırında hangi alanı
   değiştiriyor?) Cevabı bir testle doğrulayın.

7. **Proje: Android istemci.** Kotlin ile bu API'ye bağlanan basit bir uygulama yazın: giriş, ürün listesi, satış.
   Çerez tabanlı oturum için OkHttp'nin `CookieJar` arayüzünü kullanın ve `X-Requested-With` başlığını eklemeyi unutmayın.

## 7. Mülakatta sorulabilecekler

- "Bir satış sırasında elektrik kesilirse ne olur?" → Transaction: ya hepsi kaydedilir ya hiçbiri.
- "İki kasiyer aynı anda son ürünü satarsa?" → İki istek de stoğu aynı anda okursa ikisi de geçebilir. Çözüm:
  `Product`'a bir eşzamanlılık belirteci (concurrency token) eklemek. Bu, bilinen bir sınır ve iyi bir geliştirme konusu.
  (Fiş numarası çakışması ise benzersiz dizin + bir kez yeniden deneme ile çözülüyor: `SaleService.CreateAsync`.)
- "Çok kiracılı (multi-tenant) yapıyı nasıl kurdunuz?" → Paylaşımlı veritabanı + `ShopId` + EF Core global query
  filter. Alternatifler: her dükkana ayrı veritabanı (yalıtım güçlü ama yüzlerce veritabanına migration ve yedek zor),
  her dükkana ayrı şema. Küçük dükkanlar için paylaşımlı tablo en ucuzu; riski (unutulan filtre) "dükkan yoksa
  boş" varsayılanı ve sızıntı testleriyle karşılıyoruz.
- "Neden SQLite'tan PostgreSQL'e geçtiniz?" → Tek dükkanlık masaüstü uygulamasından çok dükkanlı web sitesine
  geçildi: eşzamanlı yazma, sunucu düzeyinde yedek (`pg_dump`) ve gerçek `numeric` türü gerekti.
- "Kullanıcı şifresini unutursa?" → Sahip e-postasına tek kullanımlık, 1 saatlik bağlantı; çalışanınkini sahip sıfırlar.
- "Veri kaybına karşı ne yaptınız?" → Sunucuda günlük `pg_dump`, başka bir yere kopya, ayda bir geri yükleme denemesi
  (docs/YEDEKLEME.md). Dükkan sahibi ayrıca verisini Excel'e aktarabilir.
- "Testleriniz neyi kapsıyor, neyi kapsamıyor?" → Backend iş kuralları ve yetkiler kapsanıyor.
  Arayüz (JavaScript) için otomatik test yok.

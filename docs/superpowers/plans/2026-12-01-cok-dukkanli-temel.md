# Çok Dükkanlı Temel — Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Dükkan Paneli'ni tek dükkanlık SQLite uygulamasından, paylaşımlı PostgreSQL üzerinde birbirinden yalıtılmış
birçok dükkana hizmet eden, kayıtla açılan, deneme/abonelik süresi olan bir web uygulamasına dönüştürmek.

**Architecture:** Tek PostgreSQL veritabanı. Dükkana ait her varlık `IShopOwned` (`int ShopId`) taşır; `AppDb`
scoped `ShopContext`'ten aldığı dükkan numarasıyla bütün sorgulara global query filter uygular ve `SaveChanges`
öncesinde `ShopId`'yi atar/korur. Kimlik çerezine `shop` claim'i eklenir. Süresi biten dükkanda tek bir ara katman
değişiklik isteklerini 402 ile durdurur.

**Tech Stack:** ASP.NET Core 10 Minimal API, EF Core 10 + Npgsql.EntityFrameworkCore.PostgreSQL 10.x, PostgreSQL 17,
xUnit + WebApplicationFactory, kütüphanesiz JS.

**Spec:** `docs/superpowers/specs/2026-12-01-cok-dukkanli-temel-design.md`

## Global Constraints

- Kod adları İngilizce; JSON enum değerleri Türkçe (`JsonStringEnumMemberName`); kullanıcıya giden metinler Türkçe.
- İş kuralı serviste (`Features/<Alan>/{Endpoints,Service,Models}`); uç noktalar ince.
- Her iş verisi değişikliği `AppDb.SaveAuditedAsync` üzerinden; stok yalnızca `StockMovement` ile değişir.
- Şema değişince `dotnet ef migrations add <Ad> -o Data/Migrations` (eski SQLite migration'ları silinir, yeni
  `InitialCreate` ile başlanır).
- Sırlar repoya ve sohbete girmez. Bağlantı: `ConnectionStrings:Default` (yerelde user-secrets), testler
  `DUKKAN_TEST_PG` ortam değişkeni.
- Kullanıcının `src/DukkanPaneli.Api/App_Data/dukkan.db` dosyasına dokunulmaz.
- Derleme: `dotnet build -c Release -warnaserror` uyarısız; test: `dotnet test -c Release`.
- Deneme süresi 14 gün. Şifre sıfırlama bağlantısı 1 saat geçerli, tek kullanımlık.
- Salt okunur mesajı: "Deneme süreniz bitti. Verileriniz duruyor; görüntüleyebilir ve Excel'e aktarabilirsiniz.
  Devam etmek için aboneliği başlatın." (abonelik bittiyse "Aboneliğiniz bitti. …" ile başlar), durum kodu 402.
- Commit mesajları Türkçe, sonunda `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`. Commit/push
  kullanıcı onayıyla.

## Review Focus

1. Id tahmini: A dükkanının oturumuyla B'nin kayıt Id'sine yapılan PUT/DELETE/cancel/undo/payments istekleri
   404 dönmeli ve B'nin verisi değişmemeli (Task 4 sızıntı testleri).
2. Aynı e-postayla ikinci kayıt ve büyük/küçük harf farkı (`Ali@X.com` / `ali@x.com`) tek hesap sayılmalı
   (Task 2 testi `Ayni_eposta_buyuk_harfle_ikinci_kez_kayit_olamaz`).
3. Farklı dükkanlarda aynı çalışan kullanıcı adı (`kasa`) — ikisi de kendi dükkan koduyla girebilmeli, birbirinin
   dükkanına girememeli (Task 2 testi `Iki_dukkanda_ayni_kullanici_adi_kendi_kodu_ile_girer`).
4. Türkçe karakterli ve aynı adlı dükkanlar: "Şarküteri Çiçek" → `sarkuteri-cicek`, ikincisi `sarkuteri-cicek-2`
   (Task 2 birim testi).
5. Süre bitince oturumdaki kullanıcı Excel'i ve raporu indirebilmeli, şifresini değiştirebilmeli, çıkış
   yapabilmeli (Task 6 testi `Salt_okunur_dukkan_okuyabilir_ve_disa_aktarabilir`).

---

### Task 1: PostgreSQL'e geçiş (tek dükkan hâlâ)

**Files:**
- Modify: `src/DukkanPaneli.Api/DukkanPaneli.Api.csproj` (Sqlite paketi → `Npgsql.EntityFrameworkCore.PostgreSQL`)
- Modify: `Infrastructure/ServiceRegistration.cs` (`UseNpgsql`; bağlantı yoksa `InvalidOperationException("ConnectionStrings:Default ayarı yok. Bkz. README > Kurulum.")`; `AutoBackupService` kaydı kalkar)
- Modify: `Data/AppDb.cs` (`decimal` → `HavePrecision(18, 4)`), `Data/Converters.cs` (`ScaledDecimalConverter` silinir)
- Delete: `Features/Admin/Backups.cs` (içindeki `AutoBackupService` dahil), `AdminService.BackupAsync/AutoBackups`, `/api/admin/backup(s)` uç noktaları
- Modify: `Infrastructure/Commands.cs` (yalnız `reset-password` ve `help`)
- Delete: `Data/Migrations/*`; Create: yeni `InitialCreate`
- Modify: `tests/.../Support/TestApp.cs` (her örnek `dukkan_test_<guid>` veritabanı; Dispose'da `DROP DATABASE ... WITH (FORCE)`)
- Delete: `tests/.../Unit/MigrationTests.cs`, `tests/.../Api/BackupAndResetTests.cs` içindeki yedek testleri (reset-password testleri kalır)
- Modify: `.github/workflows/ci.yml` (`services: postgres:17`, `DUKKAN_TEST_PG` env)
- Modify: `UserService.ListAsync` yorumunu ve gerekirse sorguyu (artık SQL'de `Sum` yapılabilir; davranış aynı)

**Interfaces:**
- Produces: `TestApp(string environment = "Development", Dictionary<string,string>? settings = null)` aynı imza;
  `TestApp.ConnectionString` (test veritabanının bağlantısı, doğrudan SQL kontrolü için).

- [ ] Step 1: Paketleri değiştir, `UseNpgsql`, decimal hassasiyeti, yedek kodunu sil. Derle.
- [ ] Step 2: Eski migration'ları sil; `dotnet ef migrations add InitialCreate -o Data/Migrations` (tasarım zamanı
  için `ConnectionStrings:Default` user-secrets'tan okunur).
- [ ] Step 3: `TestApp`'i PostgreSQL'e çevir: `DUKKAN_TEST_PG` yoksa `Host=localhost;Username=postgres;Password=postgres;Database=postgres` (CI varsayılanı).
- [ ] Step 4: `dotnet test -c Release` → yedek/SQLite testleri dışındaki tüm testler geçer.
- [ ] Step 5: CI'yı güncelle. Commit: "PostgreSQL'e geçiş; uygulama içi SQLite yedeği kalktı".

### Task 2: Dükkan varlığı, süzme, kayıt ve iki tür giriş

**Files:**
- Create: `Data/Entities/Shop.cs` — `Shop { Id, Name, Code, CreatedAt, TrialEndsAt, SubscriptionEndsAt? }` ve
  `bool IsOpenAt(DateTime utcNow)`, `const int TrialDays = 14`.
- Create: `Data/IShopOwned.cs` — `interface IShopOwned { int ShopId { get; set; } }`
- Create: `Common/ShopContext.cs` — scoped; `int? ShopId { get; }`; `IHttpContextAccessor`'dan `shop` claim'ini
  okur; `void Use(int shopId)` (kayıt, sunucu komutu ve testler için açık atama).
- Modify: tüm iş varlıkları + `User`, `AuditLog`, `Setting` → `IShopOwned`. `User.Email?` (benzersiz, küçük harf).
  Dizinler: `User(ShopId, UserName)` benzersiz; `User.Email` benzersiz (null hariç); `Shop.Code` benzersiz;
  `Setting` anahtarı `(ShopId, Key)`; `Setting.ShopName` sabiti kalkar.
- Modify: `Data/AppDb.cs` — ctor `AppDb(DbContextOptions<AppDb> options, ShopContext shop)`; `OnModelCreating`'de
  her `IShopOwned` tür için filtre `e.ShopId == CurrentShopId` (`CurrentShopId` null ise `-1`, hiçbir satır
  eşleşmez); `SaveChanges/SaveChangesAsync` override → `StampShopIds()`: Added'a ShopId ata, bağlam yoksa ya da
  Modified/Deleted kaydın ShopId'si bağlamdan farklıysa `InvalidOperationException`.
- Create: `Features/Auth/ShopCodes.cs` — `static string Slugify(string name)` (ç→c, ğ→g, ı→i, İ→i, ö→o, ş→s, ü→u;
  harf/rakam dışı → `-`; en fazla 30 karakter), `Task<string> UniqueAsync(AppDb db, string name)`.
- Modify: `AuthModels.cs` — `RegisterRequest(string? ShopName, string? DisplayName, string? Email, string? Password, bool LoadDemo)`;
  `LoginRequest(string? Email, string? ShopCode, string? UserName, string? Password)`;
  `MeDto(int Id, string UserName, string DisplayName, Role Role, string? Email, bool IsPlatformAdmin)`;
  `ShopDto(string Name, string Code, DateTime TrialEndsAt, DateTime? SubscriptionEndsAt, bool ReadOnly)`;
  `AuthStatusDto(MeDto? User, ShopDto? Shop)`. `SetupRequest` kalkar.
- Modify: `AuthService` — `RegisterAsync`, `LoginAsync` (iki yol, ortak hata "Giriş bilgileri hatalı."), `StatusAsync`;
  `SignInAsync` claim'lerine `Actor.Claims.Shop`. Sahip kullanıcı adı `sahip`.
- Delete: `Features/Auth/SetupGuard.cs`, `/api/auth/setup`. Create: `POST /api/auth/register` (rate limit'li).
- Modify: `AuthSetup.ValidateSessionAsync` — kullanıcıyı `IgnoreQueryFilters` ile bulur, `user.ShopId` claim'le eşleşmeli.
- Modify: `AdminService.UpdateSettingsAsync` (ad → `Shop.Name`), `DashboardService`, `ReportEndpoints` (ad `Shop`'tan).
- Modify: `DemoDataService.ClearAsync` — değişmez (filtre ExecuteDelete'e uygulanır); testle kanıtlanır (Task 4).
- Modify: `Commands.cs` — `reset-password <e-posta>` | `reset-password <dükkan-kodu> <kullanıcı-adı>`; bulunan
  kullanıcının dükkanını `ShopContext.Use` ile seçer.
- Modify: `tests/.../Support/ApiTestBase.cs` — `SetupOwner` → `Register(string shop = "Test Dükkan", string email = "sahip@test.com", bool demo = false)`;
  `StaffClient` girişte dükkan kodunu kullanır; `ShopCode` özelliği.
- Test: `tests/.../Api/AuthTests.cs` (uyarlanır + yeniler), `tests/.../Unit/ShopCodeTests.cs`

- [ ] Step 1: Failing testler:
  - `Kayit_dukkan_acar_ve_14_gun_deneme_baslatir` — register → status.shop.code == "test-dukkan", trialEndsAt ≈ şimdi+14g.
  - `Ayni_eposta_buyuk_harfle_ikinci_kez_kayit_olamaz` — 409, "Bu e-posta ile zaten bir hesap var."
  - `Sahip_eposta_ile_calisan_dukkan_kodu_ile_girer`
  - `Iki_dukkanda_ayni_kullanici_adi_kendi_kodu_ile_girer` — A ve B'de `kasa`; A koduyla B şifresi → 401.
  - `Yanlis_bilgide_hangi_alanin_yanlis_oldugu_soylenmez` — olmayan e-posta ve yanlış şifre aynı mesaj.
  - `ShopCodeTests`: `Slugify("Şarküteri Çiçek") == "sarkuteri-cicek"`, `Slugify("  ") == "dukkan"`, ikinci aynı ad `-2`.
- [ ] Step 2: Testlerin derlenmediğini / kırıldığını gör.
- [ ] Step 3: Varlıklar, `ShopContext`, filtre, `StampShopIds`, auth değişiklikleri. Migration: `AddShops`
  (InitialCreate henüz commit'lenmediyse onu yeniden üret; tek InitialCreate kalsın).
- [ ] Step 4: Tüm testler geçer. Commit: "Çok dükkanlı temel: Shop, ShopId süzmesi, kayıt ve giriş".

### Task 3: Dükkan başına fiş numarası

**Files:**
- Modify: `Data/Entities/Sale.cs` (`int Number`), `AppDb` (`Sale(ShopId, Number)` benzersiz)
- Modify: `SaleService.CreateAsync` — `Number = (max Number ?? 0) + 1`; `DbUpdateException` (benzersizlik,
  `PostgresException.SqlState == "23505"`) olursa bir kez yeniden dene.
- Modify: `Format.SaleNo(int number)` çağrıları satışın `Number`'ını kullanır: `SalesModels`, `ExcelExporter`,
  `StockService`/`MovementText.SaleNo` (`m.Sale!.Number`), `DebtService`, `CashService.LockReason`,
  `FinanceModels`, `DemoDataService` (örnek satışlara sırayla numara).
- Test: `tests/.../Api/SalesTests.cs` — `Her_dukkanin_fis_numarasi_1_den_baslar` (A'da 2 satış, B'nin ilk satışı `F-000001`).

- [ ] Step 1: Failing test. Step 2: kırıldığını gör. Step 3: uygula + migration `AddSaleNumber`. Step 4: testler
  geçer. Step 5: Commit "Fiş numarası dükkan başına".

### Task 4: Dükkanlar arası sızıntı testleri

**Files:**
- Create: `tests/.../Api/TenantIsolationTests.cs`
- Modify: üretim kodu yalnızca bir test sızıntı bulursa.

**Interfaces:** `ApiTestBase.Register`, ikinci dükkan için `App.Client()` + register.

- [ ] Step 1: Kurulum yardımcısı: B dükkanı (demo verili) ve A dükkanı (boş) — B'nin ürün, tedarikçi, satış, borç,
  ödeme, kasa, etkinlik, kullanıcı, geçmiş Id'lerini B istemcisiyle topla.
- [ ] Step 2: Testler (her biri A istemcisiyle):
  - `Liste_ve_panoda_baska_dukkanin_verisi_gorunmez` — bootstrap, notifications, /sales, /movements, /history, /users, /reports boş/yalnız A.
  - `Excel_baska_dukkanin_verisini_icermez` — A'nın Excel'inde B'nin ürün adı yok.
  - `Id_tahmini_ile_okunamaz` — `/sales/{bId}`, `/products/{bId}/movements`, `/history/{bId}` → 404.
  - `Id_tahmini_ile_degistirilemez_ve_silinemez` — products/suppliers/cash/debts/events PUT+DELETE, sales cancel,
    debts payments POST/DELETE, users PUT, stock-in/adjust, history undo → 404; sonra B'nin verisi aynı.
  - `Tum_veriyi_temizle_diger_dukkana_dokunmaz`.
  - `Ayarlar_diger_dukkani_etkilemez` — A'nın KDV/dükkan adı değişikliği B'de görünmez.
- [ ] Step 3: Çalıştır; sızıntı varsa servisi düzelt (beklenen: yok). Commit "Dükkanlar arası sızıntı testleri".

### Task 5: Şifremi unuttum ve e-posta

**Files:**
- Create: `Infrastructure/Email.cs` — `interface IEmailSender { Task SendAsync(string to, string subject, string body, CancellationToken ct = default); }`,
  `FileEmailSender` (`App_Data/mails/{yyyyMMdd-HHmmss}-{guid}.txt`, ilk satırlar To/Subject, log'a yolu yazar),
  `SmtpEmailSender` (`Email:Smtp:Host|Port|User|Password|From`, `EnableSsl`). Kayıt: Host doluysa SMTP, değilse dosya.
- Create: `Data/Entities/PasswordResetToken.cs` (`Id, UserId, TokenHash, ExpiresAt, UsedAt?`; dükkana bağlı değil).
- Create: `Features/Auth/PasswordResetService.cs` — `Task RequestAsync(string? email, string baseUrl)`,
  `Task<OpResult> ResetAsync(string? token, string? password)`. Token 32 bayt, URL-güvenli Base64; saklanan SHA-256.
  Bağlantı: `{baseUrl}/#sifre-sifirla?token={token}`. Yeni istek eskileri geçersiz kılar.
- Modify: `AuthEndpoints` — `POST /api/auth/forgot-password {email}` (hep 200, "E-posta kayıtlıysa bağlantı gönderildi."),
  `POST /api/auth/reset-password {token, password}`; ikisi rate limit'li.
- Test: `tests/.../Api/PasswordResetTests.cs` — TestApp `IEmailSender`'ı bellekteki `CapturingEmailSender` ile değiştirir.
  - `Kayitli_eposta_icin_baglanti_gider_ve_sifre_degisir` (eski şifre artık 401, yeni şifre girer, açık oturum düşer).
  - `Kayitsiz_eposta_ayni_yaniti_alir_ve_eposta_gitmez`.
  - `Baglanti_tek_kullanimlik` ve `Suresi_gecmis_baglanti_reddedilir` (token'ın `ExpiresAt`'i SQL ile geçmişe çekilir).

- [ ] Steps: failing testler → kırıldığını gör → uygula + migration `AddPasswordReset` → geçer → Commit "Şifremi unuttum".

### Task 6: Deneme/abonelik bitince salt okunur

**Files:**
- Create: `Infrastructure/ReadOnlyGuard.cs` — `UseShopReadOnlyGuard()` ara katmanı (`UseAuthorization`'dan sonra):
  `/api` + GET/HEAD dışı + oturumlu + muaf değil (`/api/auth/*`, `/api/platform/*`) ise dükkanı okur, kapalıysa 402.
- Modify: `DashboardService` bootstrap'a `shop` (`ShopDto`) ekler.
- Test: `tests/.../Api/SubscriptionTests.cs` (süre SQL ile geçmişe çekilir):
  - `Suresi_biten_dukkan_degisiklik_yapamaz` — POST /products → 402 ve global mesaj.
  - `Salt_okunur_dukkan_okuyabilir_ve_disa_aktarabilir` — bootstrap, reports, excel 200; change-password ve logout 200.
  - `Abonelik_acilinca_yeniden_yazilabilir`.

- [ ] Steps: failing → kırıldığını gör → uygula → geçer → Commit "Süresi biten dükkan salt okunur".

### Task 7: Platform yöneticisi API

**Files:**
- Create: `Features/Platform/{PlatformEndpoints,PlatformService,PlatformModels}.cs`
  - `PlatformShopDto(int Id, string Name, string Code, string? OwnerEmail, DateTime CreatedAt, DateTime TrialEndsAt, DateTime? SubscriptionEndsAt, bool IsOpen, int UserCount, DateTime? LastActivityAt)`
  - `ExtendTrialRequest(int Days)` (1–365), `SubscriptionRequest(DateTime? Until)`.
  - Uç noktalar `/api/platform/shops` (GET), `/{id}/extend-trial`, `/{id}/subscription` (POST); politika
    `AuthSetup.PlatformPolicy`: claim `platform=1` — `SignInAsync` e-posta `Platform:AdminEmails` içindeyse ekler;
    `ValidateSessionAsync` yapılandırma değiştiyse oturumu düşürmez ama policy her istekte e-postayı yeniden kontrol eder.
  - Servis `IgnoreQueryFilters` kullanır; değişiklikler `ILogger` ile loglanır (dükkan geçmişine yazılmaz).
- Test: `tests/.../Api/PlatformTests.cs` (TestApp ayarı `Platform:AdminEmails=admin@test.com`):
  - `Platform_yoneticisi_tum_dukkanlari_gorur`, `Deneme_uzatilir_ve_abonelik_acilip_kapanir`,
    `Siradan_sahip_platform_uc_noktalarina_erisemez` (403), `Calisan_erisemez`.

- [ ] Steps: failing → kırıldığını gör → uygula → geçer → Commit "Platform yöneticisi".

### Task 8: Arayüz

**Files:** `wwwroot/js/core.js` (auth ekranları, şerit), `main.js` (form işleyicileri, `#sifre-sifirla` yönlendirmesi,
`/api/auth/status` yeni şekli), `views-admin.js` (Ayarlar: yedek bölümü yerine "Verilerinizi indirin" + dükkan
kodu kutusu; "Dükkanlar" görünümü), `index.html` (gerekirse menü öğesi), stiller mevcut sınıflarla.

- Giriş: iki sekme "Dükkan sahibi" (e-posta, şifre) / "Çalışan" (dükkan kodu, kullanıcı adı, şifre); bağlantılar
  "Şifremi unuttum", "Dükkanını aç — 14 gün ücretsiz".
- Kayıt: dükkan adı, adınız, e-posta, şifre, "Örnek verilerle başla".
- Şifre sıfırlama: yeni şifre ×2. Unuttum: e-posta.
- Şerit: deneme ≤7 gün kaldıysa "Deneme sürenizin bitmesine N gün var"; salt okunurken kırmızı şerit + 402 mesajı
  toast olarak.
- Platform "Dükkanlar" tablosu (sıralanabilir `table[data-sort]`), satır başına "+14 gün", "Aboneliği 30 gün aç",
  "Aboneliği kapat".

- [ ] Step 1: Uygula. Step 2: Tarayıcıda doğrula (geçici test veritabanıyla ayrı örnek, 5080): kayıt → panel →
  çalışan ekle → çalışan girişi → şifremi unuttum (mails klasöründen bağlantı) → süre bitince şerit → platform
  ekranı. Konsol hatası yok. Step 3: Commit "Arayüz: kayıt, iki tür giriş, şifre sıfırlama, platform ekranı".

### Task 9: Belgeler

**Files:** Create `docs/YEDEKLEME.md` (pg_dump günlük yedek: Windows Görev Zamanlayıcı ve Linux cron örneği,
`pg_restore` ile geri yükleme, saklama süresi); Modify `README.md` (kurulum: PostgreSQL, user-secrets, `Platform__AdminEmails`,
`Email__Smtp__*`), `docs/OGRENME-REHBERI.md` (çok dükkanlılık bölümü: query filter, ShopContext, sızıntı testleri).

- [ ] Step 1: Yaz. Step 2: `dotnet build -c Release -warnaserror` ve `dotnet test -c Release` son kez. Step 3: Commit "Belgeler".

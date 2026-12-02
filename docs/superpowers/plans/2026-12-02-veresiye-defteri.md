# Veresiye Defteri — Uygulama Planı

> **For agentic workers:** REQUIRED SUB-SKILL: Use superpowers:subagent-driven-development (recommended) or superpowers:executing-plans to implement this plan task-by-task. Steps use checkbox (`- [ ]`) syntax for tracking.

**Goal:** Bakkalın kâğıt veresiye defterinin yerini alan müşteri kartı + yürüyen bakiye + tahsilat + döküm + WhatsApp
hatırlatma ve çalışan başına yetkiler.

**Architecture:** Yeni `Customer` ve `CustomerEntry` (`IShopOwned`); bakiye = hareketlerin toplamı. Veresiye satış
`Debt` yerine `CustomerEntry(Sale)` yazar; tahsilat `CustomerEntry(Payment)` + bağlı `CashEntry`. Çalışan yetkileri
`User.Permissions` bayrakları, oturum çerezinde `perms` claim'i, `Actor.Can(...)` ile serviste kontrol.

**Tech Stack:** ASP.NET Core 10 Minimal API, EF Core 10 + Npgsql, PostgreSQL 17, xUnit, kütüphanesiz JS.

**Spec:** `docs/superpowers/specs/2026-12-02-veresiye-defteri-design.md`

## Global Constraints

- Kod adları İngilizce; JSON enum değerleri Türkçe (`JsonStringEnumMemberName`); kullanıcı metinleri Türkçe.
- İş kuralı serviste (`Features/Customers/{CustomerEndpoints,CustomerService,CustomerModels}.cs`); uç noktalar ince.
- Her değişiklik `AppDb.SaveAuditedAsync` üzerinden; yeni varlıklar `IShopOwned` ve `AppDb.ConfigureShops`'a eklenir.
- Şema değişikliği: yeni migration `AddCustomerLedger` (ilk parça yayınlandı; InitialCreate artık yeniden üretilmez).
- Yetki JSON değerleri: `VeresiyeYazar`, `TahsilatAlir`, `BakiyeGorur`, `SinirAsar`. Yeni çalışan varsayılanı: `VeresiyeYazar` + `TahsilatAlir`.
- Hareket türü JSON değerleri: `Satis`, `Tahsilat`, `SatisIptal`, `Duzeltme`, `Acilis`. Tutar işaretli: borç +, ödeme −.
- Hata metinleri: yetki yok → 403 "Veresiye satış yetkiniz yok." / "Tahsilat yetkiniz yok."; sınır → 409
  "Bu satışla {ad} adlı müşterinin borcu {yeni} olur; sınır {sınır}." (+ " Dükkan sahibine danışın." yetkisiz çalışanda).
- Commit mesajları Türkçe, `Co-Authored-By: Claude Opus 5.5 <noreply@anthropic.com>`; commit/push kullanıcı onayıyla.
- Test: `dotnet test -c Release` (DUKKAN_TEST_PG), derleme `dotnet build -c Release -warnaserror`.

## Review Focus

1. Tahsilat geri alınıp yeniden uygulanınca kasa kaydı ve hareket birlikte gelmeli, bakiye tutarlı kalmalı (Task 3 testi `Tahsilat_geri_alinir_ve_yeniden_uygulanir`).
2. Aynı ada farklı yazımla müşteri ("AYŞE HANIM" / "ayşe hanım") ikinci kez eklenemez (Task 2 testi `Ayni_ad_turkce_buyuk_kucuk_harfle_ikinci_kez_eklenemez`).
3. Sınırı tam dolduran satış (yeni bakiye = sınır) geçer; yalnız aşan reddedilir (Task 4 testi `Siniri_tam_dolduran_satis_gecer`).
4. Döküm tarih aralığıyla açılınca ilk satır aralık öncesi devir bakiyesi olmalı (Task 3 testi `Dokum_aralik_oncesi_devir_ile_baslar`).
5. Bakiyesi sıfır olmayan müşteri arşivlenemez/silinemez (Task 2 testi `Bakiyesi_olan_musteri_silinemez`).

---

### Task 1: Çalışan yetkileri

**Files:** Create `Data/Entities/StaffPermissions.cs`; Modify `Data/Entities/User.cs`, `Data/AppDb.cs` (metin dönüşümü),
`Common/Actor.cs`, `Features/Auth/{AuthModels,AuthService,UserService}.cs`; Test `tests/.../Api/StaffTests.cs`.

**Interfaces — Produces:**
- `[Flags] enum StaffPermissions { None = 0, [JsonStringEnumMemberName("VeresiyeYazar")] CreditSale = 1, [..("TahsilatAlir")] CollectPayment = 2, [..("BakiyeGorur")] ViewCustomerBalances = 4, [..("SinirAsar")] ExceedCreditLimit = 8 }`; `StaffPermissions.Default = CreditSale | CollectPayment`.
- `User.Permissions` (varsayılan `Default`); `Actor(int? Id, string Name, Role Role, StaffPermissions Permissions = None)`, `bool Actor.Can(StaffPermissions p) => IsOwner || Permissions.HasFlag(p)`; claim `Actor.Claims.Permissions = "perms"` (sayı).
- `CreateUserRequest(..., StaffPermissions? Permissions)`, `UpdateUserRequest(..., StaffPermissions? Permissions)`; `UserDto` ve `MeDto` sonuna `StaffPermissions Permissions`. JSON'da bayrak enum dizi olarak: `StaffPermissionsJsonConverter` (dizi ↔ bayrak), `ServiceRegistration` JSON ayarına eklenir.

- [ ] Step 1: Failing testler (`StaffTests`): `Yeni_calisan_varsayilan_yetkilerle_gelir` (users listesinde `permissions` = `["VeresiyeYazar","TahsilatAlir"]`), `Yetki_degisince_acik_oturum_kapanir` (PUT permissions → çalışan istemcisi 401), `Bootstrap_me_yetkileri_icerir`.
- [ ] Step 2: Çalıştır → derleme/assert hatası.
- [ ] Step 3: Uygula; yetki değişince `SecurityStamp` yenile; `SignInAsync` `perms` claim'i yazar; migration `AddCustomerLedger` bu task'ta başlatılmaz (Task 2'de tek migration).
- [ ] Step 4: Testler geçer. Commit "Çalışan yetkileri".

### Task 2: Müşteri kartları

**Files:** Create `Data/Entities/Customer.cs` (`Customer`, `CustomerEntry`, `CustomerEntryType`), `Features/Customers/{CustomerModels,CustomerService,CustomerEndpoints}.cs`; Modify `Data/AppDb.cs` + `AppDb.Shops.cs` (DbSet'ler, `ShopOwned<Customer>`, `ShopOwned<CustomerEntry>`, FK'ler Restrict, `CashEntry.CustomerEntryId?`, `Sale.CustomerId?`), `AppDb.Audit.cs` (`EntityLabel`: "Müşteri", "Veresiye hareketi"), `ServiceRegistration`; migration `AddCustomerLedger`; Test `tests/.../Api/CustomerTests.cs`.

**Interfaces — Produces:**
- `CustomerRequest(string? Name, string? Phone, string? Note, decimal? CreditLimit, decimal? OpeningBalance)`.
- `CustomerDto(int Id, string Name, string Phone, string Note, decimal? CreditLimit, decimal? Balance, DateOnly? LastSaleDate, DateOnly? LastPaymentDate, bool IsArchived, string? WhatsAppNumber)` — `Balance`/`LastPaymentDate` `BakiyeGorur` yoksa null.
- `static string? CustomerService.WhatsAppNumber(string? phone)` — rakamlar; `0`+10 hane → `90`+10; 10 hane → `90`+; `90`+10 hane → aynen; aksi null.
- `CustomerService.BalancesAsync(IEnumerable<int>? ids = null) -> Dictionary<int, decimal>` (SQL GROUP BY).
- Uç noktalar: `GET /api/customers?q=&archived=`, `POST /api/customers` (sahip; çalışan yalnız Name+Phone, diğer alanlar yok sayılır), `PUT /api/customers/{id}` (sahip), `DELETE /api/customers/{id}` (sahip; hareketsiz → sil, hareketli+bakiye 0 → arşivle, bakiye ≠ 0 → 400 "Önce hesabı kapatın.").

- [ ] Step 1: Failing testler: `Musteri_eklenir_ve_listelenir`, `Acilis_bakiyesi_hareket_olarak_yazilir`, `Ayni_ad_turkce_buyuk_kucuk_harfle_ikinci_kez_eklenemez` (409 "Bu adla bir müşteri zaten var."), `Calisan_musteri_ekleyebilir_ama_sinir_koyamaz`, `Calisan_BakiyeGorur_yoksa_bakiyeyi_goremez`, `Bakiyesi_olan_musteri_silinemez`, birim `WhatsApp_numarasi_bicimlenir` (`"0532 123 45 67"`→`"905321234567"`, `"5321234567"`→`"905321234567"`, `"+90 532 123 4567"`→`"905321234567"`, `"123"`→null).
- [ ] Step 2: Kırmızı. Step 3: Uygula + `dotnet ef migrations add AddCustomerLedger -o Data/Migrations`. Step 4: Yeşil. Commit "Müşteri kartları".

### Task 3: Tahsilat, düzeltme, döküm

**Files:** Modify `Features/Customers/*`, `Features/Finance/CashService.cs` (`LockReason`: `CustomerEntryId` → "Bu kayıt bir veresiye tahsilatından oluştu. Veresiye ekranından tahsilatı iptal edin."); Test `CustomerTests.cs`.

**Interfaces — Produces:** `PaymentEntryRequest(decimal? Amount, DateOnly? Date, string? Note)`, `AdjustmentRequest(decimal? Amount, string? Note)`, `StatementDto(CustomerDto Customer, DateOnly? From, DateOnly? To, decimal OpeningBalance, List<StatementLineDto> Lines, decimal ClosingBalance)`, `StatementLineDto(int Id, DateOnly Date, CustomerEntryType Type, string? SaleNo, string Note, decimal Amount, decimal Balance)`. Uç noktalar: `POST /api/customers/{id}/payments` (sahip, `TahsilatAlir`), `DELETE /api/customers/{id}/payments/{entryId}` (sahip), `POST /api/customers/{id}/adjustments` (sahip), `GET /api/customers/{id}/statement?from=&to=` (sahip, `BakiyeGorur`).

- [ ] Step 1: Failing testler: `Tahsilat_bakiyeden_duser_ve_kasaya_tek_gelir_yazar` (kategori "Tahsilat"), `Fazla_tahsilat_bakiyeyi_eksiye_dusurur`, `Tahsilat_iptali_kasa_kaydini_da_siler`, `Tahsilata_bagli_kasa_kaydi_elle_silinemez`, `Tahsilat_geri_alinir_ve_yeniden_uygulanir`, `Calisan_TahsilatAlir_yoksa_403`, `Duzeltme_yalniz_sahip`, `Dokum_yuruyen_bakiye_ile_tarih_sirasinda`, `Dokum_aralik_oncesi_devir_ile_baslar`.
- [ ] Step 2: Kırmızı. Step 3: Uygula. Step 4: Yeşil. Commit "Tahsilat ve döküm".

### Task 4: Veresiye satış deftere yazar

**Files:** Modify `Features/Sales/{SalesModels,SaleService}.cs`, `Features/Admin/DemoDataService.cs`; Test `SalesTests.cs`, `CustomerTests.cs`, ilgili mevcut testler (veresiye satışı `customer` adıyla yapan testler `customerId`'ye geçer).

**Interfaces:** `SaleRequest(DateOnly? Date, PaymentType PaymentType, int? CustomerId, string? Customer, decimal? Discount, string? Note, List<SaleLineRequest>? Lines, bool AllowOverLimit = false)` — `DueDate` kalkar. `SaleDto` sonuna `int? CustomerId`.

- [ ] Step 1: Failing testler: `Veresiye_satis_musterisiz_reddedilir`, `Veresiye_satis_bakiyeye_yazilir_ve_alacak_olusturmaz` (bootstrap `debts` boş), `Calisan_VeresiyeYazar_yoksa_403`, `Sinir_asiminda_409_ve_sahip_onayla_gecer`, `Yetkisiz_calisan_onay_gonderse_de_gecemez`, `Siniri_tam_dolduran_satis_gecer`, `Veresiye_iptali_ters_kayit_duser`, `Tahsilati_olan_veresiye_satis_iptal_edilebilir`, `Arsivli_ya_da_baska_dukkanin_musterisine_veresiye_yazilamaz`.
- [ ] Step 2: Kırmızı. Step 3: Uygula; örnek veri: 6 müşteri (biri sınır aşımlı, biri 45 gündür ödemesiz, biri telefonsuz), veresiye satışları ve tahsilatları deftere; eski "Ayşe Hanım/Kafe Liman" `Debt` alacakları müşteri açılışlarına çevrilir. Step 4: Tüm testler yeşil (`Ornek_veride_stoklar_hareketlerle_tutarli` dahil). Commit "Veresiye satış deftere".

### Task 5: Bildirimler, pano, sızıntı testleri

**Files:** Modify `Features/Dashboard/DashboardService.cs` (bootstrap'a `decimal? CustomerReceivables` — `BakiyeGorur` yoksa null; bildirim: bakiye > 0 ve son ödeme/son açılış ≥ 30/60/90 gün → anahtar `veresiye-{id}-{30|60|90}`, seviye 30 info / 60 warn / 90 danger, başlık "{ad} {gün} gündür ödeme yapmadı", link `#veresiye`), `tests/.../Api/TenantIsolationTests.cs` (müşteri, tahsilat, döküm, düzeltme, silme Id tahminiyle 404; listede B'nin müşterisi yok).

- [ ] Step 1: Failing testler: `Uzun_suredir_odemeyen_icin_bildirim` (SQL ile hareket tarihi 45 gün geriye), `Bootstrap_toplam_veresiye_alacagini_verir`, sızıntı testlerine yeni uç noktalar.
- [ ] Step 2–4: Kırmızı → uygula → yeşil. Commit "Veresiye bildirimleri ve sızıntı testleri".

### Task 6: Arayüz

**Files:** `wwwroot/index.html` (menüde Satış altına `#veresiye`), `js/core.js` (VIEWS `veresiye`, `can(perm)` yardımcısı: sahip ya da `state.me.permissions` içerir), `js/views-ops.js` (Veresiye ekranı, satış ekranında müşteri seçici, vade alanı kalkar, pano kartı müşteri bakiyelerini ekler), `js/forms.js` (müşteri formu, tahsilat formu, düzeltme formu, kullanıcı formunda 4 yetki kutucuğu — yalnız çalışan rolünde), `js/main.js` (eylemler, `wa.me` bağlantısı `customer.whatsAppNumber` ile, döküm yazdırma), `style.css`, `sw.js` (önbellek sürümü).

- WhatsApp metni: `Merhaba {ad}, {dükkan} veresiye hesabınızda {bugün} itibarıyla {bakiye} borç görünüyor. Son ödemeniz: {tarih|yok}. İyi günler dileriz.`; döküm gönderimi: son 10 satır + bakiye.
- 409 sınır yanıtında: yetkiliyse onay penceresi "Yine de sat" → `allowOverLimit: true` ile tekrar; değilse hata mesajı.
- [ ] Step 1: Uygula, `node --check`. Step 2: Tarayıcıda doğrula (5081). `dukkan` veritabanında artık kullanıcının dükkanı var: boşaltılmaz, ona dokunulmaz. Doğrulama ayrı bir test dükkanı açılarak yapılır; bitince o dükkanın satırları (ShopId ile, bütün tablolardan) SQL ile silinir ve kullanıcının dükkanının değişmediği kontrol edilir. Adımlar: müşteri ekle → veresiye satış → sınır uyarısı → tahsilat → döküm/yazdır → Hatırlat bağlantısı (href doğru) → çalışan yetkileri. Konsol hatasız, 375px. Commit "Arayüz: veresiye defteri".

### Task 7: Belgeler

README (Özellikler tablosu, roller/yetkiler), `docs/OGRENME-REHBERI.md` (defter = hareketlerin toplamı, yetki bayrakları), test sayısı. Commit "Belgeler: veresiye defteri".

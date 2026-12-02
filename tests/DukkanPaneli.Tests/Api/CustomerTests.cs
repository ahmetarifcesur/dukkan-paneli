using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DukkanPaneli.Api.Features.Customers;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>Veresiye defteri: müşteri kartları, bakiye, tahsilat, döküm.</summary>
public class CustomerTests : ApiTestBase
{
    private async Task<JsonElement> CustomerRow(string name, HttpClient? client = null) =>
        (await Ok((client ?? Http).GetAsync("/api/customers"))).EnumerateArray().Single(c => c.GetProperty("name").GetString() == name);

    private static decimal? Balance(JsonElement c) =>
        c.GetProperty("balance").ValueKind == JsonValueKind.Null ? null : c.GetProperty("balance").GetDecimal();

    // ---------------- müşteri kartları ----------------

    [Fact]
    public async Task Musteri_eklenir_ve_listelenir()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", phone: "0532 123 45 67", limit: 3000);
        var c = await CustomerRow("Ayşe Hanım");
        Assert.Equal(id, c.GetProperty("id").GetInt32());
        Assert.Equal(0m, Balance(c));
        Assert.Equal(3000m, c.GetProperty("creditLimit").GetDecimal());
        Assert.Equal("905321234567", c.GetProperty("whatsAppNumber").GetString());
    }

    [Fact]
    public async Task Acilis_bakiyesi_hareket_olarak_yazilir()
    {
        await SetupOwner();
        await NewCustomer("Mehmet Bey", opening: 750);
        Assert.Equal(750m, Balance(await CustomerRow("Mehmet Bey")));
    }

    [Fact]
    public async Task Ayni_ad_turkce_buyuk_kucuk_harfle_ikinci_kez_eklenemez()
    {
        await SetupOwner();
        await NewCustomer("Işıl Hanım");
        var (code, error) = await Fails(Post("/api/customers", new { name = "IŞIL HANIM" }));
        Assert.Equal(HttpStatusCode.Conflict, code);
        Assert.Equal("Bu adla bir müşteri zaten var.", error);
    }

    [Fact]
    public async Task Calisan_musteri_ekleyebilir_ama_sinir_koyamaz()
    {
        await SetupOwner();
        var staff = await StaffClient();
        await Ok(staff.PostAsJsonAsync("/api/customers", new { name = "Yeni Müşteri", phone = "5551112233", creditLimit = 99999, openingBalance = 500 }));
        var c = await CustomerRow("Yeni Müşteri");
        Assert.Equal(JsonValueKind.Null, c.GetProperty("creditLimit").ValueKind);
        Assert.Equal(0m, Balance(c));
        var id = c.GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PutAsJsonAsync($"/api/customers/{id}", new { name = "X" })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.DeleteAsync($"/api/customers/{id}")).StatusCode);
    }

    [Fact]
    public async Task Calisan_BakiyeGorur_yoksa_bakiyeyi_goremez()
    {
        await SetupOwner();
        await NewCustomer("Ayşe Hanım", opening: 100);
        var staff = await StaffClient();
        Assert.Null(Balance(await CustomerRow("Ayşe Hanım", staff)));

        var id = (await Ok(Get("/api/users"))).EnumerateArray().Single(u => u.GetProperty("userName").GetString() == "kasa").GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{id}", new { displayName = "Kasa", role = "Calisan", isActive = true, permissions = new[] { "BakiyeGorur" } }));
        var again = App.Client();
        await Ok(StaffLogin(again, ShopCode, "kasa", "kasa-sifre-1"));
        Assert.Equal(100m, Balance(await CustomerRow("Ayşe Hanım", again)));
    }

    [Fact]
    public async Task Bakiyesi_olan_musteri_silinemez()
    {
        await SetupOwner();
        var borclu = await NewCustomer("Borçlu", opening: 50);
        Assert.Equal("Önce hesabı kapatın.", (await Fails(Delete($"/api/customers/{borclu}"))).Error);

        var bos = await NewCustomer("Boş");
        await Ok(Delete($"/api/customers/{bos}"));
        Assert.DoesNotContain((await Ok(Get("/api/customers"))).EnumerateArray(), c => c.GetProperty("name").GetString() == "Boş");
    }

    // ---------------- tahsilat, düzeltme, döküm ----------------

    private Task<JsonElement> Pay(int id, decimal amount, HttpClient? client = null, string? date = null) =>
        Ok((client ?? Http).PostAsJsonAsync($"/api/customers/{id}/payments", new { amount, date }));

    private static JsonElement[] Tahsilatlar(JsonElement[] cash) =>
        cash.Where(c => c.GetProperty("category").GetString() == "Tahsilat").ToArray();

    [Fact]
    public async Task Tahsilat_bakiyeden_duser_ve_kasaya_tek_gelir_yazar()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        await Pay(id, 400);
        Assert.Equal(600m, Balance(await CustomerRow("Ayşe Hanım")));
        var cash = Tahsilatlar(await CashEntries());
        Assert.Single(cash);
        Assert.Equal(400m, cash[0].GetProperty("amount").GetDecimal());
        Assert.Equal("Gelir", cash[0].GetProperty("type").GetString());
        Assert.True(cash[0].GetProperty("linked").GetBoolean());
    }

    [Fact]
    public async Task Fazla_tahsilat_bakiyeyi_eksiye_dusurur()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 100);
        await Pay(id, 150);
        Assert.Equal(-50m, Balance(await CustomerRow("Ayşe Hanım")));
    }

    [Fact]
    public async Task Tahsilat_iptali_kasa_kaydini_da_siler()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        await Pay(id, 400);
        var entry = (await Ok(Get($"/api/customers/{id}/statement"))).GetProperty("lines").EnumerateArray()
            .Single(l => l.GetProperty("type").GetString() == "Tahsilat").GetProperty("id").GetInt32();
        await Ok(Delete($"/api/customers/{id}/payments/{entry}"));
        Assert.Equal(1000m, Balance(await CustomerRow("Ayşe Hanım")));
        Assert.Empty(Tahsilatlar(await CashEntries()));
    }

    [Fact]
    public async Task Tahsilata_bagli_kasa_kaydi_elle_silinemez()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        await Pay(id, 400);
        var cashId = Tahsilatlar(await CashEntries())[0].GetProperty("id").GetInt32();
        Assert.Contains("veresiye tahsilatından", (await Fails(Delete($"/api/cash/{cashId}"))).Error);
    }

    [Fact]
    public async Task Tahsilat_geri_alinir_ve_yeniden_uygulanir()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        var audit = AuditId(await Pay(id, 400));
        var undo = AuditId(await Ok(Post($"/api/history/{audit}/undo")));
        Assert.Equal(1000m, Balance(await CustomerRow("Ayşe Hanım")));
        Assert.Empty(Tahsilatlar(await CashEntries()));
        await Ok(Post($"/api/history/{undo}/undo"));
        Assert.Equal(600m, Balance(await CustomerRow("Ayşe Hanım")));
        Assert.Single(Tahsilatlar(await CashEntries()));
    }

    [Fact]
    public async Task Calisan_TahsilatAlir_yoksa_403()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        var staff = await StaffClient();
        await Pay(id, 100, staff); // varsayılan yetkiyle alabilir

        var uid = (await Ok(Get("/api/users"))).EnumerateArray().Single(u => u.GetProperty("userName").GetString() == "kasa").GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{uid}", new { displayName = "Kasa", role = "Calisan", isActive = true, permissions = new[] { "VeresiyeYazar" } }));
        var again = App.Client();
        await Ok(StaffLogin(again, ShopCode, "kasa", "kasa-sifre-1"));
        var (code, error) = await Fails(again.PostAsJsonAsync($"/api/customers/{id}/payments", new { amount = 50 }));
        Assert.Equal(HttpStatusCode.Forbidden, code);
        Assert.Equal("Tahsilat yetkiniz yok.", error);
    }

    [Fact]
    public async Task Duzeltme_yalniz_sahip()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        await Ok(Post($"/api/customers/{id}/adjustments", new { amount = -200, note = "Hesap kapatma indirimi" }));
        Assert.Equal(800m, Balance(await CustomerRow("Ayşe Hanım")));
        var staff = await StaffClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.PostAsJsonAsync($"/api/customers/{id}/adjustments", new { amount = -200 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync($"/api/customers/{id}/statement")).StatusCode);
    }

    [Fact]
    public async Task Dokum_yuruyen_bakiye_ile_tarih_sirasinda()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım", opening: 1000);
        var today = DateOnly.FromDateTime(DateTime.Now);
        await Pay(id, 300, date: today.AddDays(-2).ToString("yyyy-MM-dd")); // geçmiş tarihli: açılıştan önce sıralanmalı
        await Pay(id, 100);
        var st = await Ok(Get($"/api/customers/{id}/statement"));
        var lines = st.GetProperty("lines").EnumerateArray().ToArray();
        Assert.Equal(new[] { "Tahsilat", "Acilis", "Tahsilat" }, lines.Select(l => l.GetProperty("type").GetString()).ToArray());
        Assert.Equal(new[] { -300m, 700m, 600m }, lines.Select(l => l.GetProperty("balance").GetDecimal()).ToArray());
        Assert.Equal(0m, st.GetProperty("openingBalance").GetDecimal());
        Assert.Equal(600m, st.GetProperty("closingBalance").GetDecimal());
    }

    [Fact]
    public async Task Dokum_aralik_oncesi_devir_ile_baslar()
    {
        await SetupOwner();
        var id = await NewCustomer("Ayşe Hanım");
        var today = DateOnly.FromDateTime(DateTime.Now);
        await Ok(Post($"/api/customers/{id}/adjustments", new { amount = 500, note = "eski", date = today.AddDays(-10).ToString("yyyy-MM-dd") }));
        await Pay(id, 100);
        var from = today.AddDays(-3).ToString("yyyy-MM-dd");
        var st = await Ok(Get($"/api/customers/{id}/statement?from={from}"));
        Assert.Equal(500m, st.GetProperty("openingBalance").GetDecimal());
        var line = Assert.Single(st.GetProperty("lines").EnumerateArray());
        Assert.Equal(400m, line.GetProperty("balance").GetDecimal());
    }

    // ---------------- veresiye satış ----------------

    private Task<HttpResponseMessage> CreditSale(int customerId, int productId, decimal qty, HttpClient? client = null, bool allowOverLimit = false) =>
        (client ?? Http).PostAsJsonAsync("/api/sales", new { paymentType = "Veresiye", customerId, allowOverLimit, lines = new[] { new { productId, quantity = qty } } });

    private async Task<HttpClient> StaffWith(params string[] permissions)
    {
        var existing = (await Ok(Get("/api/users"))).EnumerateArray().FirstOrDefault(u => u.GetProperty("userName").GetString() == "kasa");
        if (existing.ValueKind == JsonValueKind.Undefined) await StaffClient();
        var uid = (await Ok(Get("/api/users"))).EnumerateArray().Single(u => u.GetProperty("userName").GetString() == "kasa").GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{uid}", new { displayName = "Kasa", role = "Calisan", isActive = true, permissions }));
        var again = App.Client();
        await Ok(StaffLogin(again, ShopCode, "kasa", "kasa-sifre-1"));
        return again;
    }

    [Fact]
    public async Task Veresiye_satis_musterisiz_reddedilir()
    {
        await SetupOwner();
        var pid = await NewProduct(price: 50);
        Assert.Contains("müşteri", (await Fails(Post("/api/sales", new { paymentType = "Veresiye", customer = "Mehmet Bey", lines = new[] { new { productId = pid, quantity = 1m } } }))).Error);
    }

    [Fact]
    public async Task Veresiye_satis_bakiyeye_yazilir_ve_alacak_olusturmaz()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 10, price: 50);
        var id = await NewCustomer("Mehmet Bey");
        await Sell(pid, 2, "Veresiye", id);
        Assert.Equal(100m, Balance(await CustomerRow("Mehmet Bey")));
        var boot = await Bootstrap();
        Assert.Equal(0, boot.GetProperty("debts").GetArrayLength());
        Assert.Empty(await CashEntries()); // nakit esası: tahsil edilene kadar gelir yok
        var sale = (await Ok(Get("/api/sales")))[0];
        Assert.Equal("Mehmet Bey", sale.GetProperty("customer").GetString());
        Assert.Equal(id, sale.GetProperty("customerId").GetInt32());
    }

    [Fact]
    public async Task Calisan_VeresiyeYazar_yoksa_403()
    {
        await SetupOwner();
        var pid = await NewProduct(price: 50);
        var id = await NewCustomer("Mehmet Bey");
        var staff = await StaffWith("TahsilatAlir");
        var (code, error) = await Fails(CreditSale(id, pid, 1, staff));
        Assert.Equal(HttpStatusCode.Forbidden, code);
        Assert.Equal("Veresiye satış yetkiniz yok.", error);
    }

    [Fact]
    public async Task Sinir_asiminda_409_ve_sahip_onayla_gecer()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 50, price: 100);
        var id = await NewCustomer("Mehmet Bey", limit: 250, opening: 100);
        var (code, error) = await Fails(CreditSale(id, pid, 2));
        Assert.Equal(HttpStatusCode.Conflict, code);
        Assert.Equal("Bu satışla Mehmet Bey adlı müşterinin borcu 300 ₺ olur; sınır 250 ₺.", error);
        Assert.Equal(100m, Balance(await CustomerRow("Mehmet Bey")));
        await Ok(CreditSale(id, pid, 2, allowOverLimit: true));
        Assert.Equal(300m, Balance(await CustomerRow("Mehmet Bey")));
    }

    [Fact]
    public async Task Yetkisiz_calisan_onay_gonderse_de_gecemez()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 50, price: 100);
        var id = await NewCustomer("Mehmet Bey", limit: 150);
        var staff = await StaffWith("VeresiyeYazar");
        var (code, error) = await Fails(CreditSale(id, pid, 2, staff, allowOverLimit: true));
        Assert.Equal(HttpStatusCode.Conflict, code);
        // Bakiyeyi görme yetkisi olmayan çalışana tutar söylenmez (mesajdan bakiye öğrenilemesin).
        Assert.Equal("Bu satış Mehmet Bey adlı müşterinin borç sınırını aşıyor. Dükkan sahibine danışın.", error);

        var trusted = await StaffWith("VeresiyeYazar", "SinirAsar");
        await Ok(CreditSale(id, pid, 2, trusted, allowOverLimit: true));
    }

    [Fact]
    public async Task Siniri_tam_dolduran_satis_gecer()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 50, price: 100);
        var id = await NewCustomer("Mehmet Bey", limit: 200);
        await Ok(CreditSale(id, pid, 2));
        Assert.Equal(200m, Balance(await CustomerRow("Mehmet Bey")));
    }

    [Fact]
    public async Task Veresiye_iptali_ters_kayit_duser()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 10, price: 50);
        var id = await NewCustomer("Mehmet Bey");
        await Sell(pid, 2, "Veresiye", id);
        var saleId = (await Ok(Get("/api/sales")))[0].GetProperty("id").GetInt32();
        await Ok(Post($"/api/sales/{saleId}/cancel", new { reason = "yanlış" }));
        Assert.Equal(0m, Balance(await CustomerRow("Mehmet Bey")));
        Assert.Equal(10, await Stock(pid));
        var types = (await Ok(Get($"/api/customers/{id}/statement"))).GetProperty("lines").EnumerateArray().Select(l => l.GetProperty("type").GetString()).ToArray();
        Assert.Equal(new[] { "Satis", "SatisIptal" }, types);
    }

    [Fact]
    public async Task Tahsilati_olan_veresiye_satis_iptal_edilebilir()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 10, price: 50);
        var id = await NewCustomer("Mehmet Bey");
        await Sell(pid, 2, "Veresiye", id);
        await Ok(Post($"/api/customers/{id}/payments", new { amount = 40 }));
        var saleId = (await Ok(Get("/api/sales")))[0].GetProperty("id").GetInt32();
        await Ok(Post($"/api/sales/{saleId}/cancel", new { reason = "iade" }));
        Assert.Equal(-40m, Balance(await CustomerRow("Mehmet Bey"))); // ödediği 40 ₺ alacağı olarak kalır
    }

    [Fact]
    public async Task Arsivli_ya_da_baska_dukkanin_musterisine_veresiye_yazilamaz()
    {
        await SetupOwner();
        var pid = await NewProduct(stock: 10, price: 50);
        var gone = await NewCustomer("Eski");
        await Ok(Post($"/api/customers/{gone}/adjustments", new { amount = 10 }));
        await Ok(Post($"/api/customers/{gone}/adjustments", new { amount = -10 }));
        await Ok(Delete($"/api/customers/{gone}")); // hareketi var: arşivlenir
        Assert.Contains("Müşteri bulunamadı", (await Fails(CreditSale(gone, pid, 1))).Error);

        var b = App.Client();
        await Register(b, shopName: "Öbür", email: "b@test.com");
        var other = await NewCustomer("Öbürün Müşterisi", client: b);
        Assert.Contains("Müşteri bulunamadı", (await Fails(CreditSale(other, pid, 1))).Error);
    }

    // ---------------- bildirim ve pano ----------------

    [Fact]
    public async Task Uzun_suredir_odemeyen_icin_bildirim()
    {
        await SetupOwner();
        var id = await NewCustomer("Hasan Usta", opening: 900);
        await NewCustomer("Yeni Borçlu", opening: 100); // bugün açıldı: bildirim yok
        var odedi = await NewCustomer("Ödedi", opening: 100);
        await Ok(Post($"/api/customers/{odedi}/payments", new { amount = 100 })); // bakiye 0: bildirim yok
        await App.Sql($"""UPDATE "CustomerEntries" SET "Date" = "Date" - 45 WHERE "CustomerId" IN ({id}, {odedi})""");

        // Listede de "borçlu olduğu tarih" (son ödeme, yoksa ilk kayıt) gelir; arayüz 30+ gün uyarısını buna göre verir.
        var today = DateOnly.FromDateTime(DateTime.Now);
        Assert.Equal(today.AddDays(-45), DateOnly.Parse((await CustomerRow("Hasan Usta")).GetProperty("owingSince").GetString()!));
        var notes = (await Ok(Get("/api/notifications"))).EnumerateArray().Where(n => n.GetProperty("link").GetString() == "#veresiye").ToArray();
        var note = Assert.Single(notes);
        Assert.Equal($"veresiye-{id}-30", note.GetProperty("key").GetString());
        Assert.Equal("info", note.GetProperty("level").GetString());
        Assert.Equal("Hasan Usta 45 gündür ödeme yapmadı", note.GetProperty("title").GetString());

        var staff = await StaffClient(); // bakiye görmeyen çalışana gösterilmez
        Assert.DoesNotContain((await Ok(staff.GetAsync("/api/notifications"))).EnumerateArray(), n => n.GetProperty("link").GetString() == "#veresiye");
    }

    [Fact]
    public async Task Bootstrap_toplam_veresiye_alacagini_verir()
    {
        await SetupOwner();
        await NewCustomer("A", opening: 300);
        var b = await NewCustomer("B", opening: 100);
        await Ok(Post($"/api/customers/{b}/payments", new { amount = 150 })); // alacaklı müşteri toplamı düşürmez
        Assert.Equal(300m, (await Bootstrap()).GetProperty("customerReceivables").GetDecimal());
        var staff = await StaffClient();
        Assert.Equal(JsonValueKind.Null, (await Ok(staff.GetAsync("/api/bootstrap"))).GetProperty("customerReceivables").ValueKind);
    }

    [Theory]
    [InlineData("0532 123 45 67", "905321234567")]
    [InlineData("5321234567", "905321234567")]
    [InlineData("+90 532 123 4567", "905321234567")]
    [InlineData("123", null)]
    [InlineData("", null)]
    public void WhatsApp_numarasi_bicimlenir(string phone, string? expected) =>
        Assert.Equal(expected, CustomerService.WhatsAppNumber(phone));
}

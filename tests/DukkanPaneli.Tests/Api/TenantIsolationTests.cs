using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>
/// Dükkanlar arası sızıntı testleri. B dükkanı her türden kayıt oluşturur; A dükkanı (varsayılan istemci) bu kayıtları
/// listelerde göremez, Id'sini tahmin etse bile okuyamaz, değiştiremez, silemez, geri alamaz ve kendi kaydına bağlayamaz.
/// </summary>
public class TenantIsolationTests : ApiTestBase
{
    private sealed record ShopB(HttpClient Http, int Product, int Supplier, int Sale, int CreditSale, int Cash, int Debt, int Payment,
        int Event, int Staff, int SaleAudit, int DebtAudit, int Customer, int CustomerPayment);

    /// <summary>B dükkanını kurar ve her türden bir kayıt oluşturur. A dükkanı (Http) da kurulur ama boştur.</summary>
    private async Task<ShopB> Setup()
    {
        await SetupOwner(); // A
        var b = App.Client();
        await Register(b, shopName: "Bakkal B", email: "b@test.com");

        Task<JsonElement> BPost(string url, object body) => Ok(b.PostAsJsonAsync(url, body));
        static int Id(JsonElement r) => r.GetProperty("data").GetProperty("id").GetInt32();

        var supplier = Id(await BPost("/api/suppliers", new { name = "B Toptan", phone = "1" }));
        var product = Id(await BPost("/api/products", new { name = "B-Gizli-Urun", category = "Gizli", unit = "adet", stock = 20, capacity = 50, minStock = 30, cost = 5, price = 9, vatRate = 20, supplierId = supplier }));
        var sale = await BPost("/api/sales", new { paymentType = "Nakit", customer = "B-Musteri", lines = new[] { new { productId = product, quantity = 1m } } });
        var veresiyeci = Id(await BPost("/api/customers", new { name = "B-Veresiyeci", phone = "5551234567", openingBalance = 25 }));
        var credit = await BPost("/api/sales", new { paymentType = "Veresiye", customerId = veresiyeci, lines = new[] { new { productId = product, quantity = 1m } } });
        var cash = Id(await BPost("/api/cash", new { type = "Gider", amount = 77, category = "B-Kira", note = "B-Gizli-Not" }));
        var debt = await BPost("/api/debts", new { kind = "Borc", party = "B-Alacakli", amount = 500 });
        var debtId = Id(debt);
        await BPost($"/api/debts/{debtId}/payments", new { amount = 100 });
        var payment = (await Ok(b.GetAsync("/api/bootstrap"))).GetProperty("debts").EnumerateArray()
            .Single(d => d.GetProperty("id").GetInt32() == debtId).GetProperty("payments")[0].GetProperty("id").GetInt32();
        await BPost("/api/events", new { title = "B-Etkinlik", date = DateTime.Today.ToString("yyyy-MM-dd"), type = "diger" });
        var ev = (await Ok(b.GetAsync("/api/bootstrap"))).GetProperty("events")[0].GetProperty("id").GetInt32();
        var staff = Id(await BPost("/api/users", new { userName = "bkasa", displayName = "B Kasa", role = "Calisan", password = "b-kasa-sifre" }));

        var customerPayment = Id(await BPost($"/api/customers/{veresiyeci}/payments", new { amount = 5 }));

        return new ShopB(b, product, supplier, sale.GetProperty("data").GetProperty("saleId").GetInt32(),
            credit.GetProperty("data").GetProperty("saleId").GetInt32(), cash, debtId, payment, ev, staff,
            AuditId(sale), AuditId(debt), veresiyeci, customerPayment);
    }

    /// <summary>B'nin ürününün stok, borç ve satış durumu (A'nın denemelerinden sonra aynı kalmalı).</summary>
    private static async Task<string> Fingerprint(ShopB b)
    {
        var boot = await Ok(b.Http.GetAsync("/api/bootstrap"));
        var sales = await Ok(b.Http.GetAsync("/api/sales"));
        var users = await Ok(b.Http.GetAsync("/api/users"));
        var customers = await Ok(b.Http.GetAsync("/api/customers"));
        var statement = await Ok(b.Http.GetAsync($"/api/customers/{b.Customer}/statement"));
        var history = await Ok(b.Http.GetAsync("/api/history"));
        return string.Join("|", boot.GetProperty("products"), boot.GetProperty("suppliers"), boot.GetProperty("cash"),
            boot.GetProperty("debts"), boot.GetProperty("events"), boot.GetProperty("settings"), sales, customers, statement,
            users.EnumerateArray().Select(u => $"{u.GetProperty("id")}:{u.GetProperty("displayName")}:{u.GetProperty("isActive")}:{u.GetProperty("role")}"),
            history.GetProperty("items").GetArrayLength());
    }

    [Fact]
    public async Task Liste_ve_panoda_baska_dukkanin_verisi_gorunmez()
    {
        await Setup();
        var all = string.Join("\n", await Task.WhenAll(new[]
        {
            "/api/bootstrap", "/api/notifications", "/api/sales?from=2000-01-01&to=2100-12-31",
            "/api/movements?from=2000-01-01&to=2100-12-31", "/api/history", "/api/users", "/api/reports?from=2000-01-01&to=2100-12-31",
            "/api/customers", "/api/customers?archived=true",
        }.Select(async url => (await Ok(Get(url))).ToString())));

        foreach (var secret in new[] { "B-Gizli-Urun", "B Toptan", "B-Musteri", "B-Veresiyeci", "B-Kira", "B-Gizli-Not", "B-Alacakli", "B-Etkinlik", "bkasa", "Gizli" })
            Assert.DoesNotContain(secret, all);
        var boot = await Bootstrap();
        Assert.Equal(0, boot.GetProperty("products").GetArrayLength());
        Assert.Equal(1, (await Ok(Get("/api/users"))).GetArrayLength()); // yalnız A'nın sahibi
    }

    [Fact]
    public async Task Excel_baska_dukkanin_verisini_icermez()
    {
        await Setup();
        var bytes = await Http.GetByteArrayAsync("/api/reports/excel?from=2000-01-01&to=2100-12-31");
        using var zip = new System.IO.Compression.ZipArchive(new MemoryStream(bytes));
        var text = string.Concat(zip.Entries.Where(e => e.FullName.EndsWith(".xml")).Select(e => new StreamReader(e.Open()).ReadToEnd()));
        Assert.DoesNotContain("B-Musteri", text);
        Assert.DoesNotContain("B-Gizli-Urun", text);
        Assert.DoesNotContain("B-Kira", text);
    }

    [Fact]
    public async Task Id_tahmini_ile_okunamaz()
    {
        var b = await Setup();
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/sales/{b.Sale}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/products/{b.Product}/movements")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/history/{b.SaleAudit}")).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await Get($"/api/customers/{b.Customer}/statement")).StatusCode);
    }

    [Fact]
    public async Task Id_tahmini_ile_degistirilemez_ve_silinemez()
    {
        var b = await Setup();
        var before = await Fingerprint(b);

        var attempts = new (string Name, Func<Task<HttpResponseMessage>> Call)[]
        {
            ("ürün güncelle", () => Put($"/api/products/{b.Product}", new { name = "Ele geçirildi", category = "", unit = "adet", capacity = 50, minStock = 0, cost = 1, price = 1, vatRate = 20 })),
            ("ürün sil", () => Delete($"/api/products/{b.Product}")),
            ("stok girişi", () => Post($"/api/products/{b.Product}/stock-in", new { quantity = 5 })),
            ("stok düzeltme", () => Post($"/api/products/{b.Product}/adjust", new { type = "Fire", quantity = 5 })),
            ("tedarikçi güncelle", () => Put($"/api/suppliers/{b.Supplier}", new { name = "Ele geçirildi" })),
            ("tedarikçi sil", () => Delete($"/api/suppliers/{b.Supplier}")),
            ("satış iptal", () => Post($"/api/sales/{b.Sale}/cancel", new { reason = "x" })),
            ("veresiye iptal", () => Post($"/api/sales/{b.CreditSale}/cancel", new { reason = "x" })),
            ("kasa güncelle", () => Put($"/api/cash/{b.Cash}", new { type = "Gelir", amount = 1, category = "x" })),
            ("kasa sil", () => Delete($"/api/cash/{b.Cash}")),
            ("borç güncelle", () => Put($"/api/debts/{b.Debt}", new { kind = "Alacak", party = "x", amount = 1 })),
            ("borç sil", () => Delete($"/api/debts/{b.Debt}")),
            ("ödeme ekle", () => Post($"/api/debts/{b.Debt}/payments", new { amount = 1 })),
            ("ödeme sil", () => Delete($"/api/debts/{b.Debt}/payments/{b.Payment}")),
            ("etkinlik güncelle", () => Put($"/api/events/{b.Event}", new { title = "x", date = DateTime.Today.ToString("yyyy-MM-dd"), type = "diger" })),
            ("etkinlik sil", () => Delete($"/api/events/{b.Event}")),
            ("kullanıcı güncelle", () => Put($"/api/users/{b.Staff}", new { displayName = "Ele geçirildi", role = "Sahip", isActive = false, newPassword = "ele-gecirildi" })),
            ("satışı geri al", () => Post($"/api/history/{b.SaleAudit}/undo")),
            ("borcu geri al", () => Post($"/api/history/{b.DebtAudit}/undo")),
            ("müşteri güncelle", () => Put($"/api/customers/{b.Customer}", new { name = "Ele geçirildi" })),
            ("müşteri sil", () => Delete($"/api/customers/{b.Customer}")),
            ("tahsilat al", () => Post($"/api/customers/{b.Customer}/payments", new { amount = 1 })),
            ("tahsilat sil", () => Delete($"/api/customers/{b.Customer}/payments/{b.CustomerPayment}")),
            ("düzeltme", () => Post($"/api/customers/{b.Customer}/adjustments", new { amount = 1 })),
            ("veresiye yaz", () => Post("/api/sales", new { paymentType = "Veresiye", customerId = b.Customer, lines = new[] { new { productId = 1, quantity = 1m } } })),
        };
        foreach (var (name, call) in attempts)
        {
            var r = await call();
            Assert.True(r.StatusCode == HttpStatusCode.NotFound, $"{name}: {(int)r.StatusCode} {await r.Content.ReadAsStringAsync()}");
        }

        Assert.Equal(before, await Fingerprint(b));
        await Ok(StaffLogin(App.Client(), (await Ok(b.Http.GetAsync("/api/auth/status"))).GetProperty("shop").GetProperty("code").GetString()!, "bkasa", "b-kasa-sifre"));
    }

    [Fact]
    public async Task Baska_dukkanin_kaydi_kendi_kaydina_baglanamaz()
    {
        var b = await Setup();
        var before = await Fingerprint(b);
        // A, B'nin ürününü satmaya, B'nin tedarikçisini kendi ürününe ya da stok girişine bağlamaya çalışır.
        var sell = await Post("/api/sales", new { paymentType = "Nakit", lines = new[] { new { productId = b.Product, quantity = 1m } } });
        Assert.False(sell.IsSuccessStatusCode, await sell.Content.ReadAsStringAsync());
        var product = await Post("/api/products", new { name = "A Ürün", category = "", unit = "adet", stock = 1, capacity = 10, minStock = 0, cost = 1, price = 2, vatRate = 20, supplierId = b.Supplier });
        Assert.False(product.IsSuccessStatusCode, await product.Content.ReadAsStringAsync());
        var mine = await NewProduct("A Ürün 2");
        var stockIn = await Post($"/api/products/{mine}/stock-in", new { quantity = 1, unitCost = 1, supplierId = b.Supplier, credit = true });
        Assert.False(stockIn.IsSuccessStatusCode, await stockIn.Content.ReadAsStringAsync());
        Assert.Equal(before, await Fingerprint(b));
    }

    [Fact]
    public async Task Tum_veriyi_temizle_diger_dukkana_dokunmaz()
    {
        var b = await Setup();
        var before = await Fingerprint(b);
        await Ok(Post("/api/admin/clear"));
        await Ok(Post("/api/admin/demo")); // örnek veri yükleme de önce temizler
        var after = await Fingerprint(b);
        Assert.Equal(before.Split('|')[..^1], after.Split('|')[..^1]); // geçmiş kaydı sayısı hariç her şey aynı
        Assert.Equal(before.Split('|')[^1], after.Split('|')[^1]);
    }

    [Fact]
    public async Task Ayarlar_diger_dukkani_etkilemez()
    {
        var b = await Setup();
        await Ok(Put("/api/settings", new { shopName = "A Yeni Ad", defaultVatRate = 1 }));
        var settings = (await Ok(b.Http.GetAsync("/api/bootstrap"))).GetProperty("settings");
        Assert.Equal("Bakkal B", settings.GetProperty("shopName").GetString());
        Assert.Equal(20m, settings.GetProperty("defaultVatRate").GetDecimal());
    }
}

using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>Çalışanlar sayfası: kullanıcı başına satış özeti ve son giriş.</summary>
public class StaffTests : ApiTestBase
{
    private async Task<JsonElement> UserRow(string userName) =>
        (await Ok(Get("/api/users"))).EnumerateArray().Single(u => u.GetProperty("userName").GetString() == userName);

    private static (int Count, decimal Total) Stats(JsonElement user, string period) =>
        (user.GetProperty(period).GetProperty("count").GetInt32(), user.GetProperty(period).GetProperty("total").GetDecimal());

    [Fact]
    public async Task Satislar_kullaniciya_gore_sayilir_iptaller_haric()
    {
        await SetupOwner();
        var productId = await NewProduct(stock: 20, price: 100);
        var staff = await StaffClient();

        await Ok(staff.PostAsJsonAsync("/api/sales", new { paymentType = "Nakit", lines = new[] { new { productId, quantity = 2 } } }));
        var second = await Ok(staff.PostAsJsonAsync("/api/sales", new { paymentType = "Kart", lines = new[] { new { productId, quantity = 1 } } }));
        await Sell(productId, 3); // sahibin satışı

        // Çalışanın ikinci satışını sahip iptal ediyor: istatistikten düşmeli.
        var cancelledId = second.GetProperty("data").GetProperty("saleId").GetInt32();
        await Ok(Post($"/api/sales/{cancelledId}/cancel", new { reason = "yanlış" }));

        var kasa = await UserRow("kasa");
        Assert.Equal((1, 200m), Stats(kasa, "today"));
        Assert.Equal((1, 200m), Stats(kasa, "month"));
        Assert.NotEqual(JsonValueKind.Null, kasa.GetProperty("lastLoginAt").ValueKind);
        Assert.NotEqual(JsonValueKind.Null, kasa.GetProperty("lastSaleAt").ValueKind);

        var sahip = await UserRow("sahip");
        Assert.Equal((1, 300m), Stats(sahip, "today"));
    }

    [Fact]
    public async Task Ad_degisince_satislar_ayni_kullanicida_kalir()
    {
        await SetupOwner();
        var productId = await NewProduct(price: 50);
        var staff = await StaffClient();
        await Ok(staff.PostAsJsonAsync("/api/sales", new { paymentType = "Nakit", lines = new[] { new { productId, quantity = 1 } } }));

        var id = (await UserRow("kasa")).GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{id}", new { displayName = "Yeni Ad", role = "Calisan", isActive = true }));

        var kasa = await UserRow("kasa");
        Assert.Equal("Yeni Ad", kasa.GetProperty("displayName").GetString());
        Assert.Equal((1, 50m), Stats(kasa, "month"));
    }

    [Fact]
    public async Task Hic_giris_yapmamis_kullanicinin_son_girisi_bostur()
    {
        await SetupOwner();
        await Ok(Post("/api/users", new { userName = "yeni", displayName = "Yeni", role = "Calisan", password = "yeni-sifre-1" }));
        var u = await UserRow("yeni");
        Assert.Equal(JsonValueKind.Null, u.GetProperty("lastLoginAt").ValueKind);
        Assert.Equal((0, 0m), Stats(u, "month"));
    }

    [Fact]
    public async Task Calisan_kullanici_listesini_goremez()
    {
        await SetupOwner();
        var staff = await StaffClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/users")).StatusCode);
    }

    private static string[] Perms(JsonElement e) => e.GetProperty("permissions").EnumerateArray().Select(x => x.GetString()!).ToArray();

    [Fact]
    public async Task Yeni_calisan_varsayilan_yetkilerle_gelir()
    {
        await SetupOwner();
        await StaffClient();
        Assert.Equal(new[] { "VeresiyeYazar", "TahsilatAlir" }, Perms(await UserRow("kasa")));
    }

    [Fact]
    public async Task Yetki_degisince_acik_oturum_kapanir()
    {
        await SetupOwner();
        var staff = await StaffClient();
        var id = (await UserRow("kasa")).GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{id}", new { displayName = "Kasa", role = "Calisan", isActive = true, permissions = new[] { "BakiyeGorur", "SinirAsar" } }));
        Assert.Equal(new[] { "BakiyeGorur", "SinirAsar" }, Perms(await UserRow("kasa")));
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.GetAsync("/api/bootstrap")).StatusCode);
    }

    [Fact]
    public async Task Ayni_yetkilerle_kaydetmek_oturumu_kapatmaz()
    {
        await SetupOwner();
        var staff = await StaffClient();
        var id = (await UserRow("kasa")).GetProperty("id").GetInt32();
        await Ok(Put($"/api/users/{id}", new { displayName = "Kasa 2", role = "Calisan", isActive = true, permissions = new[] { "VeresiyeYazar", "TahsilatAlir" } }));
        await Ok(staff.GetAsync("/api/bootstrap"));
    }

    [Fact]
    public async Task Bootstrap_me_yetkileri_icerir()
    {
        await SetupOwner();
        var staff = await StaffClient();
        Assert.Equal(new[] { "VeresiyeYazar", "TahsilatAlir" }, Perms((await Ok(staff.GetAsync("/api/bootstrap"))).GetProperty("me")));
    }

    [Fact]
    public async Task Yetkisi_cerezdekinden_farkli_olan_oturum_duser()
    {
        // Yetki, oturum açıldıktan sonra damga yenilenmeden değişirse (ör. eski sürümden kalan çerez, migration) eski
        // yetkiyle devam edilmemeli: oturum kapanır, yeniden girişte doğru yetkiler yüklenir.
        await SetupOwner();
        var staff = await StaffClient();
        await App.Sql("""UPDATE "Users" SET "Permissions" = 'ViewCustomerBalances' WHERE "UserName" = 'kasa'""");
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.GetAsync("/api/bootstrap")).StatusCode);
    }
}

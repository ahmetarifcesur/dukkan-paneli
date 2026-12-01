using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DukkanPaneli.Api.Infrastructure;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>
/// Platform yöneticisi (sitenin sahibi): bütün dükkanları görür, deneme süresini uzatır, aboneliği açıp kapatır.
/// Yetki yalnızca sunucu komutuyla verilir (`platform-admin e-posta`): e-postayı önce kaydettiren yabancı yönetici olamasın.
/// </summary>
public class PlatformTests : ApiTestBase
{
    private HttpClient _admin = null!;

    /// <summary>A (varsayılan istemci, sıradan sahip) ve yöneticinin kendi dükkanını kurar.</summary>
    private async Task Setup()
    {
        await SetupOwner(demo: true);
        _admin = App.Client();
        await Register(_admin, shopName: "Yönetici Dükkanı", email: "admin@test.com");
        Assert.Equal(0, await Commands.RunAsync(App.Services, ["platform-admin", "ADMIN@test.com"], TextWriter.Null));
    }

    private async Task<JsonElement> ShopRow(string code) =>
        (await Ok(_admin.GetAsync("/api/platform/shops"))).EnumerateArray().Single(s => s.GetProperty("code").GetString() == code);

    [Fact]
    public async Task Platform_yoneticisi_tum_dukkanlari_gorur()
    {
        await Setup();
        Assert.True((await Ok(_admin.GetAsync("/api/auth/status"))).GetProperty("isPlatformAdmin").GetBoolean());
        Assert.False((await Ok(Get("/api/auth/status"))).GetProperty("isPlatformAdmin").GetBoolean());

        var shops = await Ok(_admin.GetAsync("/api/platform/shops"));
        Assert.Equal(2, shops.GetArrayLength());
        var a = await ShopRow(ShopCode);
        Assert.Equal("Test Dükkan", a.GetProperty("name").GetString());
        Assert.Equal(OwnerEmail, a.GetProperty("ownerEmail").GetString());
        Assert.Equal(1, a.GetProperty("userCount").GetInt32());
        Assert.True(a.GetProperty("isOpen").GetBoolean());
        Assert.NotEqual(JsonValueKind.Null, a.GetProperty("lastActivityAt").ValueKind); // örnek veri yüklendi
    }

    [Fact]
    public async Task Deneme_uzatilir_ve_abonelik_acilip_kapanir()
    {
        await Setup();
        var id = (await ShopRow(ShopCode)).GetProperty("id").GetInt32();
        var before = (await ShopRow(ShopCode)).GetProperty("trialEndsAt").GetDateTime();

        await Ok(_admin.PostAsJsonAsync($"/api/platform/shops/{id}/extend-trial", new { days = 7 }));
        Assert.Equal(before.AddDays(7), (await ShopRow(ShopCode)).GetProperty("trialEndsAt").GetDateTime(), TimeSpan.FromSeconds(1));
        Assert.Equal(HttpStatusCode.BadRequest, (await Fails(_admin.PostAsJsonAsync($"/api/platform/shops/{id}/extend-trial", new { days = 0 }))).Code);

        // Aboneliği kapat: dükkan salt okunur olur.
        await Ok(_admin.PostAsJsonAsync($"/api/platform/shops/{id}/subscription", new { until = (DateTime?)null }));
        Assert.False((await ShopRow(ShopCode)).GetProperty("isOpen").GetBoolean());
        var (code, error) = await Fails(Post("/api/cash", new { type = "Gelir", amount = 5 }));
        Assert.Equal(HttpStatusCode.PaymentRequired, code);
        Assert.StartsWith("Aboneliğiniz bitti.", error);

        // Aboneliği 30 gün aç: dükkan yeniden yazılabilir.
        var until = DateTime.UtcNow.AddDays(30);
        await Ok(_admin.PostAsJsonAsync($"/api/platform/shops/{id}/subscription", new { until }));
        Assert.True((await ShopRow(ShopCode)).GetProperty("isOpen").GetBoolean());
        await Ok(Post("/api/cash", new { type = "Gelir", amount = 5 }));

        Assert.Equal(HttpStatusCode.BadRequest, (await Fails(_admin.PostAsJsonAsync($"/api/platform/shops/{id}/subscription", new { until = DateTime.UtcNow.AddDays(-1) }))).Code);
        Assert.Equal(HttpStatusCode.NotFound, (await Fails(_admin.PostAsJsonAsync("/api/platform/shops/999999/extend-trial", new { days = 7 }))).Code);
    }

    [Fact]
    public async Task Siradan_sahip_platform_uc_noktalarina_erisemez()
    {
        await Setup();
        var id = (await ShopRow(ShopCode)).GetProperty("id").GetInt32();
        Assert.Equal(HttpStatusCode.Forbidden, (await Get("/api/platform/shops")).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post($"/api/platform/shops/{id}/extend-trial", new { days = 365 })).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await Post($"/api/platform/shops/{id}/subscription", new { until = DateTime.UtcNow.AddYears(5) })).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await App.Client().GetAsync("/api/platform/shops")).StatusCode);
    }

    [Fact]
    public async Task Yetki_kayitla_degil_sunucu_komutuyla_verilir_ve_geri_alinir()
    {
        await SetupOwner();
        var other = App.Client();
        await Register(other, shopName: "Yabancı", email: "admin@test.com");
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/platform/shops")).StatusCode); // kayıt tek başına yetmez

        Assert.Equal(0, await Commands.RunAsync(App.Services, ["platform-admin", "admin@test.com"], TextWriter.Null));
        await Ok(other.GetAsync("/api/platform/shops")); // yeniden giriş gerekmez
        Assert.Equal(0, await Commands.RunAsync(App.Services, ["platform-admin", "admin@test.com", "--remove"], TextWriter.Null));
        Assert.Equal(HttpStatusCode.Forbidden, (await other.GetAsync("/api/platform/shops")).StatusCode);
        Assert.Equal(1, await Commands.RunAsync(App.Services, ["platform-admin", "yok@test.com"], TextWriter.Null));
    }

    [Fact]
    public async Task Calisan_erisemez()
    {
        await Setup();
        var staff = await StaffClient();
        Assert.Equal(HttpStatusCode.Forbidden, (await staff.GetAsync("/api/platform/shops")).StatusCode);
    }
}

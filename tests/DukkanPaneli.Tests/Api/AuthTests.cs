using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

public class AuthTests : ApiTestBase
{
    [Fact]
    public async Task Kayit_dukkan_acar_ve_14_gun_deneme_baslatir()
    {
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fails(Get("/api/bootstrap"))).Code);
        await SetupOwner();

        var status = await Ok(Get("/api/auth/status"));
        var shop = status.GetProperty("shop");
        Assert.Equal("Test Dükkan", shop.GetProperty("name").GetString());
        Assert.Equal("test-dukkan", shop.GetProperty("code").GetString());
        var trialEnds = shop.GetProperty("trialEndsAt").GetDateTime().ToUniversalTime();
        Assert.InRange(trialEnds, DateTime.UtcNow.AddDays(14).AddMinutes(-5), DateTime.UtcNow.AddDays(14).AddMinutes(5));
        Assert.False(shop.GetProperty("readOnly").GetBoolean());

        var me = status.GetProperty("user");
        Assert.Equal("Sahip", me.GetProperty("role").GetString());
        Assert.Equal(OwnerEmail, me.GetProperty("email").GetString());
        Assert.Equal("Test Dükkan", (await Bootstrap()).GetProperty("settings").GetProperty("shopName").GetString());
    }

    [Fact]
    public async Task Ayni_eposta_buyuk_harfle_ikinci_kez_kayit_olamaz()
    {
        await SetupOwner();
        var other = App.Client();
        var (code, error) = await Fails(other.PostAsJsonAsync("/api/auth/register",
            new { shopName = "Başka", displayName = "Veli", email = "  SAHIP@Test.com ", password = "baska-sifre-1" }));
        Assert.Equal(HttpStatusCode.Conflict, code);
        Assert.Equal("Bu e-posta ile zaten bir hesap var.", error);
    }

    [Fact]
    public async Task Kayitta_eksik_ya_da_hatali_bilgi_reddedilir()
    {
        Assert.Contains("e-posta", (await Fails(Post("/api/auth/register", new { shopName = "A", displayName = "B", email = "olmaz", password = "12345678" }))).Error);
        Assert.Contains("8 karakter", (await Fails(Post("/api/auth/register", new { shopName = "A", displayName = "B", email = "a@b.com", password = "kisa" }))).Error);
        Assert.Contains("Dükkan adı", (await Fails(Post("/api/auth/register", new { shopName = " ", displayName = "B", email = "a@b.com", password = "12345678" }))).Error);
    }

    [Fact]
    public async Task Sahip_eposta_ile_calisan_dukkan_kodu_ile_girer()
    {
        await SetupOwner();
        await Ok(Post("/api/users", new { userName = "calisan1", displayName = "Ayşe", role = "Calisan", password = "calisan-sifre" }));
        await Ok(Post("/api/auth/logout"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Fails(StaffLogin(Http, ShopCode, "calisan1", "yanlis-sifre"))).Code);
        await Ok(StaffLogin(Http, ShopCode.ToUpperInvariant(), "calisan1", "calisan-sifre"));
        var boot = await Bootstrap();
        Assert.Equal(JsonValueKind.Null, boot.GetProperty("cash").ValueKind); // çalışan finansı görmez
        Assert.Equal(HttpStatusCode.Forbidden, (await Fails(Get("/api/history"))).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Fails(Get("/api/reports"))).Code);
        Assert.Equal(HttpStatusCode.Forbidden, (await Fails(Post("/api/cash", new { type = "Gelir", amount = 5 }))).Code);
        await Ok(Post("/api/auth/logout"));

        await Ok(OwnerLogin(Http, email: "Sahip@Test.com"));
        await Ok(Get("/api/reports"));
        await Ok(Post("/api/auth/logout"));
        await Ok(StaffLogin(Http, ShopCode, "sahip", OwnerPassword)); // sahip de kod + kullanıcı adıyla girebilir
    }

    [Fact]
    public async Task Iki_dukkanda_ayni_kullanici_adi_kendi_kodu_ile_girer()
    {
        await SetupOwner();
        await Ok(Post("/api/users", new { userName = "kasa", displayName = "A Kasa", role = "Calisan", password = "a-kasa-sifre" }));

        var b = App.Client();
        var bCode = await Register(b, shopName: "Öbür Dükkan", email: "b@test.com");
        await Ok(b.PostAsJsonAsync("/api/users", new { userName = "kasa", displayName = "B Kasa", role = "Calisan", password = "b-kasa-sifre" }));

        var c = App.Client();
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fails(StaffLogin(c, ShopCode, "kasa", "b-kasa-sifre"))).Code);
        Assert.Equal(HttpStatusCode.Unauthorized, (await Fails(StaffLogin(c, bCode, "kasa", "a-kasa-sifre"))).Code);
        await Ok(StaffLogin(c, bCode, "kasa", "b-kasa-sifre"));
        Assert.Equal("B Kasa", (await Ok(c.GetAsync("/api/bootstrap"))).GetProperty("me").GetProperty("displayName").GetString());
    }

    [Fact]
    public async Task Ayni_adli_ikinci_dukkan_farkli_kod_alir()
    {
        await SetupOwner();
        Assert.Equal("test-dukkan-2", await Register(App.Client(), email: "iki@test.com"));
        Assert.Equal("test-dukkan-3", await Register(App.Client(), email: "uc@test.com"));
    }

    [Fact]
    public async Task Yanlis_bilgide_hangi_alanin_yanlis_oldugu_soylenmez()
    {
        await SetupOwner();
        await Ok(Post("/api/auth/logout"));
        var noUser = await Fails(OwnerLogin(Http, email: "yok@test.com"));
        var badPass = await Fails(OwnerLogin(Http, password: "yanlis-sifre"));
        var badCode = await Fails(StaffLogin(Http, "yok-boyle-dukkan", "sahip", OwnerPassword));
        Assert.Equal(HttpStatusCode.Unauthorized, noUser.Code);
        Assert.Equal(noUser.Error, badPass.Error);
        Assert.Equal(noUser.Error, badCode.Error);
    }

    [Fact]
    public async Task Ozel_baslik_olmadan_degisiklik_reddedilir()
    {
        await SetupOwner();
        var raw = App.CreateClient(); // X-Requested-With başlığı yok (başka bir siteden gelen form gibi)
        var r = await raw.PostAsJsonAsync("/api/auth/login", new { email = OwnerEmail, password = OwnerPassword });
        Assert.Equal(HttpStatusCode.BadRequest, r.StatusCode);
    }

    [Fact]
    public async Task Devre_disi_birakilan_kullanicinin_oturumu_hemen_kapanir()
    {
        await SetupOwner();
        var u = await Ok(Post("/api/users", new { userName = "gecici", displayName = "Geçici", role = "Calisan", password = "gecici-sifre" }));
        var uid = u.GetProperty("data").GetProperty("id").GetInt32();

        var staff = App.Client();
        await Ok(StaffLogin(staff, ShopCode, "gecici", "gecici-sifre"));
        await Ok(staff.GetAsync("/api/bootstrap"));

        await Ok(Put($"/api/users/{uid}", new { displayName = "Geçici", role = "Calisan", isActive = false }));
        Assert.Equal(HttpStatusCode.Unauthorized, (await staff.GetAsync("/api/bootstrap")).StatusCode);
    }

    [Fact]
    public async Task Son_sahip_calisana_cevrilemez()
    {
        await SetupOwner();
        var me = (await Bootstrap()).GetProperty("me").GetProperty("id").GetInt32();
        var (_, err) = await Fails(Put($"/api/users/{me}", new { displayName = "Ahmet", role = "Calisan", isActive = true }));
        Assert.Contains("en az bir aktif sahip", err, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task Sifre_degisince_eski_sifreyle_giris_yapilamaz()
    {
        await SetupOwner();
        Assert.Contains("Mevcut şifre hatalı", (await Fails(Post("/api/auth/change-password", new { current = "yanlis", next = "yeni-sifre-2" }))).Error);
        await Ok(Post("/api/auth/change-password", new { current = OwnerPassword, next = "yeni-sifre-2" }));
        await Ok(Post("/api/auth/logout"));

        Assert.Equal(HttpStatusCode.Unauthorized, (await Fails(OwnerLogin(Http))).Code);
        await Ok(OwnerLogin(Http, password: "yeni-sifre-2"));
    }

    [Fact]
    public async Task Dukkan_adi_ayarlardan_degisir()
    {
        await SetupOwner();
        await Ok(Put("/api/settings", new { shopName = "Yeni Ad", defaultVatRate = 10 }));
        var settings = (await Bootstrap()).GetProperty("settings");
        Assert.Equal("Yeni Ad", settings.GetProperty("shopName").GetString());
        Assert.Equal(10m, settings.GetProperty("defaultVatRate").GetDecimal());
        Assert.Equal(ShopCode, (await Ok(Get("/api/auth/status"))).GetProperty("shop").GetProperty("code").GetString()); // kod değişmez
    }
}

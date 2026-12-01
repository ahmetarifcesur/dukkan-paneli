using System.Net;
using System.Text.RegularExpressions;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>"Şifremi unuttum": e-postaya tek kullanımlık, 1 saat geçerli bağlantı.</summary>
public partial class PasswordResetTests : ApiTestBase
{
    private const string SameAnswer = "E-posta adresi kayıtlıysa şifre sıfırlama bağlantısı gönderildi.";

    [GeneratedRegex(@"#sifre-sifirla\?token=([A-Za-z0-9_-]+)")]
    private static partial Regex TokenPattern();

    private async Task<string> RequestToken(string email = OwnerEmail)
    {
        var before = App.Emails.Sent.Count;
        var r = await Ok(Post("/api/auth/forgot-password", new { email }));
        Assert.Equal(SameAnswer, r.GetProperty("message").GetString());
        var mail = await App.Emails.WaitForAsync(before + 1);
        Assert.Equal(OwnerEmail, mail.To);
        Assert.Contains("http://localhost/#sifre-sifirla?token=", mail.Body);
        return TokenPattern().Match(mail.Body).Groups[1].Value;
    }

    [Fact]
    public async Task Kayitli_eposta_icin_baglanti_gider_ve_sifre_degisir()
    {
        await SetupOwner();
        var other = App.Client();
        await Ok(OwnerLogin(other)); // başka bir cihazda açık oturum

        var token = await RequestToken("  Sahip@TEST.com ");
        await Ok(Post("/api/auth/reset-password", new { token, password = "yepyeni-sifre" }));

        Assert.Equal(HttpStatusCode.Unauthorized, (await other.GetAsync("/api/bootstrap")).StatusCode); // açık oturumlar düştü
        Assert.Equal(HttpStatusCode.Unauthorized, (await OwnerLogin(App.Client())).StatusCode);
        await Ok(OwnerLogin(App.Client(), password: "yepyeni-sifre"));
    }

    [Fact]
    public async Task Kayitsiz_eposta_ayni_yaniti_alir_ve_eposta_gitmez()
    {
        await SetupOwner();
        var r = await Ok(Post("/api/auth/forgot-password", new { email = "kimse@yok.com" }));
        Assert.Equal(SameAnswer, r.GetProperty("message").GetString());
        await Task.Delay(500);
        Assert.Empty(App.Emails.Sent);
    }

    [Fact]
    public async Task Eposta_gonderilemese_de_ayni_yanit_doner()
    {
        await SetupOwner();
        App.Emails.Fail = true;
        var r = await Ok(Post("/api/auth/forgot-password", new { email = OwnerEmail }));
        Assert.Equal(SameAnswer, r.GetProperty("message").GetString());
    }

    [Fact]
    public async Task Baglanti_tek_kullanimlik()
    {
        await SetupOwner();
        var token = await RequestToken();
        await Ok(Post("/api/auth/reset-password", new { token, password = "yepyeni-sifre" }));
        var (code, error) = await Fails(Post("/api/auth/reset-password", new { token, password = "baska-sifre-1" }));
        Assert.Equal(HttpStatusCode.BadRequest, code);
        Assert.Contains("geçersiz ya da süresi dolmuş", error);
    }

    [Fact]
    public async Task Yeni_istek_eski_baglantiyi_gecersiz_kilar()
    {
        await SetupOwner();
        var first = await RequestToken();
        var second = await RequestToken();
        await Fails(Post("/api/auth/reset-password", new { token = first, password = "yepyeni-sifre" }));
        await Ok(Post("/api/auth/reset-password", new { token = second, password = "yepyeni-sifre" }));
    }

    [Fact]
    public async Task Suresi_gecmis_baglanti_reddedilir()
    {
        await SetupOwner();
        var token = await RequestToken();
        await App.Sql("""UPDATE "PasswordResetTokens" SET "ExpiresAt" = now() - interval '1 minute'""");
        Assert.Contains("süresi dolmuş", (await Fails(Post("/api/auth/reset-password", new { token, password = "yepyeni-sifre" }))).Error);
    }

    [Fact]
    public async Task Kisa_sifre_reddedilir_ve_baglanti_harcanmaz()
    {
        await SetupOwner();
        var token = await RequestToken();
        Assert.Contains("8 karakter", (await Fails(Post("/api/auth/reset-password", new { token, password = "kisa" }))).Error);
        await Ok(Post("/api/auth/reset-password", new { token, password = "yepyeni-sifre" }));
    }

    [Fact]
    public async Task Bagli_token_baska_kullaniciya_ait_olamaz_rastgele_token_reddedilir()
    {
        await SetupOwner();
        Assert.Equal(HttpStatusCode.BadRequest, (await Fails(Post("/api/auth/reset-password", new { token = "uydurma-token", password = "yepyeni-sifre" }))).Code);
    }
}

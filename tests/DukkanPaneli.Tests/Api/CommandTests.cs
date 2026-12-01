using System.Net;
using System.Net.Http.Json;
using DukkanPaneli.Api.Infrastructure;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>Sunucu komutları (şifre sıfırlama).</summary>
public sealed class CommandTests : ApiTestBase
{
    private async Task<(int Code, string Output)> Run(params string[] args)
    {
        var output = new StringWriter();
        var code = await Commands.RunAsync(App.Services, args, output);
        return (code, output.ToString());
    }

    private async Task<HttpStatusCode> Login(string password)
    {
        var c = App.Client();
        return (await OwnerLogin(c, password: password)).StatusCode;
    }

    [Fact]
    public async Task Sifre_sifirlama_gecici_sifre_verir_ve_eski_oturumlari_kapatir()
    {
        await SetupOwner();
        var (code, output) = await Run("reset-password", "SAHIP@test.com");
        Assert.Equal(0, code);
        var temp = output.Split(": ")[1].Split(Environment.NewLine)[0].Trim();
        Assert.Equal(12, temp.Length);

        Assert.Equal(HttpStatusCode.Unauthorized, (await Get("/api/bootstrap")).StatusCode); // eski oturum düştü
        Assert.Equal(HttpStatusCode.Unauthorized, await Login("gizli-sifre-1"));
        Assert.Equal(HttpStatusCode.OK, await Login(temp));
    }

    [Fact]
    public async Task Olmayan_kullanici_icin_sifirlama_hata_verir()
    {
        await SetupOwner();
        var (code, output) = await Run("reset-password", "yok@boyle.biri");
        Assert.Equal(1, code);
        Assert.Contains("bulunamadı", output);
    }

    [Fact]
    public async Task Calisan_sifresi_dukkan_kodu_ile_sifirlanir()
    {
        await SetupOwner();
        await StaffClient("kasa", "kasa-sifre-1");
        var (code, output) = await Run("reset-password", ShopCode, "KASA");
        Assert.Equal(0, code);
        var temp = output.Split(": ")[1].Split(Environment.NewLine)[0].Trim();
        Assert.Equal(HttpStatusCode.OK, (await StaffLogin(App.Client(), ShopCode, "kasa", temp)).StatusCode);
    }

    [Fact]
    public void Komut_olmayan_argumanlar_web_sunucusunu_baslatir()
    {
        Assert.False(Commands.IsCommand([]));
        Assert.False(Commands.IsCommand(["--urls", "http://localhost:5080"]));
        Assert.True(Commands.IsCommand(["reset-password", "sahip"]));
        Assert.False(Commands.IsCommand(["backup"])); // yedek artık sunucu düzeyinde (pg_dump), bkz. docs/YEDEKLEME.md
    }
}

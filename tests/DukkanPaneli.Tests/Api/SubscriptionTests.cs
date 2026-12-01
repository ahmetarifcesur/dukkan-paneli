using System.Net;
using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

/// <summary>Deneme/abonelik bitince veriler silinmez; panel salt okunur olur, dışa aktarma açık kalır.</summary>
public class SubscriptionTests : ApiTestBase
{
    private Task EndTrial() => App.Sql("""UPDATE "Shops" SET "TrialEndsAt" = now() - interval '1 minute', "SubscriptionEndsAt" = NULL""");

    [Fact]
    public async Task Suresi_biten_dukkan_degisiklik_yapamaz()
    {
        await SetupOwner();
        var pid = await NewProduct();
        await EndTrial();

        var (code, error) = await Fails(Post("/api/products", new { name = "Yeni", unit = "adet", capacity = 10, price = 1, vatRate = 20 }));
        Assert.Equal(HttpStatusCode.PaymentRequired, code);
        Assert.Equal("Deneme süreniz bitti. Verileriniz duruyor; görüntüleyebilir ve Excel'e aktarabilirsiniz. Devam etmek için aboneliği başlatın.", error);
        Assert.Equal(HttpStatusCode.PaymentRequired, (await Fails(Post("/api/sales", new { paymentType = "Nakit", lines = new[] { new { productId = pid, quantity = 1m } } }))).Code);
        Assert.Equal(HttpStatusCode.PaymentRequired, (await Fails(Delete($"/api/products/{pid}"))).Code);
        Assert.Equal(10, await Stock(pid)); // veri duruyor
    }

    [Fact]
    public async Task Salt_okunur_dukkan_okuyabilir_ve_disa_aktarabilir()
    {
        await SetupOwner(demo: true);
        await EndTrial();

        var status = await Ok(Get("/api/auth/status"));
        Assert.True(status.GetProperty("shop").GetProperty("readOnly").GetBoolean());
        Assert.True((await Bootstrap()).GetProperty("shop").GetProperty("readOnly").GetBoolean());
        await Ok(Get("/api/reports"));
        Assert.True((await Http.GetAsync("/api/reports/excel")).IsSuccessStatusCode);
        await Ok(Get("/api/history"));

        await Ok(Post("/api/auth/change-password", new { current = OwnerPassword, next = "yeni-sifre-2" }));
        await Ok(Post("/api/auth/logout"));
        await Ok(OwnerLogin(Http, password: "yeni-sifre-2"));
    }

    [Fact]
    public async Task Abonelik_bitince_mesaj_aboneligi_soyler_ve_acilinca_yazilabilir()
    {
        await SetupOwner();
        await App.Sql("""UPDATE "Shops" SET "TrialEndsAt" = now() - interval '40 days', "SubscriptionEndsAt" = now() - interval '1 day'""");
        Assert.StartsWith("Aboneliğiniz bitti.", (await Fails(Post("/api/cash", new { type = "Gelir", amount = 5 }))).Error);

        await App.Sql("""UPDATE "Shops" SET "SubscriptionEndsAt" = now() + interval '30 days'""");
        await Ok(Post("/api/cash", new { type = "Gelir", amount = 5 }));
        Assert.False((await Bootstrap()).GetProperty("shop").GetProperty("readOnly").GetBoolean());
    }

    [Fact]
    public async Task Calisan_da_salt_okunur_olur()
    {
        await SetupOwner();
        var pid = await NewProduct();
        var staff = await StaffClient();
        await EndTrial();
        var r = await staff.PostAsync($"/api/products/{pid}/stock-in", System.Net.Http.Json.JsonContent.Create(new { quantity = 1 }));
        Assert.Equal(HttpStatusCode.PaymentRequired, r.StatusCode);
    }
}

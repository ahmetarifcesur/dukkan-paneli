using DukkanPaneli.Tests.Support;

namespace DukkanPaneli.Tests.Api;

public class FinanceTests : ApiTestBase
{
    [Fact]
    public async Task Gider_kdv_payi_hesaplanir()
    {
        await SetupOwner();
        await Ok(Post("/api/cash", new { type = "Gider", amount = 120m, vatRate = 20m, category = "Elektrik" }));
        var entry = (await CashEntries()).Single();
        Assert.Equal(20, entry.GetProperty("vatAmount").GetDecimal()); // 120 × 20 / 120
        Assert.False(entry.GetProperty("linked").GetBoolean());
    }

    [Fact]
    public async Task Elle_borc_kismi_odeme_ve_dogrulamalar()
    {
        await SetupOwner();
        Assert.Contains("Ödenmiş kısım", (await Fails(Post("/api/debts", new { kind = "Borc", party = "Banka", amount = 100m, openingPaid = 150m }))).Error);

        var created = await Ok(Post("/api/debts", new { kind = "Borc", party = "Banka", amount = 1000m, openingPaid = 200m }));
        var id = created.GetProperty("data").GetProperty("id").GetInt32();
        await Ok(Post($"/api/debts/{id}/payments", new { amount = 300m }));

        var debt = await FirstDebt();
        Assert.Equal(500, debt.GetProperty("paid").GetDecimal());
        Assert.Equal(500, debt.GetProperty("remaining").GetDecimal());
        Assert.Equal("Gider", (await CashEntries()).Single().GetProperty("type").GetString());
        Assert.Contains("ödemeleri var", (await Fails(Delete($"/api/debts/{id}"))).Error);
    }
}

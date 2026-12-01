using System.Globalization;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Admin;

public sealed record SettingsRequest(string? ShopName, decimal? DefaultVatRate);

/// <summary>
/// Ayarlar, örnek veri ve veri temizleme. Veritabanı yedeği sunucu düzeyindedir (pg_dump, bkz. docs/YEDEKLEME.md);
/// dükkan sahibi kendi verisini Excel'e aktararak indirir (bkz. Reports).
/// </summary>
public sealed class AdminService(AppDb db, DemoDataService demo)
{
    public async Task<OpResult> UpdateSettingsAsync(Actor actor, SettingsRequest r)
    {
        var name = Input.Clean(r.ShopName, 60);
        if (name.Length == 0) return OpResult.Fail("Dükkan adı boş olamaz.");
        if (r.DefaultVatRate is < 0 or > 100) return OpResult.Fail("KDV oranı 0-100 arasında olmalı.");

        (await db.CurrentShopAsync()).Name = name;
        if (r.DefaultVatRate is { } vat) await SetAsync(Setting.DefaultVatRate, vat.ToString(CultureInfo.InvariantCulture));
        var log = await db.SaveAuditedAsync(actor, "settings.update", () => $"Ayarlar güncellendi: {name}");
        return OpResult.Ok(log);
    }

    public async Task<OpResult> LoadDemoAsync(Actor actor) => OpResult.Ok(await demo.LoadAsync(actor));

    public async Task<OpResult> ClearAllAsync(Actor actor)
    {
        await demo.ClearAsync();
        var log = await db.SaveAuditedAsync(actor, "data.clear", () => "Tüm işletme verileri silindi", undoable: false);
        return OpResult.Ok(log);
    }

    private async Task SetAsync(string key, string value)
    {
        var s = await db.Settings.FirstOrDefaultAsync(x => x.Key == key);
        if (s is null) db.Settings.Add(new Setting { Key = key, Value = value });
        else s.Value = value;
    }
}

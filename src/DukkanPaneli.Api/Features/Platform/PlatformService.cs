using System.Security.Claims;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Platform;

/// <summary>
/// Platform yöneticisi mi? Kullanıcının <see cref="User.IsPlatformAdmin"/> bayrağına her istekte veritabanından bakılır;
/// bayrak sunucu komutuyla kaldırılınca yetki yeniden giriş gerekmeden düşer.
/// </summary>
public sealed class PlatformAdmins(AppDb db)
{
    public async Task<bool> IsAdminAsync(ClaimsPrincipal user) =>
        int.TryParse(user.FindFirstValue(ClaimTypes.NameIdentifier), out var id) &&
        await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Id == id && u.IsActive && u.IsPlatformAdmin);
}

/// <summary>
/// Sitenin sahibi için: bütün dükkanları listeler, deneme süresini uzatır, aboneliği elle açar/kapatır.
/// Dükkan süzmesini bilerek aşar (IgnoreQueryFilters). Değişiklikler dükkanın işlem geçmişine değil sunucu loguna yazılır.
/// </summary>
public sealed class PlatformService(AppDb db, ILogger<PlatformService> log)
{
    public async Task<List<PlatformShopDto>> ListAsync()
    {
        var now = DateTime.UtcNow;
        var shops = await db.Shops.AsNoTracking().OrderByDescending(s => s.CreatedAt).ToListAsync();
        var users = await db.Users.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(u => u.ShopId)
            .Select(g => new { ShopId = g.Key, Count = g.Count(), Owner = g.Where(u => u.Role == Role.Owner && u.Email != null).OrderBy(u => u.Id).Select(u => u.Email).FirstOrDefault() })
            .ToDictionaryAsync(x => x.ShopId);
        var lastActivity = await db.AuditLogs.IgnoreQueryFilters().AsNoTracking()
            .GroupBy(a => a.ShopId)
            .Select(g => new { ShopId = g.Key, At = g.Max(a => a.At) })
            .ToDictionaryAsync(x => x.ShopId, x => x.At);

        return shops.Select(s => new PlatformShopDto(s.Id, s.Name, s.Code, users.GetValueOrDefault(s.Id)?.Owner, s.CreatedAt, s.TrialEndsAt,
                s.SubscriptionEndsAt, s.IsOpenAt(now), users.GetValueOrDefault(s.Id)?.Count ?? 0,
                lastActivity.TryGetValue(s.Id, out var at) ? at : null))
            .ToList();
    }

    public async Task<Result<bool>> ExtendTrialAsync(string admin, int shopId, ExtendTrialRequest r)
    {
        if (r.Days is < 1 or > 365) return Result<bool>.Fail("Gün sayısı 1-365 arasında olmalı.");
        var shop = await db.Shops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shopId);
        if (shop is null) return Result<bool>.Fail("Dükkan bulunamadı.", StatusCodes.Status404NotFound);

        var from = shop.TrialEndsAt > DateTime.UtcNow ? shop.TrialEndsAt : DateTime.UtcNow;
        var until = from.AddDays(r.Days);
        // Başka bir dükkanın kaydı: AppDb'nin "yalnızca kendi dükkanına yaz" korumasına takılmamak için doğrudan UPDATE.
        await db.Shops.Where(s => s.Id == shopId).ExecuteUpdateAsync(u => u.SetProperty(s => s.TrialEndsAt, until));
        log.LogInformation("Platform: {Admin} {Shop} dükkanının denemesini {Days} gün uzattı ({Until:u}).", admin, shop.Code, r.Days, until);
        return Result<bool>.Ok(true);
    }

    public async Task<Result<bool>> SetSubscriptionAsync(string admin, int shopId, SubscriptionRequest r)
    {
        var now = DateTime.UtcNow;
        if (r.Until is { } u && u.ToUniversalTime() <= now) return Result<bool>.Fail("Abonelik bitişi gelecekte olmalı.");
        var shop = await db.Shops.AsNoTracking().FirstOrDefaultAsync(s => s.Id == shopId);
        if (shop is null) return Result<bool>.Fail("Dükkan bulunamadı.", StatusCodes.Status404NotFound);

        if (r.Until is { } until)
        {
            var utc = until.ToUniversalTime();
            await db.Shops.Where(s => s.Id == shopId).ExecuteUpdateAsync(x => x.SetProperty(s => s.SubscriptionEndsAt, utc));
            log.LogInformation("Platform: {Admin} {Shop} aboneliğini {Until:u} tarihine kadar açtı.", admin, shop.Code, utc);
        }
        else
        {
            // Kapat: abonelik şimdi biter, süren deneme de kesilir. Dükkan salt okunur olur ("Aboneliğiniz bitti").
            var trialEnds = shop.TrialEndsAt < now ? shop.TrialEndsAt : now;
            await db.Shops.Where(s => s.Id == shopId).ExecuteUpdateAsync(x => x
                .SetProperty(s => s.SubscriptionEndsAt, now)
                .SetProperty(s => s.TrialEndsAt, trialEnds));
            log.LogInformation("Platform: {Admin} {Shop} aboneliğini kapattı.", admin, shop.Code);
        }
        return Result<bool>.Ok(true);
    }
}

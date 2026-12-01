using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;

namespace DukkanPaneli.Api.Infrastructure;

/// <summary>
/// Deneme süresi ve aboneliği biten dükkan salt okunur olur: veriler silinmez, görüntülenebilir ve Excel'e aktarılabilir,
/// ama değişiklik istekleri 402 (Payment Required) ile reddedilir. Kural servislere dağılmasın diye tek bir ara katmanda.
/// Muaf: giriş/çıkış/şifre işlemleri (/api/auth) ve platform yöneticisi (/api/platform).
/// </summary>
public static class ReadOnlyGuard
{
    public const string Rest = "Verileriniz duruyor; görüntüleyebilir ve Excel'e aktarabilirsiniz. Devam etmek için aboneliği başlatın.";

    public static string Message(Shop shop) =>
        (shop.SubscriptionEndsAt is null ? "Deneme süreniz bitti. " : "Aboneliğiniz bitti. ") + Rest;

    public static IApplicationBuilder UseShopReadOnlyGuard(this IApplicationBuilder app) => app.Use(async (ctx, next) =>
    {
        var path = ctx.Request.Path;
        var changes = !(HttpMethods.IsGet(ctx.Request.Method) || HttpMethods.IsHead(ctx.Request.Method));
        if (changes && ctx.User.Identity?.IsAuthenticated == true && path.StartsWithSegments("/api")
            && !path.StartsWithSegments("/api/auth") && !path.StartsWithSegments("/api/platform"))
        {
            var db = ctx.RequestServices.GetRequiredService<AppDb>();
            if (db.ShopId is not null && await db.CurrentShopAsync() is var shop && !shop.IsOpenAt(DateTime.UtcNow))
            {
                await HttpResults.Fail(Message(shop), StatusCodes.Status402PaymentRequired).ExecuteAsync(ctx);
                return;
            }
        }
        await next();
    });
}

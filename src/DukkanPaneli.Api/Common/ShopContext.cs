using System.Security.Claims;

namespace DukkanPaneli.Api.Common;

/// <summary>
/// Bu istek hangi dükkan adına çalışıyor? Normalde oturum çerezindeki "shop" claim'inden okunur.
/// Oturum açılmadan önce (kayıt, giriş, sunucu komutu) dükkan <see cref="Use"/> ile açıkça seçilir.
/// Dükkan belli değilse <see cref="ShopId"/> boştur ve AppDb hiçbir dükkan verisi göstermez.
/// </summary>
public sealed class ShopContext(IHttpContextAccessor? http = null)
{
    private int? _explicit;

    public int? ShopId => _explicit ?? (int.TryParse(http?.HttpContext?.User.FindFirstValue(Actor.Claims.Shop), out var id) ? id : null);

    public void Use(int shopId) => _explicit = shopId;

    /// <summary>HTTP dışı kullanım (testler) için belirli bir dükkana bağlı bağlam.</summary>
    public static ShopContext For(int shopId)
    {
        var c = new ShopContext();
        c.Use(shopId);
        return c;
    }
}

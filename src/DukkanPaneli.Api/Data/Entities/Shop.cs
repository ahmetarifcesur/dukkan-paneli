namespace DukkanPaneli.Api.Data;

/// <summary>
/// Siteye kayıtlı bir dükkan (abone). Dükkana ait bütün kayıtlar <see cref="IShopOwned.ShopId"/> ile buna bağlanır.
/// Dükkan, deneme süresi ya da aboneliği devam ettiği sürece "açık"tır; kapanınca veriler silinmez, panel salt okunur olur.
/// </summary>
public class Shop
{
    /// <summary>Kayıtta verilen ücretsiz deneme süresi (gün).</summary>
    public const int TrialDays = 14;

    public int Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>Benzersiz kısa ad, ör. "merkez-sarkuteri". Çalışanlar girişte bunu yazar (bkz. ShopCodes).</summary>
    public string Code { get; set; } = "";

    public DateTime CreatedAt { get; set; }
    public DateTime TrialEndsAt { get; set; }

    /// <summary>
    /// Verilen son fiş numarası. Yalnız artar (bkz. SaleService.NextNumberAsync): geri alınan bir satışın numarası
    /// yeni satışa verilmez, "yeniden uygula" ile geri gelen satış da kendi numarasıyla çakışmaz.
    /// </summary>
    public int LastSaleNumber { get; set; }

    /// <summary>Ücretli aboneliğin bitişi; hiç abone olmadıysa boş.</summary>
    public DateTime? SubscriptionEndsAt { get; set; }

    /// <summary>Deneme ya da abonelik sürüyor mu? Ayrı bir "durum" sütunu tutmuyoruz: iki kaynak birbirini tutmaz hâle gelmesin.</summary>
    public bool IsOpenAt(DateTime utcNow) => utcNow < TrialEndsAt || (SubscriptionEndsAt is { } s && utcNow < s);
}

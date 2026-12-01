namespace DukkanPaneli.Api.Data;

/// <summary>
/// Bir dükkana ait kayıt. Bu arayüzü taşıyan her tür <see cref="AppDb"/>'de otomatik olarak oturumdaki dükkana
/// süzülür (global query filter) ve eklenirken ShopId'si otomatik atanır (bkz. AppDb.Shops.cs).
/// </summary>
public interface IShopOwned
{
    int ShopId { get; set; }
}

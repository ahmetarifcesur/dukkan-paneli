using System.Text.Json.Serialization;

namespace DukkanPaneli.Api.Data;

/// <summary>Dükkan başına anahtar/değer ayarları (varsayılan KDV oranı). Dükkan adı <see cref="Shop.Name"/>'dedir.</summary>
public class Setting : IShopOwned
{
    [JsonIgnore] public int ShopId { get; set; }
    public const string DefaultVatRate = "defaultVatRate";

    public string Key { get; set; } = "";
    public string Value { get; set; } = "";
}

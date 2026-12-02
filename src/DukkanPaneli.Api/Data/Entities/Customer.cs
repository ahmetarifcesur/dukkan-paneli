using System.Text.Json.Serialization;

namespace DukkanPaneli.Api.Data;

/// <summary>
/// Veresiye müşterisi (defterdeki bir sayfa). Bakiye ayrı bir alanda tutulmaz: her zaman
/// <see cref="CustomerEntry"/> hareketlerinin toplamıdır (stoktaki "stok = hareketlerin toplamı" kuralının aynısı).
/// </summary>
public class Customer : IShopOwned
{
    [JsonIgnore] public int ShopId { get; set; }
    public int Id { get; set; }
    public string Name { get; set; } = "";

    /// <summary>WhatsApp hatırlatması için; boş olabilir.</summary>
    public string Phone { get; set; } = "";

    public string Note { get; set; } = "";

    /// <summary>Borç sınırı; boşsa sınırsız.</summary>
    public decimal? CreditLimit { get; set; }

    /// <summary>Silmek yerine arşivlenir (hareketi varsa); eski satışlar ve döküm bozulmaz.</summary>
    public bool IsArchived { get; set; }

    public DateTime CreatedAt { get; set; }
}

/// <summary>Defterdeki hareket türleri. Tutar işaretlidir: borç (+), ödeme (−).</summary>
public enum CustomerEntryType
{
    [JsonStringEnumMemberName("Acilis")] Opening,
    [JsonStringEnumMemberName("Satis")] Sale,
    [JsonStringEnumMemberName("Tahsilat")] Payment,
    [JsonStringEnumMemberName("SatisIptal")] SaleCancel,
    [JsonStringEnumMemberName("Duzeltme")] Adjustment,
}

/// <summary>Veresiye defterinin bir satırı: alışveriş (+), tahsilat (−), iptal, düzeltme ya da açılış (devir).</summary>
public class CustomerEntry : IShopOwned
{
    [JsonIgnore] public int ShopId { get; set; }
    public int Id { get; set; }
    public int CustomerId { get; set; }
    [JsonIgnore] public Customer? Customer { get; set; }
    public CustomerEntryType Type { get; set; }

    /// <summary>İşaretli tutar: müşterinin borcunu artıran +, azaltan −.</summary>
    public decimal Amount { get; set; }

    public DateOnly Date { get; set; }
    public string Note { get; set; } = "";

    /// <summary>Veresiye satıştan (ya da iptalinden) oluştuysa satış.</summary>
    public int? SaleId { get; set; }

    public DateTime CreatedAt { get; set; }
    public string CreatedBy { get; set; } = "";

    [JsonIgnore] public Sale? Sale { get; set; }
}

using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;

namespace DukkanPaneli.Api.Features.Sales;

/// <param name="UnitPrice">Boşsa ürünün satış fiyatı kullanılır.</param>
public sealed record SaleLineRequest(int ProductId, decimal? Quantity, decimal? UnitPrice);

/// <param name="CustomerId">Veresiyede zorunlu (borcun yazılacağı müşteri); diğerlerinde isteğe bağlı.</param>
/// <param name="Customer">Fişte görünecek ad (müşteri seçilmediyse).</param>
/// <param name="AllowOverLimit">Borç sınırı aşılıyorsa "yine de sat" onayı (sahip ya da yetkili çalışan).</param>
public sealed record SaleRequest(DateOnly? Date, PaymentType PaymentType, int? CustomerId, string? Customer,
    decimal? Discount, string? Note, List<SaleLineRequest>? Lines, bool AllowOverLimit = false);

public sealed record CancelRequest(string? Reason);

public sealed record SaleLineDto(int Id, int ProductId, string ProductName, string Unit, decimal Quantity, decimal UnitPrice,
    decimal VatRate, decimal LineTotal, decimal Vat);

/// <summary>Satış (fiş). CostTotal yalnızca sahibe gönderilir.</summary>
public sealed record SaleDto(int Id, string No, DateOnly Date, DateTime CreatedAt, string CreatedBy, PaymentType PaymentType,
    string Customer, decimal Gross, decimal Discount, decimal Total, decimal VatTotal, decimal? CostTotal, string Note,
    bool IsCancelled, DateTime? CancelledAt, string CancelReason, IEnumerable<SaleLineDto> Lines, int? CustomerId)
{
    public static SaleDto From(Sale s, bool showCost) => new(
        s.Id, Format.SaleNo(s.Number), s.Date, s.CreatedAt, s.CreatedBy, s.PaymentType, s.Customer, s.Gross, s.Discount, s.Total, s.VatTotal,
        showCost ? s.CostTotal : null, s.Note, s.IsCancelled, s.CancelledAt, s.CancelReason,
        s.Lines.OrderBy(l => l.Id).Select(l => new SaleLineDto(l.Id, l.ProductId, l.ProductName, l.Unit, l.Quantity, l.UnitPrice,
            l.VatRate, l.LineTotal, MoneyMath.VatOf(l.LineTotal, l.VatRate))), s.CustomerId);
}

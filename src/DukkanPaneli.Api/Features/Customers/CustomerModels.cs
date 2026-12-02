using DukkanPaneli.Api.Data;

namespace DukkanPaneli.Api.Features.Customers;

/// <param name="OpeningBalance">Yalnız eklerken: kâğıt defterden devreden borç (Açılış hareketi olarak yazılır).</param>
public sealed record CustomerRequest(string? Name, string? Phone, string? Note, decimal? CreditLimit, decimal? OpeningBalance = null);

/// <summary>
/// Müşteri satırı. Balance ve LastPaymentDate, "bakiye görür" yetkisi olmayan çalışana boş gönderilir.
/// WhatsAppNumber: wa.me bağlantısı için 90 ile başlayan numara; telefon geçersizse boş.
/// OwingSince: ödemesiz geçen sürenin başladığı gün (son tahsilat; hiç yoksa ilk kayıt). Bakiye gibi yetkiye bağlı.
/// </summary>
public sealed record CustomerDto(int Id, string Name, string Phone, string Note, decimal? CreditLimit, decimal? Balance,
    DateOnly? LastSaleDate, DateOnly? LastPaymentDate, bool IsArchived, string? WhatsAppNumber, DateOnly? OwingSince = null);

/// <param name="Date">Boşsa bugün. Çalışan yalnız bugüne yazabilir.</param>
public sealed record PaymentEntryRequest(decimal? Amount, DateOnly? Date, string? Note);

/// <param name="Amount">İşaretli: borcu artıran +, azaltan −.</param>
public sealed record AdjustmentRequest(decimal? Amount, string? Note, DateOnly? Date = null);

/// <summary>Döküm satırı. Balance: bu satırdan sonraki yürüyen bakiye.</summary>
public sealed record StatementLineDto(int Id, DateOnly Date, CustomerEntryType Type, string? SaleNo, string Note, decimal Amount, decimal Balance);

/// <summary>Hesap dökümü. OpeningBalance: aralık başlangıcından önceki hareketlerin toplamı (devir).</summary>
public sealed record StatementDto(CustomerDto Customer, DateOnly? From, DateOnly? To, decimal OpeningBalance, List<StatementLineDto> Lines, decimal ClosingBalance);

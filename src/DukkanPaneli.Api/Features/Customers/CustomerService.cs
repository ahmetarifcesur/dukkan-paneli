using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Customers;

/// <summary>Veresiye defteri: müşteri kartları ve bakiyeler.</summary>
public sealed class CustomerService(AppDb db)
{
    /// <summary>
    /// wa.me bağlantısı için numara: yalnız rakamlar; "0" + 10 hane → "90" + 10 hane; 10 hane → başına "90";
    /// "90" + 10 hane olduğu gibi. Başka her şey geçersiz (boş).
    /// </summary>
    public static string? WhatsAppNumber(string? phone)
    {
        var d = new string((phone ?? "").Where(char.IsAsciiDigit).ToArray());
        return d.Length switch
        {
            10 => "90" + d,
            11 when d[0] == '0' => "90" + d[1..],
            12 when d.StartsWith("90") => d,
            _ => null,
        };
    }

    /// <summary>Müşteri başına bakiye (hareketlerin toplamı). ids boşsa dükkanın bütün müşterileri.</summary>
    public async Task<Dictionary<int, decimal>> BalancesAsync(IEnumerable<int>? ids = null)
    {
        var q = db.CustomerEntries.AsNoTracking();
        if (ids is not null) { var list = ids.ToList(); q = q.Where(e => list.Contains(e.CustomerId)); }
        return await q.GroupBy(e => e.CustomerId).Select(g => new { g.Key, Sum = g.Sum(e => e.Amount) })
            .ToDictionaryAsync(x => x.Key, x => x.Sum);
    }

    public async Task<decimal> BalanceAsync(int customerId) =>
        await db.CustomerEntries.Where(e => e.CustomerId == customerId).SumAsync(e => (decimal?)e.Amount) ?? 0;

    public async Task<List<CustomerDto>> ListAsync(Actor actor, string? q, bool archived = false)
    {
        var query = db.Customers.AsNoTracking().Where(c => c.IsArchived == archived);
        var customers = await query.OrderBy(c => c.Name).ToListAsync();
        var text = Input.Clean(q, 60);
        if (text.Length > 0)
            customers = customers.Where(c => c.Name.Contains(text, StringComparison.CurrentCultureIgnoreCase) || c.Phone.Contains(text)).ToList();

        var ids = customers.Select(c => c.Id).ToList();
        var stats = await db.CustomerEntries.AsNoTracking().Where(e => ids.Contains(e.CustomerId))
            .GroupBy(e => e.CustomerId)
            .Select(g => new
            {
                g.Key,
                Balance = g.Sum(e => e.Amount),
                LastSale = g.Where(e => e.Type == CustomerEntryType.Sale).Max(e => (DateOnly?)e.Date),
                LastPayment = g.Where(e => e.Type == CustomerEntryType.Payment).Max(e => (DateOnly?)e.Date),
                First = g.Min(e => e.Date),
            })
            .ToDictionaryAsync(x => x.Key);

        var seeBalances = actor.Can(StaffPermissions.ViewCustomerBalances);
        return customers.Select(c =>
        {
            var s = stats.GetValueOrDefault(c.Id);
            return new CustomerDto(c.Id, c.Name, c.Phone, c.Note, c.CreditLimit,
                seeBalances ? s?.Balance ?? 0 : null, s?.LastSale, seeBalances ? s?.LastPayment : null,
                c.IsArchived, WhatsAppNumber(c.Phone), seeBalances && s is not null ? s.LastPayment ?? s.First : null);
        }).ToList();
    }

    /// <summary>Müşteri ekler. Çalışan yalnız ad ve telefon girebilir (satış ekranında "listede yok" için); sınır ve devir sahibe ait.</summary>
    public async Task<OpResult> CreateAsync(Actor actor, CustomerRequest r)
    {
        var name = Input.Clean(r.Name, 60);
        if (name.Length == 0) return OpResult.Fail("Müşteri adı gerekli.");
        if (await NameTakenAsync(name, exceptId: null)) return OpResult.Fail("Bu adla bir müşteri zaten var.", StatusCodes.Status409Conflict);
        if (actor.IsOwner && Validate(r) is { } error) return OpResult.Fail(error);

        var c = new Customer
        {
            Name = name,
            Phone = Input.Clean(r.Phone, 25),
            Note = actor.IsOwner ? Input.Clean(r.Note, 200) : "",
            CreditLimit = actor.IsOwner ? Round(r.CreditLimit) : null,
            CreatedAt = DateTime.UtcNow,
        };
        db.Customers.Add(c);
        if (actor.IsOwner && Round(r.OpeningBalance) is { } opening and not 0)
            db.CustomerEntries.Add(new CustomerEntry
            {
                Customer = c, Type = CustomerEntryType.Opening, Amount = opening, Date = Clock.Today,
                Note = "Devir (açılış bakiyesi)", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name,
            });
        var log = await db.SaveAuditedAsync(actor, "customer.create", () => $"Müşteri eklendi: {c.Name}");
        return OpResult.Ok(log, new { c.Id });
    }

    public async Task<OpResult> UpdateAsync(Actor actor, int id, CustomerRequest r)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return OpResult.NotFound("Müşteri bulunamadı.");
        var name = Input.Clean(r.Name, 60);
        if (name.Length == 0) return OpResult.Fail("Müşteri adı gerekli.");
        if (await NameTakenAsync(name, exceptId: id)) return OpResult.Fail("Bu adla bir müşteri zaten var.", StatusCodes.Status409Conflict);
        if (Validate(r) is { } error) return OpResult.Fail(error);

        c.Name = name;
        c.Phone = Input.Clean(r.Phone, 25);
        c.Note = Input.Clean(r.Note, 200);
        c.CreditLimit = Round(r.CreditLimit);
        var log = await db.SaveAuditedAsync(actor, "customer.update", () => $"Müşteri düzenlendi: {c.Name}");
        return OpResult.Ok(log);
    }

    /// <summary>Hareketi yoksa siler; varsa arşivler. Bakiyesi sıfır değilse ikisi de olmaz.</summary>
    public async Task<OpResult> DeleteAsync(Actor actor, int id)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return OpResult.NotFound("Müşteri bulunamadı.");
        if (await BalanceAsync(id) != 0) return OpResult.Fail("Önce hesabı kapatın.");

        var hasEntries = await db.CustomerEntries.AnyAsync(e => e.CustomerId == id) || await db.Sales.AnyAsync(s => s.CustomerId == id);
        if (hasEntries) c.IsArchived = true;
        else db.Customers.Remove(c);
        var log = await db.SaveAuditedAsync(actor, "customer.delete",
            () => hasEntries ? $"Müşteri arşivlendi: {c.Name}" : $"Müşteri silindi: {c.Name}");
        return OpResult.Ok(log);
    }

    /// <summary>Tahsilat: borçtan düşer (−) ve kasaya "Tahsilat" geliri olarak yazılır. Bakiyeden fazlasına izin var (alacaklı olur).</summary>
    public async Task<OpResult> AddPaymentAsync(Actor actor, int id, PaymentEntryRequest r)
    {
        if (!actor.Can(StaffPermissions.CollectPayment)) return OpResult.Fail("Tahsilat yetkiniz yok.", StatusCodes.Status403Forbidden);
        var c = await db.Customers.FindAsync(id);
        if (c is null) return OpResult.NotFound("Müşteri bulunamadı.");
        if (r.Amount is not > 0) return OpResult.Fail("Tutar sıfırdan büyük olmalı.");
        if (DateError(actor, r.Date) is { } dateError) return OpResult.Fail(dateError);

        var amount = MoneyMath.Round(r.Amount.Value);
        var entry = new CustomerEntry
        {
            CustomerId = c.Id, Type = CustomerEntryType.Payment, Amount = -amount, Date = r.Date ?? Clock.Today,
            Note = Input.Clean(r.Note, 120), CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name,
        };
        db.CustomerEntries.Add(entry);
        db.CashEntries.Add(new CashEntry
        {
            Type = CashType.Income, Amount = amount, Category = "Tahsilat", Date = entry.Date,
            Note = $"{c.Name} — veresiye tahsilatı", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, CustomerEntry = entry,
        });
        var log = await db.SaveAuditedAsync(actor, "customer.payment",
            () => $"Tahsilat alındı: {c.Name} {Format.Money(amount)}");
        return OpResult.Ok(log, new { entry.Id });
    }

    /// <summary>Tahsilatı iptal eder; bağlı kasa kaydı da silinir.</summary>
    public async Task<OpResult> DeletePaymentAsync(Actor actor, int id, int entryId)
    {
        var e = await db.CustomerEntries.Include(x => x.Customer)
            .FirstOrDefaultAsync(x => x.Id == entryId && x.CustomerId == id && x.Type == CustomerEntryType.Payment);
        if (e is null) return OpResult.NotFound("Tahsilat bulunamadı.");
        var cash = await db.CashEntries.FirstOrDefaultAsync(x => x.CustomerEntryId == entryId);
        if (cash is not null) db.CashEntries.Remove(cash);
        db.CustomerEntries.Remove(e);
        var log = await db.SaveAuditedAsync(actor, "customer.payment.delete",
            () => $"Tahsilat iptal edildi: {e.Customer!.Name} {Format.Money(-e.Amount)} ({e.Date:dd.MM.yyyy})");
        return OpResult.Ok(log);
    }

    /// <summary>Elle düzeltme (yalnız sahip): indirim, yanlış yazılan borç vb. Kasaya dokunmaz.</summary>
    public async Task<OpResult> AddAdjustmentAsync(Actor actor, int id, AdjustmentRequest r)
    {
        var c = await db.Customers.FindAsync(id);
        if (c is null) return OpResult.NotFound("Müşteri bulunamadı.");
        if (r.Amount is not { } raw || MoneyMath.Round(raw) == 0) return OpResult.Fail("Tutar sıfır olamaz.");
        if (DateError(actor, r.Date) is { } dateError) return OpResult.Fail(dateError);
        var amount = MoneyMath.Round(raw);
        db.CustomerEntries.Add(new CustomerEntry
        {
            CustomerId = c.Id, Type = CustomerEntryType.Adjustment, Amount = amount, Date = r.Date ?? Clock.Today,
            Note = Input.CleanOr(r.Note, 120, "Düzeltme"), CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name,
        });
        var log = await db.SaveAuditedAsync(actor, "customer.adjust",
            () => $"Veresiye düzeltmesi: {c.Name} {(amount > 0 ? "+" : "")}{Format.Money(amount)}");
        return OpResult.Ok(log);
    }

    /// <summary>Hesap dökümü: tarih, sonra kayıt sırasıyla; aralık öncesi devir ve yürüyen bakiye.</summary>
    public async Task<Result<StatementDto>> StatementAsync(Actor actor, int id, DateOnly? from, DateOnly? to)
    {
        if (!actor.Can(StaffPermissions.ViewCustomerBalances))
            return Result<StatementDto>.Fail("Müşteri bakiyelerini görme yetkiniz yok.", StatusCodes.Status403Forbidden);
        var c = await db.Customers.AsNoTracking().FirstOrDefaultAsync(x => x.Id == id);
        if (c is null) return Result<StatementDto>.Fail("Müşteri bulunamadı.", StatusCodes.Status404NotFound);

        var entries = await db.CustomerEntries.AsNoTracking().Include(e => e.Sale).Where(e => e.CustomerId == id)
            .OrderBy(e => e.Date).ThenBy(e => e.Id).ToListAsync();
        var opening = from is { } f ? entries.Where(e => e.Date < f).Sum(e => e.Amount) : 0;
        var running = opening;
        var lines = new List<StatementLineDto>();
        foreach (var e in entries.Where(e => (from is null || e.Date >= from) && (to is null || e.Date <= to)))
        {
            running += e.Amount;
            lines.Add(new StatementLineDto(e.Id, e.Date, e.Type, e.Sale is { } s ? Format.SaleNo(s.Number) : null, e.Note, e.Amount, running));
        }
        var dto = (await ListAsync(actor, null, c.IsArchived)).First(x => x.Id == id);
        return Result<StatementDto>.Ok(new StatementDto(dto, from, to, opening, lines, running));
    }

    /// <summary>Çalışan geçmiş tarihe yazamaz (mevcut satış kuralıyla aynı); kimse ileri tarihe yazamaz.</summary>
    private static string? DateError(Actor actor, DateOnly? date) =>
        date is not { } d ? null
        : d > Clock.Today ? "İleri tarihli kayıt girilemez."
        : !actor.IsOwner && d != Clock.Today ? "Çalışanlar yalnız bugünün tarihine kayıt girebilir."
        : null;

    private static string? Validate(CustomerRequest r) =>
        r.CreditLimit is < 0 ? "Borç sınırı eksi olamaz." : null;

    private static decimal? Round(decimal? v) => v is { } x ? MoneyMath.Round(x) : null;

    private async Task<bool> NameTakenAsync(string name, int? exceptId) =>
        (await db.Customers.AsNoTracking().Where(c => c.Id != exceptId && !c.IsArchived).Select(c => c.Name).ToListAsync())
            .Any(n => Input.SameText(n, name));
}

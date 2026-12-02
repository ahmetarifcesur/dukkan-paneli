using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Sales;

/// <summary>
/// Satış ve satış iptali. Bir satış tek işlemde (transaction) şunları yapar:
///   1. Sale + SaleLine kayıtları
///   2. Her kalem için stok düşer ve "Satış" stok hareketi yazılır
///   3. Peşin satışta "Satış" geliri, veresiye satışta müşteriye alacak kaydı oluşur
/// Hepsi tek SaveAuditedAsync çağrısıyla kaydedilir, böylece geri alma da hepsini birlikte geri alır.
/// </summary>
public sealed class SaleService(AppDb db)
{
    public async Task<OpResult> CreateAsync(Actor actor, SaleRequest r)
    {
        // ---- 1. Genel kontroller ----
        if (r.Lines is not { Count: > 0 }) return OpResult.Fail("Sepet boş.");
        var date = r.Date ?? Clock.Today;
        if (!actor.IsOwner && date != Clock.Today) return OpResult.Fail("Çalışanlar sadece bugünün tarihine satış girebilir.");
        if (date > Clock.Today) return OpResult.Fail("İleri bir tarihe satış girilemez.");
        var onCredit = r.PaymentType == PaymentType.OnCredit;
        if (onCredit && !actor.Can(StaffPermissions.CreditSale))
            return OpResult.Fail("Veresiye satış yetkiniz yok.", StatusCodes.Status403Forbidden);
        if (onCredit && r.CustomerId is null) return OpResult.Fail("Veresiye satış için müşteri seçin.");
        Customer? account = null;
        if (r.CustomerId is int customerId)
        {
            // Süzme sayesinde başka dükkanın müşterisi de "bulunamadı" olur.
            account = await db.Customers.FirstOrDefaultAsync(c => c.Id == customerId && !c.IsArchived);
            if (account is null) return OpResult.NotFound("Müşteri bulunamadı.");
        }
        var customer = account?.Name ?? Input.Clean(r.Customer, 60);

        // ---- 2. Kalemler: aynı ürün iki kez eklendiyse birleştir ----
        var lines = r.Lines
            .GroupBy(l => l.ProductId)
            .Select(g => (ProductId: g.Key, Qty: g.Sum(x => x.Quantity ?? 0), Price: g.Select(x => x.UnitPrice).FirstOrDefault(x => x is not null)))
            .ToList();
        var ids = lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);

        var sale = new Sale
        {
            Date = date, CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, CreatedById = actor.Id,
            PaymentType = r.PaymentType, CustomerId = account?.Id, Customer = customer, Note = Input.Clean(r.Note, 200),
        };
        decimal vatSum = 0;
        foreach (var (productId, qty, price) in lines)
        {
            if (!products.TryGetValue(productId, out var p) || p.IsArchived) return OpResult.Fail("Sepetteki bir ürün bulunamadı; sayfayı yenileyin.");
            if (qty <= 0) return OpResult.Fail($"{p.Name}: miktar sıfırdan büyük olmalı.");
            if (qty > p.Stock) return OpResult.Fail($"Yetersiz stok: {p.Name} (mevcut {Format.Qty(p.Stock)} {p.Unit}, istenen {Format.Qty(qty)}).");
            // Fiyatı sadece sahip değiştirebilir. Arayüz çalışan için fiyat göndermez ama API'yi doğrudan
            // çağıran biri gönderebilir; bu yüzden kural sunucuda: çalışanın gönderdiği fiyat yok sayılır.
            var unitPrice = MoneyMath.Round(actor.IsOwner ? price ?? p.Price : p.Price);
            if (unitPrice < 0) return OpResult.Fail($"{p.Name}: fiyat negatif olamaz.");

            var lineTotal = MoneyMath.Round(qty * unitPrice);
            vatSum += MoneyMath.VatOf(lineTotal, p.VatRate);
            sale.Lines.Add(new SaleLine
            {
                ProductId = p.Id, ProductName = p.Name, Unit = p.Unit, Quantity = qty,
                UnitPrice = unitPrice, VatRate = p.VatRate, LineTotal = lineTotal, UnitCost = p.Cost,
            });
        }

        // ---- 3. Toplamlar ----
        sale.Gross = sale.Lines.Sum(l => l.LineTotal);
        sale.Discount = MoneyMath.Round(r.Discount ?? 0);
        if (sale.Discount < 0 || sale.Discount > sale.Gross) return OpResult.Fail("İndirim 0 ile sepet toplamı arasında olmalı.");
        sale.Total = sale.Gross - sale.Discount;
        // İndirim KDV'yi de orantılı olarak düşürür.
        sale.VatTotal = sale.Gross > 0 ? MoneyMath.Round(vatSum * sale.Total / sale.Gross) : 0;
        sale.CostTotal = MoneyMath.Round(sale.Lines.Sum(l => l.Quantity * l.UnitCost));
        if (onCredit && await LimitError(actor, account!, sale.Total, r.AllowOverLimit) is { } limitError)
            return OpResult.Fail(limitError, StatusCodes.Status409Conflict);
        db.Sales.Add(sale);

        // ---- 4. Stok düş + hareket yaz ----
        foreach (var line in sale.Lines)
        {
            var p = products[line.ProductId];
            p.Stock -= line.Quantity;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = p.Id, Sale = sale, Type = MovementType.Sale, Quantity = -line.Quantity, StockAfter = p.Stock, UnitCost = p.Cost,
                Date = date, CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, Note = customer,
            });
        }

        // ---- 5. Para: peşinse gelir, veresiyeyse müşterinin defterine borç (nakit esası) ----
        if (onCredit)
            db.CustomerEntries.Add(new CustomerEntry
            {
                CustomerId = account!.Id, Type = CustomerEntryType.Sale, Amount = sale.Total, Date = date,
                Note = $"{sale.Lines.Count} kalem", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, Sale = sale,
            });
        else if (sale.Total > 0)
            db.CashEntries.Add(new CashEntry
            {
                Type = CashType.Income, Amount = sale.Total, VatAmount = sale.VatTotal, Category = "Satış", Date = date,
                Note = $"{sale.Lines.Count} kalem · {Format.Label(r.PaymentType)}", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, Sale = sale,
            });

        string Summary() => $"Satış {Format.SaleNo(sale.Number)}: {sale.Lines.Count} kalem, {Format.Money(sale.Total)} " +
                            $"({Format.Label(sale.PaymentType)}{(customer.Length > 0 ? " · " + customer : "")})";
        sale.Number = await NextNumberAsync();
        var log = await db.SaveAuditedAsync(actor, "sale.create", Summary);
        return OpResult.Ok(log, new { saleId = sale.Id, no = Format.SaleNo(sale.Number) });
    }

    /// <summary>
    /// Satış iptali: stok geri gelir. Aynı gün iptalde gelir kaydı silinir; sonraki günlerde
    /// geçmiş günün kasası bozulmasın diye bugüne "Satış iadesi" gideri yazılır.
    /// </summary>
    public async Task<OpResult> CancelAsync(Actor actor, int id, CancelRequest r)
    {
        var sale = await db.Sales.Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        if (sale is null) return OpResult.NotFound("Satış bulunamadı.");
        if (sale.IsCancelled) return OpResult.Fail("Bu satış zaten iptal edilmiş.");
        // Eski (defter öncesi) veresiye satışlar alacak kaydı olarak duruyor.
        var debt = await db.Debts.Include(d => d.Payments).FirstOrDefaultAsync(d => d.SaleId == id);
        if (debt is { Payments.Count: > 0 })
            return OpResult.Fail("Bu veresiye satışın tahsilatları var. Önce Borç & Alacak ekranından tahsilatları iptal edin.");

        var today = Clock.Today;
        var reason = Input.Clean(r.Reason, 120);
        var ids = sale.Lines.Select(l => l.ProductId).ToList();
        var products = await db.Products.Where(p => ids.Contains(p.Id)).ToDictionaryAsync(p => p.Id);
        foreach (var line in sale.Lines)
        {
            var p = products[line.ProductId];
            p.Stock += line.Quantity;
            db.StockMovements.Add(new StockMovement
            {
                ProductId = p.Id, SaleId = sale.Id, Type = MovementType.SaleCancel, Quantity = line.Quantity, StockAfter = p.Stock,
                UnitCost = line.UnitCost, Date = today, CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, Note = reason,
            });
        }

        var income = await db.CashEntries.FirstOrDefaultAsync(c => c.SaleId == id && c.Type == CashType.Income);
        if (income is not null)
        {
            if (income.Date == today) db.CashEntries.Remove(income);
            else db.CashEntries.Add(new CashEntry
            {
                Type = CashType.Expense, Amount = income.Amount, Category = "Satış iadesi", Date = today,
                Note = $"{Format.SaleNo(sale.Number)} iadesi", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, SaleId = sale.Id,
            });
        }
        if (debt is not null) db.Debts.Remove(debt);
        // Defterdeki veresiye: silmek yerine ters kayıt; döküm geçmişi bozulmaz. Ödemeler hesaba yapıldığı için iptale engel değil.
        if (sale.PaymentType == PaymentType.OnCredit && sale.CustomerId is int cid)
            db.CustomerEntries.Add(new CustomerEntry
            {
                CustomerId = cid, Type = CustomerEntryType.SaleCancel, Amount = -sale.Total, Date = today,
                Note = reason.Length > 0 ? reason : "Satış iptali", CreatedAt = DateTime.UtcNow, CreatedBy = actor.Name, SaleId = sale.Id,
            });

        sale.IsCancelled = true;
        sale.CancelledAt = DateTime.UtcNow;
        sale.CancelReason = reason;

        var log = await db.SaveAuditedAsync(actor, "sale.cancel",
            () => $"Satış iptal edildi: {Format.SaleNo(sale.Number)} ({Format.Money(sale.Total)}){(reason.Length > 0 ? " — " + reason : "")}");
        return OpResult.Ok(log);
    }

    public async Task<List<SaleDto>> ListAsync(DateRange range, bool showCost)
    {
        var list = await db.Sales.AsNoTracking().Include(s => s.Lines)
            .Where(s => s.Date >= range.From && s.Date <= range.To)
            .OrderByDescending(s => s.Date).ThenByDescending(s => s.Id)
            .Take(3000).ToListAsync();
        return list.Select(s => SaleDto.From(s, showCost)).ToList();
    }

    public async Task<SaleDto?> GetAsync(int id, bool showCost)
    {
        var s = await db.Sales.AsNoTracking().Include(x => x.Lines).FirstOrDefaultAsync(x => x.Id == id);
        return s is null ? null : SaleDto.From(s, showCost);
    }

    /// <summary>
    /// Bu dükkanın bir sonraki fiş numarası. Sayaç tek bir UPDATE ile artırılır: PostgreSQL satırı kilitler, aynı anda
    /// iki kasada yapılan satış aynı numarayı alamaz. Satış sonradan kaydedilemezse numara boş kalır (tekrar verilmez).
    /// </summary>
    private async Task<int> NextNumberAsync() =>
        (await db.Database.SqlQuery<int>(
            $"""UPDATE "Shops" SET "LastSaleNumber" = "LastSaleNumber" + 1 WHERE "Id" = {db.ShopId} RETURNING "LastSaleNumber" AS "Value" """)
            .ToListAsync()).Single();

    /// <summary>
    /// Borç sınırı kontrolü: yeni bakiye sınırı aşıyorsa yalnız "yine de sat" onayıyla ve yetkiyle geçer.
    /// Sınırı tam dolduran satış geçer.
    /// </summary>
    private async Task<string?> LimitError(Actor actor, Customer c, decimal total, bool allowOverLimit)
    {
        if (c.CreditLimit is not { } limit) return null;
        var balance = await db.CustomerEntries.Where(e => e.CustomerId == c.Id).SumAsync(e => (decimal?)e.Amount) ?? 0;
        var after = balance + total;
        if (after <= limit) return null;
        var canExceed = actor.Can(StaffPermissions.ExceedCreditLimit);
        if (allowOverLimit && canExceed) return null;
        // Bakiyeyi görme yetkisi yoksa tutar söylenmez: mesajdan müşterinin borcu öğrenilemesin.
        var message = actor.Can(StaffPermissions.ViewCustomerBalances)
            ? $"Bu satışla {c.Name} adlı müşterinin borcu {Format.Money(after)} olur; sınır {Format.Money(limit)}."
            : $"Bu satış {c.Name} adlı müşterinin borç sınırını aşıyor.";
        return message + (canExceed ? "" : " Dükkan sahibine danışın.");
    }
}

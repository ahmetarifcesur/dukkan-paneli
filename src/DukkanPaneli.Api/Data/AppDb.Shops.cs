using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Data;

// ============================================================================================
//  Çok dükkanlılık: her dükkan yalnızca kendi verisini görür
//
//  Bütün dükkanlar aynı veritabanını paylaşır; dükkana ait her tablo ShopId sütunu taşır (IShopOwned).
//  Sorgulara "WHERE ShopId = …" eklemeyi her serviste hatırlamak yerine iki kural burada, tek yerde:
//
//  1) Okuma: her IShopOwned türe global query filter. db.Products.ToListAsync() kendiliğinden
//     "… WHERE ShopId = <oturumdaki dükkan>" olur. Dükkan belli değilse (oturum yok) hiçbir satır gelmez:
//     unutulan bir durumda varsayılan sonuç "boş", "başka dükkanın verisi" değil.
//  2) Yazma: SaveChanges'tan hemen önce eklenen kayıtlara ShopId atanır; başka dükkanın kaydını değiştirme
//     ya da silme girişimi istisna fırlatır.
//
//  Süzmeyi bilerek aşmak gereken birkaç yer (giriş, kayıt, platform ekranı) IgnoreQueryFilters() kullanır.
// ============================================================================================
public partial class AppDb
{
    /// <summary>Oturumdaki dükkan; yoksa -1 (hiçbir satırla eşleşmez). Filtreler her sorguda bu değeri okur.</summary>
    private int CurrentShopId => shop.ShopId ?? -1;

    /// <summary>Oturumdaki dükkanın numarası (bağlam yoksa boş).</summary>
    public int? ShopId => shop.ShopId;

    /// <summary>Oturumdaki dükkan kaydı.</summary>
    public Task<Shop> CurrentShopAsync(CancellationToken ct = default) =>
        Shops.FirstAsync(s => s.Id == CurrentShopId, ct);

    private void ConfigureShops(ModelBuilder m)
    {
        ShopOwned<User>(m);
        ShopOwned<Setting>(m);
        ShopOwned<Supplier>(m);
        ShopOwned<Product>(m);
        ShopOwned<Sale>(m);
        ShopOwned<SaleLine>(m);
        ShopOwned<StockMovement>(m);
        ShopOwned<CashEntry>(m);
        ShopOwned<Debt>(m);
        ShopOwned<DebtPayment>(m);
        ShopOwned<CalendarEvent>(m);
        ShopOwned<AuditLog>(m);
        ShopOwned<Customer>(m);
        ShopOwned<CustomerEntry>(m);

        // Gözden kaçan bir tür kalmasın: IShopOwned olup burada listelenmeyen her tür model kurulurken hata verir.
        var missing = m.Model.GetEntityTypes()
            .Where(t => typeof(IShopOwned).IsAssignableFrom(t.ClrType) && t.GetDeclaredQueryFilters().Count == 0)
            .Select(t => t.ClrType.Name).ToList();
        if (missing.Count > 0) throw new InvalidOperationException("Dükkan süzmesi eksik: " + string.Join(", ", missing));
    }

    private void ShopOwned<T>(ModelBuilder m) where T : class, IShopOwned
    {
        m.Entity<T>().HasOne<Shop>().WithMany().HasForeignKey(x => x.ShopId).OnDelete(DeleteBehavior.Restrict);
        m.Entity<T>().HasIndex(x => x.ShopId);
        m.Entity<T>().HasQueryFilter(x => x.ShopId == CurrentShopId);
    }

    public override int SaveChanges(bool acceptAllChangesOnSuccess)
    {
        StampShopIds();
        return base.SaveChanges(acceptAllChangesOnSuccess);
    }

    public override Task<int> SaveChangesAsync(bool acceptAllChangesOnSuccess, CancellationToken ct = default)
    {
        StampShopIds();
        return base.SaveChangesAsync(acceptAllChangesOnSuccess, ct);
    }

    /// <summary>Eklenen dükkan kayıtlarına ShopId atar; başka dükkanın kaydına dokunulmasını engeller.</summary>
    private void StampShopIds()
    {
        ChangeTracker.DetectChanges();
        foreach (var e in ChangeTracker.Entries())
        {
            if (e.State is not (EntityState.Added or EntityState.Modified or EntityState.Deleted)) continue;

            if (e.Entity is Shop s && e.State != EntityState.Added && s.Id != ShopId)
                throw new InvalidOperationException("Başka bir dükkanın bilgileri değiştirilemez.");
            if (e.Entity is not IShopOwned owned) continue;

            var current = ShopId ?? throw new InvalidOperationException(
                $"Dükkan seçilmeden {e.Metadata.ClrType.Name} kaydı yazılamaz (ShopContext boş).");

            if (e.State == EntityState.Added && owned.ShopId == 0) owned.ShopId = current;

            var original = e.State == EntityState.Added ? owned.ShopId : (int)e.Property(nameof(IShopOwned.ShopId)).OriginalValue!;
            if (owned.ShopId != current || original != current)
                throw new InvalidOperationException($"Başka bir dükkanın {e.Metadata.ClrType.Name} kaydına yazılamaz.");
        }
    }
}

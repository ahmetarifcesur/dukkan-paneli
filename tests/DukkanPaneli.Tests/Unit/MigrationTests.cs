using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using DukkanPaneli.Tests.Support;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;

namespace DukkanPaneli.Tests.Unit;

/// <summary>Var olan veritabanının yeni sürüme güncellenmesi: eski satırlar yeni sütunlarla okunabilmeli.</summary>
public sealed class MigrationTests : IDisposable
{
    private readonly TestDatabase _database = new();

    public void Dispose() => _database.Dispose();

    [Fact]
    public async Task Eski_calisanlar_varsayilan_yetkilerle_gelir()
    {
        var options = new DbContextOptionsBuilder<AppDb>().UseNpgsql(_database.ConnectionString).Options;
        await using (var db = new AppDb(options, new ShopContext()))
        {
            // 1) Veritabanını ilk sürüme kur ve o zamanki biçimde bir dükkan + çalışan ekle.
            var migrator = db.GetService<IMigrator>();
            var first = db.Database.GetMigrations().First();
            await migrator.MigrateAsync(first);
            await _database.Sql("""
                INSERT INTO "Shops" ("Id", "Name", "Code", "CreatedAt", "TrialEndsAt", "LastSaleNumber") VALUES (1, 'Eski', 'eski', now(), now() + interval '14 days', 0);
                INSERT INTO "Users" ("ShopId", "UserName", "DisplayName", "PasswordHash", "Role", "IsActive", "SecurityStamp", "CreatedAt", "IsPlatformAdmin")
                VALUES (1, 'kasa', 'Kasa', '', 'Staff', true, 'x', now(), false);
                """);
            // 2) En son sürüme güncelle.
            await migrator.MigrateAsync();
        }

        await using var shop = new AppDb(options, ShopContext.For(1));
        var user = await shop.Users.SingleAsync();
        Assert.Equal(StaffPermissionDefaults.Default, user.Permissions);
    }
}

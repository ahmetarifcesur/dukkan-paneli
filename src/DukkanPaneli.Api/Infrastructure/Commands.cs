using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using DukkanPaneli.Api.Features.Auth;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Infrastructure;

/// <summary>
/// Sunucuda, web arayüzü olmadan çalıştırılan bakım komutları. Örnek:
/// <code>
/// dotnet run --project src/DukkanPaneli.Api -- reset-password ali@ornek.com            (dükkan sahibi)
/// dotnet run --project src/DukkanPaneli.Api -- reset-password merkez-sarkuteri kasa  (çalışan)
/// dotnet run --project src/DukkanPaneli.Api -- platform-admin ali@ornek.com           (platform yöneticisi yap)
/// </code>
/// Bu komutlar sunucuya erişimi olan kişi içindir; bu yüzden web'den çağrılamazlar.
/// Veritabanı yedeği uygulamanın değil sunucunun işidir: bkz. docs/YEDEKLEME.md (pg_dump).
/// </summary>
public static class Commands
{
    private static readonly Actor ServerActor = new(null, "Sunucu komutu", Role.Owner);

    public static bool IsCommand(string[] args) =>
        args.Length > 0 && args[0] is "reset-password" or "platform-admin" or "help";

    public static async Task<int> RunAsync(IServiceProvider services, string[] args, TextWriter output)
    {
        using var scope = services.CreateScope();
        var sp = scope.ServiceProvider;
        var db = sp.GetRequiredService<AppDb>();

        switch (args)
        {
            case ["reset-password", _] or ["reset-password", _, _]:
            {
                await db.Database.MigrateAsync();
                // Sunucu komutunda oturum yok: kullanıcıyı bütün dükkanlarda arayıp onun dükkanını seçiyoruz.
                var users = db.Users.IgnoreQueryFilters();
                var user = args is [_, var email]
                    ? await users.FirstOrDefaultAsync(u => u.Email == AuthService.NormalizeEmail(email))
                    : await users.FirstOrDefaultAsync(u => u.UserName == AuthService.NormalizeUserName(args[2])
                        && db.Shops.Any(s => s.Id == u.ShopId && s.Code == ShopCodes.Normalize(args[1])));
                if (user is null) return Error(output, "Kullanıcı bulunamadı.");

                sp.GetRequiredService<ShopContext>().Use(user.ShopId);
                var r = await sp.GetRequiredService<UserService>().ResetPasswordAsync(ServerActor, user.UserName);
                if (!r.Succeeded) return Error(output, r.Error!);
                output.WriteLine($"'{user.Email ?? user.UserName}' için geçici şifre: {r.Value}");
                output.WriteLine("Bu şifreyle giriş yapıp Ayarlar > Hesabım'dan hemen yeni bir şifre belirleyin.");
                return 0;
            }

            case ["platform-admin", _] or ["platform-admin", _, "--remove"]:
            {
                // Yetkiyi web'den değil sunucudan veriyoruz: sunucuya erişebilen kişi sitenin sahibidir.
                // Kayıtta e-posta doğrulanmadığı için "şu e-postayla kaydolan yöneticidir" demek güvenli olmazdı.
                await db.Database.MigrateAsync();
                var grant = args.Length == 2;
                var normalized = AuthService.NormalizeEmail(args[1]);
                var changed = await db.Users.IgnoreQueryFilters().Where(u => u.Email == normalized)
                    .ExecuteUpdateAsync(u => u.SetProperty(x => x.IsPlatformAdmin, grant));
                if (changed == 0) return Error(output, "Bu e-postayla kayıtlı kullanıcı yok. Önce siteden kayıt olun.");
                output.WriteLine(grant ? $"'{normalized}' artık platform yöneticisi." : $"'{normalized}' platform yöneticiliğinden çıkarıldı.");
                return 0;
            }

            default:
                output.WriteLine("""
                    Komutlar:
                      reset-password <e-posta>                       Dükkan sahibine geçici şifre üretir
                      reset-password <dükkan-kodu> <kullanıcı-adı>   Çalışana geçici şifre üretir
                      platform-admin <e-posta> [--remove]            Platform yöneticisi yapar (ya da çıkarır)
                    """);
                return args is ["help"] ? 0 : 1;
        }
    }

    private static int Error(TextWriter output, string message)
    {
        output.WriteLine("HATA: " + message);
        return 1;
    }
}

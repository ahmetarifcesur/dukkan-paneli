using System.Security.Claims;
using System.Text.RegularExpressions;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using DukkanPaneli.Api.Features.Admin;
using Microsoft.AspNetCore.Authentication;
using Microsoft.AspNetCore.Authentication.Cookies;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Auth;

/// <summary>Kayıt (yeni dükkan), giriş/çıkış ve şifre değiştirme.</summary>
public sealed partial class AuthService(AppDb db, ShopContext shopContext, IPasswordHasher<User> hasher, DemoDataService demo)
{
    /// <summary>Kayıtta sahibe verilen kullanıcı adı; sahip dükkan kodu + bu adla da girebilir.</summary>
    public const string OwnerUserName = "sahip";

    public const string LoginFailed = "Giriş bilgileri hatalı.";

    [GeneratedRegex("^[a-z0-9._-]{3,32}$")]
    private static partial Regex UserNamePattern();

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    private static readonly User DummyUser = new();
    private static readonly string DummyHash = new PasswordHasher<User>().HashPassword(DummyUser, Guid.NewGuid().ToString());

    public static string NormalizeUserName(string? name) => (name ?? "").Trim().ToLowerInvariant();

    public static string NormalizeEmail(string? email) => (email ?? "").Trim().ToLowerInvariant();

    public static string? ValidateUserName(string userName) => UserNamePattern().IsMatch(userName)
        ? null
        : "Kullanıcı adı 3-32 karakter olmalı; sadece küçük harf, rakam, nokta, tire ve alt çizgi içerebilir.";

    public static string? ValidateEmail(string email) =>
        email.Length <= 254 && EmailPattern().IsMatch(email) ? null : "Geçerli bir e-posta adresi girin.";

    public static string? ValidatePassword(string? password) =>
        (password ?? "").Length >= 8 ? null : "Şifre en az 8 karakter olmalı.";

    public async Task<AuthStatusDto> StatusAsync(ClaimsPrincipal principal)
    {
        if (principal.Identity?.IsAuthenticated != true || db.ShopId is null) return new AuthStatusDto(null, null);
        var user = await db.Users.FindAsync(Actor.From(principal).Id);
        if (user is null) return new AuthStatusDto(null, null);
        return new AuthStatusDto(MeDto.From(user), ShopDto.From(await db.CurrentShopAsync()), user.IsPlatformAdmin);
    }

    /// <summary>Yeni dükkan açar: dükkan kaydı (14 gün deneme), sahip hesabı ve varsayılan ayarlar.</summary>
    public async Task<Result<User>> RegisterAsync(RegisterRequest req)
    {
        var shopName = Input.Clean(req.ShopName, 60);
        if (shopName.Length == 0) return Result<User>.Fail("Dükkan adı gerekli.");
        var email = NormalizeEmail(req.Email);
        if (ValidateEmail(email) is { } e1) return Result<User>.Fail(e1);
        if (ValidatePassword(req.Password) is { } e2) return Result<User>.Fail(e2);
        if (await db.Users.IgnoreQueryFilters().AnyAsync(u => u.Email == email))
            return Result<User>.Fail("Bu e-posta ile zaten bir hesap var.", StatusCodes.Status409Conflict);

        await using var tx = await db.Database.BeginTransactionAsync();
        var now = DateTime.UtcNow;
        var shop = new Shop
        {
            Name = shopName,
            Code = await ShopCodes.UniqueAsync(db, shopName),
            CreatedAt = now,
            TrialEndsAt = now.AddDays(Shop.TrialDays),
        };
        db.Shops.Add(shop);
        await db.SaveChangesAsync();
        shopContext.Use(shop.Id); // bundan sonraki kayıtlar bu dükkana yazılır

        var user = new User
        {
            UserName = OwnerUserName,
            Email = email,
            DisplayName = Input.CleanOr(req.DisplayName, 60, email.Split('@')[0]),
            Role = Role.Owner,
            CreatedAt = now,
            LastLoginAt = now, // kayıttan sonra oturum otomatik açılır
        };
        user.PasswordHash = hasher.HashPassword(user, req.Password!);
        db.Users.Add(user);
        db.Settings.Add(new Setting { Key = Setting.DefaultVatRate, Value = "20" });
        await db.SaveChangesAsync();
        await tx.CommitAsync();

        if (req.LoadDemo) await demo.LoadAsync(new Actor(user.Id, user.DisplayName, user.Role));
        return Result<User>.Ok(user);
    }

    /// <summary>
    /// Giriş. E-posta verildiyse sahip girişi; yoksa dükkan kodu + kullanıcı adı (çalışan). Kullanıcı bulunamasa da
    /// sahte bir özetle doğrulama yapılır: yanıt süresinden hangi hesapların var olduğu anlaşılamasın (zamanlama saldırısı).
    /// Hangi bilginin yanlış olduğu da bilerek söylenmez.
    /// </summary>
    public async Task<Result<User>> LoginAsync(LoginRequest req)
    {
        User? user;
        var email = NormalizeEmail(req.Email);
        if (email.Length > 0)
        {
            user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == email);
        }
        else
        {
            var code = ShopCodes.Normalize(req.ShopCode);
            var userName = NormalizeUserName(req.UserName);
            user = await db.Users.IgnoreQueryFilters()
                .Where(u => u.UserName == userName && db.Shops.Any(s => s.Id == u.ShopId && s.Code == code))
                .FirstOrDefaultAsync();
        }

        var check = hasher.VerifyHashedPassword(user ?? DummyUser, user?.PasswordHash ?? DummyHash, req.Password ?? "");
        if (user is null || check == PasswordVerificationResult.Failed)
            return Result<User>.Fail(LoginFailed, StatusCodes.Status401Unauthorized);
        if (!user.IsActive)
            return Result<User>.Fail("Bu hesap devre dışı bırakılmış. Dükkan sahibiyle görüşün.", StatusCodes.Status403Forbidden);

        shopContext.Use(user.ShopId);
        // Hash algoritması güncellendiyse şifreyi yeni algoritmayla yeniden sakla.
        if (check == PasswordVerificationResult.SuccessRehashNeeded)
            user.PasswordHash = hasher.HashPassword(user, req.Password!);

        user.LastLoginAt = DateTime.UtcNow; // Çalışanlar sayfasında "son giriş" olarak görünür
        await db.SaveChangesAsync();
        return Result<User>.Ok(user);
    }

    public async Task<Result<User>> ChangePasswordAsync(Actor actor, ChangePasswordRequest req)
    {
        var user = await db.Users.FindAsync(actor.Id);
        if (user is null) return Result<User>.Fail("Oturum bulunamadı.", StatusCodes.Status401Unauthorized);
        if (hasher.VerifyHashedPassword(user, user.PasswordHash, req.Current ?? "") == PasswordVerificationResult.Failed)
            return Result<User>.Fail("Mevcut şifre hatalı.");
        if (ValidatePassword(req.Next) is { } e) return Result<User>.Fail(e);

        user.PasswordHash = hasher.HashPassword(user, req.Next!);
        user.SecurityStamp = User.NewStamp(); // diğer cihazlardaki oturumlar kapanır
        await db.SaveAuditedAsync(actor, "user.password", () => $"Şifre değiştirildi: {user.UserName}", undoable: false);
        return Result<User>.Ok(user);
    }

    /// <summary>Oturum çerezini yazar. Çerezde kullanıcı kimliği, dükkanı, rolü ve güvenlik damgası bulunur.</summary>
    public static Task SignInAsync(HttpContext ctx, User u)
    {
        var claims = new List<Claim>
        {
            new(ClaimTypes.NameIdentifier, u.Id.ToString()),
            new(ClaimTypes.Name, u.UserName),
            new(Actor.Claims.DisplayName, u.DisplayName),
            new(ClaimTypes.Role, u.Role.ToString()),
            new(Actor.Claims.SecurityStamp, u.SecurityStamp),
            new(Actor.Claims.Shop, u.ShopId.ToString()),
            new(Actor.Claims.Permissions, ((int)u.Permissions).ToString()),
        };
        if (u.Email is { } email) claims.Add(new Claim(ClaimTypes.Email, email));
        var identity = new ClaimsIdentity(claims, CookieAuthenticationDefaults.AuthenticationScheme);
        return ctx.SignInAsync(CookieAuthenticationDefaults.AuthenticationScheme, new ClaimsPrincipal(identity),
            new AuthenticationProperties { IsPersistent = true });
    }
}

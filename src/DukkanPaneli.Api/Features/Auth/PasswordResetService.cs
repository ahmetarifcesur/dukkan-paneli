using System.Security.Cryptography;
using System.Text;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using DukkanPaneli.Api.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Auth;

public sealed record ForgotPasswordRequest(string? Email);

/// <summary>
/// "Şifremi unuttum" işini isteğin dışında, arka planda yapar. Böylece yanıt, e-posta kayıtlı olsun olmasın aynı
/// sürede ve aynı içerikle döner (yanıt süresinden ya da SMTP hatasından kayıtlı e-postalar anlaşılamaz).
/// Hata olursa loglanır; kullanıcıya hep aynı yanıt gider.
/// </summary>
public sealed class PasswordResetQueue(IServiceScopeFactory scopes, ILogger<PasswordResetQueue> log)
{
    public void Enqueue(string? email, string baseUrl) => _ = Task.Run(async () =>
    {
        try
        {
            using var scope = scopes.CreateScope();
            await scope.ServiceProvider.GetRequiredService<PasswordResetService>().RequestAsync(email, baseUrl);
        }
        catch (Exception e)
        {
            log.LogError(e, "Şifre sıfırlama e-postası gönderilemedi.");
        }
    });
}
public sealed record ResetPasswordRequest(string? Token, string? Password);

/// <summary>
/// "Şifremi unuttum": dükkan sahibinin e-postasına tek kullanımlık, 1 saat geçerli bir bağlantı gönderilir.
/// Çalışanların e-postası yoktur; onların şifresini sahip Çalışanlar sayfasından sıfırlar.
/// </summary>
public sealed class PasswordResetService(AppDb db, ShopContext shopContext, IPasswordHasher<User> hasher, IEmailSender email)
{
    public static readonly TimeSpan Lifetime = TimeSpan.FromHours(1);

    /// <summary>Kayıtlı olsun olmasın aynı yanıt verilir: bu ekrandan hangi e-postaların kayıtlı olduğu öğrenilemesin.</summary>
    public const string SameAnswer = "E-posta adresi kayıtlıysa şifre sıfırlama bağlantısı gönderildi.";

    public const string InvalidToken = "Bağlantı geçersiz ya da süresi dolmuş. Yeniden şifre sıfırlama isteyin.";

    /// <param name="baseUrl">Bağlantının başı, ör. "https://dukkan.example" (sonunda / olmadan).</param>
    public async Task RequestAsync(string? emailAddress, string baseUrl, CancellationToken ct = default)
    {
        var address = AuthService.NormalizeEmail(emailAddress);
        if (address.Length == 0) return;
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Email == address && u.IsActive, ct);
        if (user is null) return;

        // Yeni istek, kullanılmamış eski bağlantıları geçersiz kılar.
        await db.PasswordResetTokens.Where(t => t.UserId == user.Id && t.UsedAt == null).ExecuteDeleteAsync(ct);

        var token = Base64Url(RandomNumberGenerator.GetBytes(32));
        var now = DateTime.UtcNow;
        db.PasswordResetTokens.Add(new PasswordResetToken { UserId = user.Id, TokenHash = Hash(token), CreatedAt = now, ExpiresAt = now + Lifetime });
        await db.SaveChangesAsync(ct);

        await email.SendAsync(user.Email!, "Dükkan Paneli — şifre sıfırlama", $"""
            Merhaba {user.DisplayName},

            Şifrenizi sıfırlamak için aşağıdaki bağlantıyı açın. Bağlantı 1 saat geçerlidir ve bir kez kullanılabilir:

            {baseUrl}/#sifre-sifirla?token={token}

            Bu isteği siz yapmadıysanız bu e-postayı yok sayın; şifreniz değişmez.
            """, ct);
    }

    public async Task<OpResult> ResetAsync(ResetPasswordRequest req, CancellationToken ct = default)
    {
        if (AuthService.ValidatePassword(req.Password) is { } error) return OpResult.Fail(error);
        var hash = Hash(req.Token ?? "");
        var now = DateTime.UtcNow;
        var token = await db.PasswordResetTokens.FirstOrDefaultAsync(t => t.TokenHash == hash, ct);
        if (token is null || token.UsedAt is not null || token.ExpiresAt <= now) return OpResult.Fail(InvalidToken);
        var user = await db.Users.IgnoreQueryFilters().FirstOrDefaultAsync(u => u.Id == token.UserId && u.IsActive, ct);
        if (user is null) return OpResult.Fail(InvalidToken);

        shopContext.Use(user.ShopId); // şifre değişikliği kullanıcının dükkanının geçmişine yazılır
        token.UsedAt = now;
        user.PasswordHash = hasher.HashPassword(user, req.Password!);
        user.SecurityStamp = User.NewStamp(); // açık oturumlar kapanır
        var log = await db.SaveAuditedAsync(new Actor(user.Id, user.DisplayName, user.Role), "user.password-reset",
            () => $"Şifre e-postadaki bağlantıyla sıfırlandı: {user.UserName}", undoable: false, ct: ct);
        return OpResult.Ok(log);
    }

    private static string Hash(string token) => Convert.ToHexString(SHA256.HashData(Encoding.UTF8.GetBytes(token)));

    private static string Base64Url(byte[] bytes) => Convert.ToBase64String(bytes).TrimEnd('=').Replace('+', '-').Replace('/', '_');
}

using DukkanPaneli.Api.Data;

namespace DukkanPaneli.Api.Features.Auth;

// İstek gövdeleri (request). Alanlar nullable: eksik alanı servis doğrular ve Türkçe hata döndürür.
/// <summary>Yeni dükkan açma (kayıt). Açan kişi dükkanın sahibi olur.</summary>
public sealed record RegisterRequest(string? ShopName, string? DisplayName, string? Email, string? Password, bool LoadDemo);

/// <summary>Giriş: sahip <c>Email</c> ile; çalışan <c>ShopCode</c> + <c>UserName</c> ile. İkisinde de şifre.</summary>
public sealed record LoginRequest(string? Email, string? ShopCode, string? UserName, string? Password);
public sealed record ChangePasswordRequest(string? Current, string? Next);
public sealed record CreateUserRequest(string? UserName, string? DisplayName, Role Role, string? Password, StaffPermissions? Permissions = null);
/// <param name="Permissions">Boşsa değişmez.</param>
public sealed record UpdateUserRequest(string? DisplayName, Role Role, bool IsActive, string? NewPassword, StaffPermissions? Permissions = null);

// Yanıtlar (DTO). Varlığı (entity) doğrudan döndürmüyoruz: PasswordHash gibi alanlar dışarı sızmasın.
public sealed record MeDto(int Id, string UserName, string DisplayName, Role Role, string? Email, StaffPermissions Permissions)
{
    public static MeDto From(User u) => new(u.Id, u.UserName, u.DisplayName, u.Role, u.Email, u.Permissions);
}

/// <summary>Oturumdaki dükkan. ReadOnly: deneme/abonelik bitti, değişiklik yapılamaz.</summary>
public sealed record ShopDto(string Name, string Code, DateTime TrialEndsAt, DateTime? SubscriptionEndsAt, bool ReadOnly)
{
    public static ShopDto From(Shop s) => new(s.Name, s.Code, s.TrialEndsAt, s.SubscriptionEndsAt, !s.IsOpenAt(DateTime.UtcNow));
}

public sealed record SalesStatsDto(int Count, decimal Total);

/// <summary>Kullanıcı ve satış özeti (Çalışanlar sayfası). Today/Month: iptal edilmemiş satışlar.</summary>
public sealed record UserDto(int Id, string UserName, string DisplayName, Role Role, bool IsActive, DateTime CreatedAt,
    DateTime? LastLoginAt, SalesStatsDto Today, SalesStatsDto Month, DateTime? LastSaleAt, StaffPermissions Permissions);

/// <summary>Oturum durumu: giriş yapılmadıysa User ve Shop boş. IsPlatformAdmin: "Dükkanlar" ekranı gösterilsin mi.</summary>
public sealed record AuthStatusDto(MeDto? User, ShopDto? Shop, bool IsPlatformAdmin = false);

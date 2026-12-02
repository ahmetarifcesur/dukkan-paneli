using System.Text.Json.Serialization;

namespace DukkanPaneli.Api.Data;

public class User : IShopOwned
{
    [JsonIgnore] public int ShopId { get; set; }
    public int Id { get; set; }
    public string UserName { get; set; } = "";

    /// <summary>Giriş e-postası (küçük harf). Sahipte zorunlu, çalışanlarda boş; doluysa bütün sitede benzersizdir.</summary>
    public string? Email { get; set; }
    public string DisplayName { get; set; } = "";
    public string PasswordHash { get; set; } = "";
    public Role Role { get; set; }
    public bool IsActive { get; set; } = true;

    /// <summary>Çalışanın ek yetkileri (sahipte anlamı yok: sahip her şeyi yapar). Değişince oturumları kapanır.</summary>
    public StaffPermissions Permissions { get; set; } = StaffPermissionDefaults.Default;

    /// <summary>
    /// Şifre, rol ya da aktiflik değişince yenilenir. Oturum çerezindeki değerle eşleşmeyen
    /// oturumlar her istekte reddedilir (bkz. AuthSetup.ValidateSessionAsync).
    /// </summary>
    public string SecurityStamp { get; set; } = NewStamp();

    /// <summary>
    /// Platform yöneticisi (sitenin sahibi): bütün dükkanları yönetir. Yalnızca sunucu komutuyla verilir
    /// (<c>platform-admin e-posta</c>); kayıtla ya da yapılandırmayla kazanılamaz.
    /// </summary>
    public bool IsPlatformAdmin { get; set; }

    public DateTime CreatedAt { get; set; }
    public DateTime? LastLoginAt { get; set; }

    public static string NewStamp() => Guid.NewGuid().ToString("N");
}

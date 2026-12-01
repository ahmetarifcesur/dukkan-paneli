namespace DukkanPaneli.Api.Data;

/// <summary>
/// "Şifremi unuttum" bağlantısının belirteci. Belirtecin kendisi değil, SHA-256 özeti saklanır: veritabanı sızsa bile
/// bağlantılar kullanılamaz. Dükkana bağlı değildir (oturum açılmadan kullanılır), bu yüzden IShopOwned değil.
/// </summary>
public class PasswordResetToken
{
    public int Id { get; set; }
    public int UserId { get; set; }
    public string TokenHash { get; set; } = "";
    public DateTime CreatedAt { get; set; }
    public DateTime ExpiresAt { get; set; }
    public DateTime? UsedAt { get; set; }
}

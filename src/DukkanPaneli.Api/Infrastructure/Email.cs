using System.Net;
using System.Net.Mail;

namespace DukkanPaneli.Api.Infrastructure;

/// <summary>E-posta gönderimi. Servisler nasıl gönderildiğini bilmez; yapılandırmaya göre dosya ya da SMTP seçilir.</summary>
public interface IEmailSender
{
    Task SendAsync(string to, string subject, string body, CancellationToken ct = default);
}

/// <summary>
/// Geliştirme için: e-postayı göndermek yerine App_Data/mails klasörüne metin dosyası olarak yazar ve yolunu loglar.
/// Şifre sıfırlama bağlantısını oradan açabilirsiniz.
/// </summary>
public sealed class FileEmailSender(IWebHostEnvironment env, ILogger<FileEmailSender> log) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        var dir = Path.Combine(env.ContentRootPath, "App_Data", "mails");
        Directory.CreateDirectory(dir);
        var path = Path.Combine(dir, $"{DateTime.Now:yyyyMMdd-HHmmss}-{Guid.NewGuid():N}.txt");
        await File.WriteAllTextAsync(path, $"Kime: {to}\nKonu: {subject}\n\n{body}\n", ct);
        log.LogInformation("E-posta dosyaya yazıldı (SMTP ayarlı değil): {Path}", path);
    }
}

/// <summary>
/// Yayın için: SMTP sunucusuyla gönderir. Ayarlar (ortam değişkeni örnekleri):
/// <c>Email__Smtp__Host</c>, <c>Email__Smtp__Port</c> (varsayılan 587), <c>Email__Smtp__User</c>,
/// <c>Email__Smtp__Password</c>, <c>Email__From</c>.
/// </summary>
public sealed class SmtpEmailSender(IConfiguration config) : IEmailSender
{
    public async Task SendAsync(string to, string subject, string body, CancellationToken ct = default)
    {
        using var client = new SmtpClient(config["Email:Smtp:Host"], config.GetValue("Email:Smtp:Port", 587))
        {
            EnableSsl = config.GetValue("Email:Smtp:Ssl", true),
            Credentials = config["Email:Smtp:User"] is { Length: > 0 } user
                ? new NetworkCredential(user, config["Email:Smtp:Password"])
                : null,
        };
        using var message = new MailMessage(config["Email:From"] ?? config["Email:Smtp:User"]!, to, subject, body);
        await client.SendMailAsync(message, ct);
    }
}

public static class EmailSetup
{
    /// <summary>
    /// Email:Smtp:Host ayarlıysa SMTP, değilse dosyaya yazan gönderici. Yayında App:PublicUrl zorunludur: e-postadaki
    /// bağlantılar ona göre kurulur (aksi hâlde isteğin Host başlığına güvenmek gerekirdi).
    /// </summary>
    public static IServiceCollection AddDukkanEmail(this IServiceCollection services, IConfiguration config, IWebHostEnvironment env)
    {
        if (!env.IsDevelopment() && config["App:PublicUrl"] is not { Length: > 0 })
            throw new InvalidOperationException("App:PublicUrl ayarı yok (ör. App__PublicUrl=https://dukkan.example). Bkz. README > Yayına alırken.");
        return config["Email:Smtp:Host"] is { Length: > 0 }
            ? services.AddSingleton<IEmailSender, SmtpEmailSender>()
            : services.AddSingleton<IEmailSender, FileEmailSender>();
    }
}

using Microsoft.AspNetCore.Hosting;
using DukkanPaneli.Api.Infrastructure;
using Microsoft.AspNetCore.Mvc.Testing;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;

namespace DukkanPaneli.Tests.Support;

/// <summary>
/// Uygulamayı bellekte, gerçek bir HTTP hattıyla çalıştırır. Her örnek PostgreSQL sunucusunda kendi geçici
/// veritabanını (dukkan_test_…) açar ve kapanırken siler; böylece testler birbirini etkilemez.
/// Program.cs'teki MigrateAsync tabloları bu veritabanında oluşturur.
///
/// Sunucu bağlantısı için bkz. <see cref="TestDatabase"/>.
/// </summary>
/// <param name="environment">Varsayılan "Development". Yayın davranışını denemek için "Production".</param>
/// <param name="settings">Ek ayarlar, ör. { "Platform:AdminEmails", "..." }.</param>
public sealed class TestApp(string environment = "Development", Dictionary<string, string>? settings = null) : WebApplicationFactory<Program>
{
    private readonly TestDatabase _db = new();

    /// <summary>Uygulamanın "gönderdiği" e-postalar (gerçekten gönderilmez).</summary>
    public CapturingEmailSender Emails { get; } = new();

    /// <summary>Bu örneğin test veritabanının bağlantı metni.</summary>
    public string ConnectionString => _db.ConnectionString;

    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseEnvironment(environment);
        builder.UseSetting("ConnectionStrings:Default", ConnectionString);
        foreach (var (key, value) in settings ?? []) builder.UseSetting(key, value);
        builder.ConfigureTestServices(s => s.AddSingleton<IEmailSender>(Emails));
    }

    /// <summary>Çerezleri saklayan ve CSRF başlığını gönderen istemci (tarayıcı gibi davranır).</summary>
    public HttpClient Client()
    {
        var c = CreateClient(new WebApplicationFactoryClientOptions { HandleCookies = true });
        c.DefaultRequestHeaders.Add("X-Requested-With", "dukkan");
        return c;
    }

    /// <summary>Test veritabanında doğrudan bir SQL komutu çalıştırır (ör. deneme süresini geçmişe çekmek).</summary>
    public Task Sql(string sql) => _db.Sql(sql);

    protected override void Dispose(bool disposing)
    {
        base.Dispose(disposing);
        if (disposing) _db.Dispose();
    }
}

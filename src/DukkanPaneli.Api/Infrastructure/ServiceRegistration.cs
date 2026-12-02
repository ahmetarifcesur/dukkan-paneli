using System.Text.Json.Serialization;
using DukkanPaneli.Api.Common;
using DukkanPaneli.Api.Data;
using DukkanPaneli.Api.Features.Admin;
using DukkanPaneli.Api.Features.Auth;
using DukkanPaneli.Api.Features.Calendar;
using DukkanPaneli.Api.Features.Catalog;
using DukkanPaneli.Api.Features.Customers;
using DukkanPaneli.Api.Features.Dashboard;
using DukkanPaneli.Api.Features.Finance;
using DukkanPaneli.Api.Features.History;
using DukkanPaneli.Api.Features.Platform;
using DukkanPaneli.Api.Features.Reports;
using DukkanPaneli.Api.Features.Sales;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Infrastructure;

/// <summary>Bağımlılık enjeksiyonu (DI) kayıtları ve uç noktaların bağlanması.</summary>
public static class ServiceRegistration
{
    /// <summary>
    /// Veritabanı: PostgreSQL. Bağlantı "ConnectionStrings:Default" ayarından okunur; yerelde
    /// <c>dotnet user-secrets</c>, sunucuda <c>ConnectionStrings__Default</c> ortam değişkeni (bkz. README).
    /// Testler her test için geçici bir veritabanı verir (bkz. tests/…/TestApp.cs).
    /// </summary>
    public static IServiceCollection AddDukkanDatabase(this IServiceCollection services, IConfiguration config, IWebHostEnvironment env)
    {
        Directory.CreateDirectory(Path.Combine(env.ContentRootPath, "App_Data")); // oturum anahtarları ve geliştirme e-postaları
        var connectionString = config.GetConnectionString("Default") is { Length: > 0 } cs
            ? cs
            : throw new InvalidOperationException("ConnectionStrings:Default ayarı yok. Bkz. README > Kurulum.");
        return services.AddDbContext<AppDb>(o => o.UseNpgsql(connectionString));
    }

    /// <summary>
    /// Servisler "scoped" kaydedilir: her HTTP isteği kendi örneğini (ve kendi AppDb'sini) alır.
    /// Uç noktalar servisleri parametre olarak ister, ASP.NET Core bunları otomatik verir.
    /// </summary>
    public static IServiceCollection AddDukkanServices(this IServiceCollection services)
    {
        services.ConfigureHttpJsonOptions(o =>
        {
            o.SerializerOptions.Converters.Add(new StaffPermissionsJsonConverter()); // enum dönüştürücüsünden önce: bayraklar dizi olarak
            o.SerializerOptions.Converters.Add(new JsonStringEnumConverter());
            o.SerializerOptions.Converters.Add(new CleanDecimalConverter());
        });

        services.AddHttpContextAccessor();
        services.AddScoped<ShopContext>(); // bu isteğin dükkanı (oturum çerezinden); AppDb süzmeyi buna göre yapar
        services.AddScoped<AuthService>();
        services.AddScoped<PasswordResetService>();
        services.AddSingleton<PasswordResetQueue>();
        services.AddScoped<UserService>();
        services.AddScoped<ProductService>();
        services.AddScoped<StockService>();
        services.AddScoped<SupplierService>();
        services.AddScoped<SaleService>();
        services.AddScoped<CashService>();
        services.AddScoped<CustomerService>();
        services.AddScoped<DebtService>();
        services.AddScoped<CalendarService>();
        services.AddScoped<DashboardService>();
        services.AddScoped<HistoryService>();
        services.AddScoped<ReportService>();
        services.AddScoped<AdminService>();
        services.AddScoped<DemoDataService>();
        services.AddScoped<PlatformAdmins>();
        services.AddScoped<PlatformService>();
        return services;
    }

    public static void MapDukkanEndpoints(this IEndpointRouteBuilder app)
    {
        app.MapAuthEndpoints();
        app.MapDashboardEndpoints();
        app.MapCatalogEndpoints();
        app.MapSalesEndpoints();
        app.MapFinanceEndpoints();
        app.MapCustomerEndpoints();
        app.MapCalendarEndpoints();
        app.MapHistoryEndpoints();
        app.MapReportEndpoints();
        app.MapAdminEndpoints();
        app.MapPlatformEndpoints();
        app.MapFallback("/api/{**rest}", () => HttpResults.Fail("Bulunamadı.", StatusCodes.Status404NotFound));
    }
}

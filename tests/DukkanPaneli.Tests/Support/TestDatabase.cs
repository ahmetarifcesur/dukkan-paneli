using Npgsql;

namespace DukkanPaneli.Tests.Support;

/// <summary>
/// PostgreSQL sunucusunda testlik geçici bir veritabanı adı ve bağlantısı. Veritabanını uygulamanın MigrateAsync'i
/// oluşturur; Dispose onu siler. Sunucu bağlantısı DUKKAN_TEST_PG ortam değişkeninden okunur (veritabanı oluşturma
/// yetkisi olan bir kullanıcı); yoksa CI'daki varsayılan kullanılır (bkz. .github/workflows/ci.yml).
/// </summary>
public sealed class TestDatabase : IDisposable
{
    private static readonly string ServerConnection =
        Environment.GetEnvironmentVariable("DUKKAN_TEST_PG") is { Length: > 0 } cs
            ? cs
            : "Host=localhost;Port=5432;Database=postgres;Username=postgres;Password=postgres";

    private readonly string _name = $"dukkan_test_{Guid.NewGuid():N}";

    public string ConnectionString => new NpgsqlConnectionStringBuilder(ServerConnection) { Database = _name, Pooling = false }.ToString();

    /// <summary>Doğrudan bir SQL komutu çalıştırır (ör. deneme süresini geçmişe çekmek).</summary>
    public async Task Sql(string sql)
    {
        await using var c = new NpgsqlConnection(ConnectionString);
        await c.OpenAsync();
        await using var cmd = new NpgsqlCommand(sql, c);
        await cmd.ExecuteNonQueryAsync();
    }

    public void Dispose()
    {
        try
        {
            using var c = new NpgsqlConnection(new NpgsqlConnectionStringBuilder(ServerConnection) { Pooling = false }.ToString());
            c.Open();
            using var cmd = new NpgsqlCommand($"DROP DATABASE IF EXISTS \"{_name}\" WITH (FORCE)", c);
            cmd.ExecuteNonQuery();
        }
        catch (NpgsqlException) { /* geçici veritabanı; silinemezse sorun değil */ }
    }
}

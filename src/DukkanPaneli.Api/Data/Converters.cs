using Microsoft.EntityFrameworkCore.Storage.ValueConversion;

namespace DukkanPaneli.Api.Data;

/// <summary>
/// Zaman damgaları UTC saklanır (PostgreSQL timestamptz). Npgsql yalnızca UTC kabul eder; yazarken UTC'ye çeviriyor,
/// okurken UTC olarak işaretliyoruz. Aksi hâlde JSON'a "Z" eki olmadan yazılabilir ve tarayıcı yerel saat sanar.
/// </summary>
public sealed class UtcDateTimeConverter() : ValueConverter<DateTime, DateTime>(
    v => v.ToUniversalTime(),
    v => DateTime.SpecifyKind(v, DateTimeKind.Utc));

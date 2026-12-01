using System.Text;
using DukkanPaneli.Api.Data;
using Microsoft.EntityFrameworkCore;

namespace DukkanPaneli.Api.Features.Auth;

/// <summary>
/// Dükkan kodu: çalışanların girişte yazdığı kısa, okunabilir ad ("Şarküteri Çiçek" → "sarkuteri-cicek").
/// Aynı adlı ikinci dükkana "-2", üçüncüsüne "-3" eklenir.
/// </summary>
public static class ShopCodes
{
    public const int MaxLength = 30;

    public static string Normalize(string? code) => (code ?? "").Trim().ToLowerInvariant();

    public static string Slugify(string? name)
    {
        var sb = new StringBuilder();
        foreach (var ch in (name ?? "").ToLower(new System.Globalization.CultureInfo("tr-TR")))
        {
            var c = ch switch { 'ç' => 'c', 'ğ' => 'g', 'ı' => 'i', 'ö' => 'o', 'ş' => 's', 'ü' => 'u', 'â' => 'a', 'î' => 'i', 'û' => 'u', _ => ch };
            if (c is >= 'a' and <= 'z' or >= '0' and <= '9') sb.Append(c);
            else if (sb.Length > 0 && sb[^1] != '-') sb.Append('-');
        }
        var slug = sb.ToString();
        if (slug.Length > MaxLength) slug = slug[..MaxLength];
        slug = slug.Trim('-');
        return slug.Length == 0 ? "dukkan" : slug;
    }

    /// <summary>Addan üretilen kodu, kullanılmıyorsa olduğu gibi; kullanılıyorsa ilk boş "-N" ekiyle döndürür.</summary>
    public static async Task<string> UniqueAsync(AppDb db, string? name, CancellationToken ct = default)
    {
        var slug = Slugify(name);
        var taken = await db.Shops.AsNoTracking()
            .Where(s => s.Code == slug || s.Code.StartsWith(slug + "-"))
            .Select(s => s.Code).ToListAsync(ct);
        if (!taken.Contains(slug)) return slug;
        var n = 2;
        while (taken.Contains($"{slug}-{n}")) n++;
        return $"{slug}-{n}";
    }
}

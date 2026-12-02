using System.Text.Json;
using System.Text.Json.Serialization;

namespace DukkanPaneli.Api.Data;

/// <summary>
/// Çalışan başına ek yetkiler (bayrak). Sahip her zaman hepsine sahiptir (bkz. <see cref="Common.Actor.Can"/>).
/// Veritabanında metin ("CreditSale, CollectPayment"), JSON'da Türkçe dizi (["VeresiyeYazar", "TahsilatAlir"]) olarak durur.
/// </summary>
[Flags]
public enum StaffPermissions
{
    None = 0,
    /// <summary>Veresiye satış yazabilir.</summary>
    [JsonStringEnumMemberName("VeresiyeYazar")] CreditSale = 1,
    /// <summary>Müşteriden tahsilat alabilir (kasaya gelir yazılır).</summary>
    [JsonStringEnumMemberName("TahsilatAlir")] CollectPayment = 2,
    /// <summary>Müşterilerin bakiyesini ve hesap dökümünü görebilir.</summary>
    [JsonStringEnumMemberName("BakiyeGorur")] ViewCustomerBalances = 4,
    /// <summary>Borç sınırını aşan veresiye satışı onaylayabilir.</summary>
    [JsonStringEnumMemberName("SinirAsar")] ExceedCreditLimit = 8,
}

public static class StaffPermissionDefaults
{
    /// <summary>Yeni çalışanın yetkileri: veresiye yazar ve tahsilat alır; bakiyeleri görmez, sınırı aşamaz.</summary>
    public const StaffPermissions Default = StaffPermissions.CreditSale | StaffPermissions.CollectPayment;
}

/// <summary>Bayrakları JSON'da Türkçe adlardan oluşan bir diziye çevirir (arayüz kutucuklarla çalışır).</summary>
public sealed class StaffPermissionsJsonConverter : JsonConverter<StaffPermissions>
{
    private static readonly (StaffPermissions Flag, string Name)[] Names =
    [
        (StaffPermissions.CreditSale, "VeresiyeYazar"),
        (StaffPermissions.CollectPayment, "TahsilatAlir"),
        (StaffPermissions.ViewCustomerBalances, "BakiyeGorur"),
        (StaffPermissions.ExceedCreditLimit, "SinirAsar"),
    ];

    public override StaffPermissions Read(ref Utf8JsonReader reader, Type typeToConvert, JsonSerializerOptions options)
    {
        if (reader.TokenType != JsonTokenType.StartArray) throw new JsonException("Yetkiler bir dizi olmalı.");
        var result = StaffPermissions.None;
        while (reader.Read() && reader.TokenType != JsonTokenType.EndArray)
        {
            var name = reader.GetString();
            var match = Names.FirstOrDefault(n => n.Name == name);
            if (match.Name is null) throw new JsonException($"Bilinmeyen yetki: {name}");
            result |= match.Flag;
        }
        return result;
    }

    public override void Write(Utf8JsonWriter writer, StaffPermissions value, JsonSerializerOptions options)
    {
        writer.WriteStartArray();
        foreach (var (flag, name) in Names)
            if (value.HasFlag(flag)) writer.WriteStringValue(name);
        writer.WriteEndArray();
    }
}

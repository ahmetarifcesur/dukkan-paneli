using DukkanPaneli.Api.Features.Auth;

namespace DukkanPaneli.Tests.Unit;

/// <summary>Dükkan kodu: çalışanların girişte yazdığı kısa, okunabilir ad.</summary>
public class ShopCodeTests
{
    [Theory]
    [InlineData("Şarküteri Çiçek", "sarkuteri-cicek")]
    [InlineData("  Merkez   Bakkal!! ", "merkez-bakkal")]
    [InlineData("İĞDE Gıda & Ötesi", "igde-gida-otesi")]
    [InlineData("  ", "dukkan")]
    [InlineData("???", "dukkan")]
    [InlineData("Çok çok çok uzun bir dükkan adı ki otuz karakteri geçer", "cok-cok-cok-uzun-bir-dukkan-ad")]
    public void Addan_kod_uretilir(string name, string expected) => Assert.Equal(expected, ShopCodes.Slugify(name));

    [Fact]
    public void Kod_tire_ile_bitmez() => Assert.False(ShopCodes.Slugify("Çok çok çok uzun bir dükkan a-b").EndsWith('-'));
}

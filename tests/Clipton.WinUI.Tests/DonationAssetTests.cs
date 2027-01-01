using System.Security.Cryptography;
using Clipton.WinUI;

namespace Clipton.WinUI.Tests;

public sealed class DonationAssetTests
{
    [Fact]
    public void DonationImage_IsUnmodifiedOfficialLocalAsset()
    {
        var path = AppAssets.DonationImagePath;
        Assert.Equal(Path.Combine(AppContext.BaseDirectory, "Assets", "BuyMeACoffee.png"), path);
        Assert.True(File.Exists(path), "The official brand image must be copied with app content.");
        Assert.Equal("7EE5BD18F7BDACAE90D11ABC9E810F6D41C8C8B149F50DDC96AFEB28D3D08149",
            Convert.ToHexString(SHA256.HashData(File.ReadAllBytes(path))));
    }

    [Theory]
    [InlineData("ja")]
    [InlineData("en")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public void DonationAsset_AttributionIsAvailable(string locale)
    {
        var notices = LegalDocuments.Load(LegalDocuments.ThirdPartyNotices, locale);
        Assert.NotNull(notices);
        Assert.Contains("Buy Me a Coffee brand asset", notices);
        Assert.Contains("https://buymeacoffee.com/brand", notices);
    }
}

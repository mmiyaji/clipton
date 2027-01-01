using Clipton.Core;
using Clipton.WinUI;
namespace Clipton.WinUI.Tests;
public sealed class RichTextHistoryIconTests
{
    [Theory]
    [InlineData(ClipboardFormatKind.Html)]
    [InlineData(ClipboardFormatKind.RichText)]
    public void RichTextUsesLucideVectorAcrossMenuAndHistory(ClipboardFormatKind format)
    {
        var root = Path.Combine(Path.GetTempPath(), "CliptonRichTextGlyphTests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(root, isSafeMode: true);
        var rich = new ClipboardSnapshot("rich", DateTimeOffset.UtcNow, [ClipboardFormatKind.Text, format], text: "Formatted document");
        var plain = new ClipboardSnapshot("plain", DateTimeOffset.UtcNow.AddSeconds(-1), [ClipboardFormatKind.Text], text: "Plain document");
        runtime.History.Add(plain);
        runtime.History.Add(rich);
        var items = runtime.BuildQuickMenuItemsForDisplay(includeSearchCommand: true);
        var item = Assert.Single(items, x => x.KindLabel == "R");
        Assert.Equal(RichTextIcon.Marker, item.IconGlyph);
        Assert.Null(item.IconFontFamily);
        Assert.Contains(runtime.CreateHistoryItemViewModel(rich).FormatSummary, item.Subtitle);
        Assert.Equal(item.IconGlyph, runtime.CreateHistoryItemViewModel(rich).IconGlyph);
        var plainItem = Assert.Single(items, x => x.KindLabel == "T");
        Assert.Equal("Aa", plainItem.IconGlyph);
        Assert.Equal("Segoe UI", plainItem.IconFontFamily);
        Assert.NotEqual(item.IconGlyph, runtime.CreateHistoryItemViewModel(plain).IconGlyph);
    }
    [Fact]
    public void LucideLicenseIsEmbeddedForAllLanguages()
    {
        foreach (var locale in LocalizationCatalog.SupportedLocales)
        {
            var notice = LegalDocuments.Load(LegalDocuments.ThirdPartyNotices, locale.Code);
            Assert.NotNull(notice);
            Assert.Contains("Copyright (c) 2026 Lucide Icons and Contributors", notice);
            Assert.Contains("ISC License", notice);
            Assert.Contains("https://github.com/lucide-icons/lucide/blob/main/icons/text-initial.svg", notice);
            Assert.Contains("Permission to use, copy, modify, and/or distribute this software", notice);
        }
    }
}
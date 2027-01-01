using Clipton.WinUI;
using System.Globalization;

namespace Clipton.WinUI.Tests;

public sealed class CompactQuickMenuTextTests
{
    [Fact]
    public void ShortTitleAndWhitespaceStayReadable()
    {
        Assert.Equal("abc def", QuickMenuWindow.FormatMenuText(" abc\r\n\tdef "));
    }

    [Theory]
    [InlineData("\U0001F600")]
    [InlineData("e\u0301")]
    [InlineData("\U0001F468\u200d\U0001F469\u200d\U0001F467\u200d\U0001F466")]
    public void LongUnicodePreviewDoesNotSplitTextElements(string element)
    {
        var value = string.Concat(Enumerable.Repeat(element, 80));
        var lines = QuickMenuWindow.FormatMenuText(value).Split(Environment.NewLine);
        Assert.Equal(2, lines.Length);
        Assert.Equal(string.Concat(Enumerable.Repeat(element,34)), lines[0]);
        Assert.Equal(string.Concat(Enumerable.Repeat(element,33))+"\u2026", lines[1]);
    }

    [Fact]
    public void RuntimeCapAndNativePreviewPreserveEmojiClusters()
    {
        const string family = "\U0001F468\u200d\U0001F469\u200d\U0001F467\u200d\U0001F466";
        var value = string.Concat(Enumerable.Repeat(family, 80));
        var capped = CliptonRuntime.LimitMenuText(value);
        Assert.Equal(string.Concat(Enumerable.Repeat(family, 512/family.Length))+"\u2026",capped);
        var rendered = QuickMenuWindow.FormatMenuText(capped);
        Assert.All(rendered.Split(Environment.NewLine), line => Assert.All(
            StringInfo.GetTextElementEnumerator(line).SelectUntilEnd(), cluster => Assert.True(cluster==family || cluster=="\u2026")));
    }
}
internal static class TextElementTestExtensions
{
    public static IEnumerable<string> SelectUntilEnd(this TextElementEnumerator value)
    {
        while(value.MoveNext()) yield return value.GetTextElement();
    }
}

using Clipton.Core;
using Clipton.WinUI;

namespace Clipton.WinUI.Tests;

public sealed class HistoryDetailRegressionTests
{
    [Fact]
    public async Task CopyHistory_PublishesOriginalSelectedPayloadOnly_AndDoesNotRemoveOrPaste()
    {
        using var runtime = new CliptonRuntime(CreateTestRoot(), isSafeMode: true);
        var selected = TextSnapshot("selected", "First\nSecond");
        runtime.History.Add(selected);
        runtime.History.Add(TextSnapshot("other", "other"));
        var writes = new List<ClipboardSnapshot>();
        bool Publish(ClipboardSnapshot value)
        {
            writes.Add(value);
            return true;
        }
        Assert.True(await runtime.CopyHistoryItemAsync(selected.Id, Publish));
        Assert.Same(selected, Assert.Single(writes));
        Assert.Equal("First\nSecond", writes[0].Text);
        Assert.NotNull(runtime.History.Find(selected.Id));
        Assert.False(await runtime.CopyHistoryItemAsync("missing", Publish));
        Assert.False(await runtime.CopyHistoryItemAsync(selected.Id, _ => false));
        Assert.False(await runtime.CopyHistoryItemAsync(selected.Id, _ => throw new InvalidOperationException()));
        runtime.ConfigureHistoryAccessLock("2468", timeoutMinutes: 15);
        runtime.LockHistoryAccess();
        Assert.False(await runtime.CopyHistoryItemAsync(selected.Id, Publish));
        Assert.Single(writes);
    }

    [Fact]
    public void DetailPreview_PreservesLineBreaks_AndNeverRevealsMaskedOrRegisteredText()
    {
        using var runtime = new CliptonRuntime(CreateTestRoot(), isSafeMode: true);
        var normal = TextSnapshot("normal", "First\nSecond");
        var secret = TextSnapshot("secret", "registered secret");
        runtime.UpsertSnippet("", "hidden title", secret.Text!);
        Assert.Equal(normal.Text, runtime.GetHistoryDetailDisplayText(normal, "fallback"));
        Assert.Equal("protected title", runtime.GetHistoryDetailDisplayText(secret, "protected title"));
        runtime.ConfigureHistoryAccessLock("2468", timeoutMinutes: 15);
        runtime.LockHistoryAccess();
        Assert.Empty(runtime.GetHistoryDetailDisplayText(normal, "fallback"));
    }

    [Fact]
    public void DetailPreview_BoundsLargeText_WithoutSplittingSurrogatePairs_AndKeepsOriginalSnapshot()
    {
        using var runtime = new CliptonRuntime(CreateTestRoot(), isSafeMode: true);
        runtime.Settings.MaskSensitiveContent = false;
        var value = new string('x', 65535) + "\U0001F680" + "tail";
        var item = TextSnapshot("large", value);
        var preview = runtime.GetHistoryDetailDisplayText(item, "fallback");
        Assert.Equal(65536, preview.Length);
        Assert.EndsWith("\u2026", preview, StringComparison.Ordinal);
        Assert.False(char.IsSurrogate(preview[^2]));
        Assert.Equal(value, item.Text);
    }

    private static ClipboardSnapshot TextSnapshot(string id, string text) =>
        new(id, DateTimeOffset.UtcNow, [ClipboardFormatKind.Text], text: text);

    private static string CreateTestRoot() =>
        Path.Combine(Path.GetTempPath(), "CliptonHistoryDetailTests", Guid.NewGuid().ToString("N"));
}

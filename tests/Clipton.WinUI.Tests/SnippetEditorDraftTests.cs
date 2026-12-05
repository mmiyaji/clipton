namespace Clipton.WinUI.Tests;

public sealed class SnippetEditorDraftTests
{
    [Theory]
    [InlineData("Work", "Reply", "Thank you", false)]
    [InlineData("Personal", "Reply", "Thank you", true)]
    [InlineData("Work", "Greeting", "Thank you", true)]
    [InlineData("Work", "Reply", "Thank you ", true)]
    public void ComparesEveryFieldToTheOriginal(string folder, string name, string text, bool changed)
        => Assert.Equal(changed, new SnippetEditorDraft("Work", "Reply", "Thank you").HasChanges(folder, name, text));

    [Fact]
    public void PrefilledNewEditorIsCleanUntilItChanges()
    {
        var draft = new SnippetEditorDraft(string.Empty, string.Empty, "Text from history");
        Assert.False(draft.HasChanges(string.Empty, string.Empty, "Text from history"));
        Assert.True(draft.HasChanges(string.Empty, "Title", "Text from history"));
    }
}

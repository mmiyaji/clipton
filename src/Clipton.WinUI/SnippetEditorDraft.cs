namespace Clipton.WinUI;

internal sealed record SnippetEditorDraft(string Folder, string Name, string Text)
{
    public bool HasChanges(string folder, string name, string text)
        => !string.Equals(Folder, folder, StringComparison.Ordinal)
            || !string.Equals(Name, name, StringComparison.Ordinal)
            || !string.Equals(Text, text, StringComparison.Ordinal);
}

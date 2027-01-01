using Clipton.Core;

namespace Clipton.Core.Tests;

public sealed class ShortcutInputPolicyTests
{
    [Theory]
    [InlineData("Search", "q", "Q")]
    [InlineData("Search", " Control + f ", "Ctrl+F")]
    [InlineData("PastePlainText", "Ctrl+T", "Ctrl+T")]
    [InlineData("ToggleCapturedAt", "D", "D")]
    [InlineData("ToggleMaskReveal", "Ctrl+K", "Ctrl+K")]
    public void ValidInputCanonicalizes(string action, string value, string expected)
    {
        Assert.True(QuickMenuShortcutPolicy.TryNormalize(action, value, out var normalized));
        Assert.Equal(expected, normalized);
    }

    [Theory]
    [InlineData("Search", "E")]
    [InlineData("Search", "1")]
    [InlineData("Search", "Esc")]
    [InlineData("Search", "Enter")]
    [InlineData("Search", "Space")]
    [InlineData("Search", "Left")]
    [InlineData("Search", "Alt+F")]
    [InlineData("Search", "Ctrl+Shift+F")]
    [InlineData("Search", "Ctrl+C")]
    [InlineData("Search", "Ctrl+V")]
    [InlineData("Search", "Ctrl+X")]
    [InlineData("Search", "Ctrl+A")]
    [InlineData("Search", "Ctrl+Z")]
    [InlineData("Search", "Ctrl+Y")]
    [InlineData("Search", "Ctrl++F")]
    [InlineData("Search", "あ")]
    [InlineData("ToggleMaskReveal", "K")]
    [InlineData("Unknown", "K")]
    public void InvalidAndReservedInputRejected(string action,string value) =>
        Assert.False(QuickMenuShortcutPolicy.TryNormalize(action,value,out _));

    [Fact]
    public void DuplicateAndGlobalConflictsNeverModifyAnyBinding()
    {
        var settings = new QuickMenuShortcutSettings();
        Assert.Equal(ShortcutInputResult.Conflict,
            QuickMenuShortcutPolicy.Change(settings, nameof(settings.Search), "T", "Shift+Alt+V"));
        Assert.Equal(ShortcutInputResult.Conflict,
            QuickMenuShortcutPolicy.Change(settings, nameof(settings.Search), "Ctrl+G", "Ctrl+G"));
        Assert.Equal(ShortcutInputResult.Invalid,
            QuickMenuShortcutPolicy.Change(settings, nameof(settings.Search), "Ctrl+C", "Shift+Alt+V"));
        Assert.Equal("Ctrl+F",settings.Search);
        Assert.Equal("T",settings.PastePlainText);
        Assert.Equal("Ctrl+M",settings.ToggleMaskReveal);
        Assert.Equal("Ctrl+D",settings.ToggleCapturedAt);
        Assert.Equal(ShortcutInputResult.Valid,
            QuickMenuShortcutPolicy.Change(settings, nameof(settings.Search), "Ctrl+G", "Shift+Alt+V"));
        Assert.Equal("Ctrl+G",settings.Search);
        Assert.True(QuickMenuShortcutPolicy.ConflictsWithGlobal(settings, "control+g"));
    }

    [Fact]
    public void NormalizeRepairsDuplicatesWithoutClobberingAnotherValidBinding()
    {
        var settings = new QuickMenuShortcutSettings {
            Search = "Ctrl+M", PastePlainText = "Control + L",
            ToggleMaskReveal = "Ctrl+M", ToggleCapturedAt = "Ctrl+D"
        };
        QuickMenuShortcutPolicy.Normalize(settings);
        Assert.Equal("Ctrl+M",settings.Search);
        Assert.Equal("Ctrl+L",settings.PastePlainText);
        Assert.Equal("Ctrl+D",settings.ToggleCapturedAt);
        Assert.Equal(4,QuickMenuShortcutPolicy.Actions.Select(action=>QuickMenuShortcutPolicy.Get(settings,action)).Distinct().Count());
        Assert.True(QuickMenuShortcutPolicy.TryNormalize(nameof(settings.ToggleMaskReveal),settings.ToggleMaskReveal,out _));
    }

    [Fact]
    public void NewCustomBindingsRoundTripWithUnchangedHintDefault()
    {
        var path = Path.Combine(Path.GetTempPath(), "clipton-shortcut-tests", Guid.NewGuid().ToString("N"), "settings.json");
        var store = new JsonSettingsStore(path);
        var settings = new CliptonSettings { QuickMenuShortcuts = new() {
            Search = "Q", PastePlainText = "Ctrl+G", ToggleMaskReveal = "Ctrl+K", ToggleCapturedAt = "B"
        }};
        store.Save(settings);
        var loaded = store.Load();
        Assert.Equal("Q",loaded.QuickMenuShortcuts.Search);
        Assert.Equal("Ctrl+G",loaded.QuickMenuShortcuts.PastePlainText);
        Assert.Equal("Ctrl+K",loaded.QuickMenuShortcuts.ToggleMaskReveal);
        Assert.Equal("B",loaded.QuickMenuShortcuts.ToggleCapturedAt);
        Assert.False(loaded.QuickMenuShowShortcutHints);
    }

    [Theory]
    [InlineData("Win+V")]
    [InlineData("Alt+F4")]
    [InlineData("Alt+Space")]
    [InlineData("Ctrl+F12")]
    [InlineData("Ctrl+C")]
    public void ReservedNewGlobalGesturesStillParseLegacyButAreNotAssignable(string value)
    {
        Assert.True(HotkeyGesture.TryParse(value,out var parsed));
        Assert.False(parsed.IsAvailableForNewAssignment());
    }

    [Theory]
    [InlineData("Shift+Alt+V")]
    [InlineData("Ctrl+Shift+V")]
    [InlineData("Ctrl+Alt+Space")]
    [InlineData("Ctrl+F24")]
    public void ExistingSafeGlobalGesturesCanBeAssigned(string value)
    {
        Assert.True(HotkeyGesture.TryParse(value,out var parsed));
        Assert.True(parsed.IsAvailableForNewAssignment());
    }
}

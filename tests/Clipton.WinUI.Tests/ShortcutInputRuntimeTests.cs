using Clipton.Core;

namespace Clipton.WinUI.Tests;

public sealed class ShortcutInputRuntimeTests
{
    [Theory]
    [InlineData(nameof(QuickMenuShortcutSettings.Search), "Ctrl+G")]
    [InlineData(nameof(QuickMenuShortcutSettings.PastePlainText), "P")]
    [InlineData(nameof(QuickMenuShortcutSettings.ToggleMaskReveal), "Ctrl+H")]
    [InlineData(nameof(QuickMenuShortcutSettings.ToggleCapturedAt), "Ctrl+J")]
    public void ResetSingleMenuShortcutPersistsItsDefaultAndKeepsOtherCustomValues(string action, string custom)
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-reset-tests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(directory, isSafeMode:true);
        Assert.Equal(ShortcutInputResult.Valid, runtime.SetQuickMenuShortcut(action, custom));
        var other = action == nameof(QuickMenuShortcutSettings.Search) ? nameof(QuickMenuShortcutSettings.PastePlainText) : nameof(QuickMenuShortcutSettings.Search);
        const string otherCustom = "Ctrl+J";
        var otherValue = custom == otherCustom ? "Ctrl+K" : otherCustom;
        Assert.Equal(ShortcutInputResult.Valid, runtime.SetQuickMenuShortcut(other, otherValue));
        Assert.Equal(ShortcutInputResult.Valid, runtime.ResetQuickMenuShortcut(action));
        var saved = new JsonSettingsStore(Path.Combine(directory,"settings.json")).Load();
        Assert.Equal(QuickMenuShortcutPolicy.DefaultFor(action), QuickMenuShortcutPolicy.Get(saved.QuickMenuShortcuts,action));
        Assert.Equal(otherValue, QuickMenuShortcutPolicy.Get(saved.QuickMenuShortcuts,other));
        Assert.Equal(HotkeyGesture.Default.ToString(), saved.Hotkey);
    }

    [Fact]
    public void MenuResetConflictAndSaveFailureNeverReassignAnotherShortcut()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-reset-tests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(directory, isSafeMode:true);
        var path = Path.Combine(directory,"settings.json");
        const string search = nameof(QuickMenuShortcutSettings.Search);
        const string plain = nameof(QuickMenuShortcutSettings.PastePlainText);
        Assert.Equal(ShortcutInputResult.Valid, runtime.SetQuickMenuShortcut(search,"Ctrl+G"));
        Assert.Equal(ShortcutInputResult.Valid, runtime.SetQuickMenuShortcut(plain,"Ctrl+F"));
        Assert.Equal(ShortcutInputResult.Conflict, runtime.ResetQuickMenuShortcut(search));
        Assert.Equal("Ctrl+G", runtime.Settings.QuickMenuShortcuts.Search);
        Assert.Equal("Ctrl+F", runtime.Settings.QuickMenuShortcuts.PastePlainText);
        Assert.Equal(ShortcutInputResult.Valid, runtime.ResetQuickMenuShortcut(plain));
        using (var locked = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Assert.Equal(ShortcutInputResult.SaveFailed, runtime.ResetQuickMenuShortcut(search));
            Assert.Equal("Ctrl+G", runtime.Settings.QuickMenuShortcuts.Search);
            Assert.Equal("Ctrl+G", new JsonSettingsStore(path).Load().QuickMenuShortcuts.Search);
        }
        Assert.Equal(ShortcutInputResult.Valid, runtime.ResetQuickMenuShortcut(search));
        Assert.Equal("Ctrl+F", new JsonSettingsStore(path).Load().QuickMenuShortcuts.Search);
    }

    [Fact]
    public void GlobalDefaultUsesTransactionalRegisterAndKeepsCustomOnConflictOrSaveFailure()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-reset-tests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(directory, isSafeMode:true);
        var path = Path.Combine(directory,"settings.json");
        var custom = "Ctrl+Shift+G";
        var original = HotkeyGesture.Default.ToString();
        Assert.Equal(ShortcutInputResult.Valid, runtime.ApplyHotkey(custom,_=>true));
        Assert.Equal(ShortcutInputResult.Conflict, runtime.ApplyHotkey(original,_=>false));
        Assert.Equal(custom,runtime.Settings.Hotkey);
        var registered = new List<string>();
        using (var locked = new FileStream(path,FileMode.Open,FileAccess.Read,FileShare.Read))
        {
            Assert.Equal(ShortcutInputResult.SaveFailed, runtime.ApplyHotkey(original,g=>{registered.Add(g.ToString());return true;}));
            Assert.Equal(new[]{original,custom},registered);
            Assert.Equal(custom,runtime.Settings.Hotkey);
        }
        Assert.Equal(ShortcutInputResult.Valid,runtime.ApplyHotkey(original,_=>true));
        Assert.Equal(original,new JsonSettingsStore(path).Load().Hotkey);
        Assert.False(runtime.HotkeyNeedsSave);
    }

    [Fact]
    public void SafeRuntimeChangesCurrentSearchCommandAndRejectsDuplicateWithoutMutation()
    {
        var directory=Path.Combine(Path.GetTempPath(),"clipton-shortcut-runtime-tests",Guid.NewGuid().ToString("N"));
        using var runtime=new CliptonRuntime(directory,isSafeMode:true);
        // No Start(), no native hotkey registration or clipboard capture.
        runtime.Settings.Locale="en";
        runtime.History.Add(new ClipboardSnapshot("fixture",DateTimeOffset.UtcNow,[ClipboardFormatKind.Text],text:"Fixture"));
        Assert.Equal(ShortcutInputResult.Valid,
            runtime.SetQuickMenuShortcut(nameof(QuickMenuShortcutSettings.Search),"Ctrl+G"));
        var search=Assert.Single(runtime.BuildQuickMenuItemsForDisplay(includeSearchCommand:true),item=>item.Title==runtime.Translate("SearchHistory"));
        Assert.Equal("Ctrl+G",search.KeyboardShortcut);
        Assert.Equal(ShortcutInputResult.Conflict,
            runtime.SetQuickMenuShortcut(nameof(QuickMenuShortcutSettings.PastePlainText),"Ctrl+G"));
        Assert.Equal("T",runtime.Settings.QuickMenuShortcuts.PastePlainText);
        var loaded=new JsonSettingsStore(Path.Combine(directory,"settings.json")).Load();
        Assert.Equal("Ctrl+G",loaded.QuickMenuShortcuts.Search);
        Assert.Equal("T",loaded.QuickMenuShortcuts.PastePlainText);
        Assert.False(loaded.QuickMenuShowShortcutHints);
    }

    [Theory]
    [InlineData("en")]
    [InlineData("ja")]
    [InlineData("de")]
    [InlineData("es")]
    [InlineData("fr")]
    [InlineData("ko")]
    [InlineData("zh-Hans")]
    public void ShortcutCaptureMessagesAreLocalized(string locale)
    {
        var catalog=new LocalizationCatalog();
        var reset = catalog.Translate(locale,"ResetShortcutToDefault");
        var label = string.Format(reset,"ACTION","Ctrl+F");
        Assert.Contains("ACTION",label);
        Assert.Contains("Ctrl+F",label);
        if (locale != "en") Assert.NotEqual(catalog.Translate("en","ResetShortcutToDefault"),reset);
        foreach(var key in new[]{"ShortcutConflict","ShortcutMenuInvalid","ShortcutMaskInvalid","ShortcutCaptureInputLabel","ShortcutSaveFailed","ShortcutRecoveryFailed"})
        {
            var localized=catalog.Translate(locale,key);
            Assert.NotEqual(key,localized);
            Assert.False(string.IsNullOrWhiteSpace(localized));
            if(locale!="en")Assert.NotEqual(catalog.Translate("en",key),localized);
        }
    }

    [Fact]
    public void SaveFailureRestoresPreviousQuickMenuAndGlobalBinding()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-runtime-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "settings.json");
        using var runtime = new CliptonRuntime(directory, isSafeMode:true);
        var store = new JsonSettingsStore(path);
        store.Save(runtime.Settings);
        var old = runtime.Settings.Hotkey;
        var next = "Ctrl+Shift+G";
        using var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read);
        Assert.Equal(ShortcutInputResult.SaveFailed, runtime.SetQuickMenuShortcut(nameof(QuickMenuShortcutSettings.Search), "Ctrl+G"));
        Assert.Equal("Ctrl+F", runtime.Settings.QuickMenuShortcuts.Search);
        var calls = new List<string>();
        bool Register(HotkeyGesture gesture) { calls.Add(gesture.ToString()); return true; }
        Assert.Equal(ShortcutInputResult.SaveFailed, runtime.ApplyHotkey(next, Register));
        Assert.Equal(old, runtime.Settings.Hotkey);
        Assert.Equal(new[] { next, old }, calls);
        Assert.Equal(old, store.Load().Hotkey);
        Assert.Equal("Ctrl+F", store.Load().QuickMenuShortcuts.Search);
    }

    [Fact]
    public void SaveAndRollbackFailureRetainsActualBindingAndCanRetry()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-runtime-tests", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        var path = Path.Combine(directory, "settings.json");
        using var runtime = new CliptonRuntime(directory, isSafeMode:true);
        var store = new JsonSettingsStore(path);
        store.Save(runtime.Settings);
        var old = runtime.Settings.Hotkey;
        var next = "Ctrl+Shift+G";
        var calls = new List<string>();
        bool Register(HotkeyGesture gesture) { calls.Add(gesture.ToString()); return gesture.ToString() == next; }
        using (var locked = new FileStream(path, FileMode.Open, FileAccess.Read, FileShare.Read))
        {
            Assert.Equal(ShortcutInputResult.RecoveryFailed, runtime.ApplyHotkey(next, Register));
            Assert.Equal(next, runtime.Settings.Hotkey);
            Assert.Equal(old, store.Load().Hotkey);
        }
        Assert.Equal(ShortcutInputResult.Valid, runtime.ApplyHotkey(next, Register));
        Assert.Equal(next, store.Load().Hotkey);
        Assert.Equal(new[] { next, old, next }, calls);
    }

    [Fact]
    public void SavedHotkeyRetriesNativeRegistrationAfterStartupConflict()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-shortcut-runtime-tests", Guid.NewGuid().ToString("N"));
        using var runtime = new CliptonRuntime(directory, isSafeMode: true);
        var saved = runtime.Settings.Hotkey;
        var attempts = 0;
        Assert.Equal(ShortcutInputResult.Conflict, runtime.ApplyHotkey(saved, _ => { attempts++; return false; }));
        Assert.Equal(ShortcutInputResult.Valid, runtime.ApplyHotkey(saved, _ => { attempts++; return true; }));
        Assert.Equal(2, attempts);
        Assert.Equal(saved, runtime.Settings.Hotkey);
        Assert.False(runtime.HotkeyNeedsSave);
    }

    [Fact]
    public void TimedOutRequestCannotBeClaimedAndUnregisterUsesSameHandshake()
    {
        var registration = new HotkeyRequest(HotkeyGesture.Default);
        Assert.False(registration.Wait(TimeSpan.Zero));
        Assert.False(registration.TryClaim());
        var unregister = new HotkeyRequest(null);
        Assert.True(unregister.CancelPending());
        Assert.False(unregister.TryClaim());
        Assert.False(unregister.Wait(TimeSpan.Zero));
    }

    [Fact]
    public async Task ClaimedRequestReturnsDefinitiveResultAfterDeadline()
    {
        var request = new HotkeyRequest(HotkeyGesture.Default);
        Assert.True(request.TryClaim());
        Assert.False(request.CancelPending());
        var waiter = Task.Run(() => request.Wait(TimeSpan.Zero));
        await Task.Delay(25);
        Assert.False(waiter.IsCompleted);
        request.SetResult(true);
        Assert.True(await waiter.WaitAsync(TimeSpan.FromSeconds(2)));
    }

}

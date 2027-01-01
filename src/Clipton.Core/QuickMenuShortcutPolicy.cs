namespace Clipton.Core;

/// <summary>Shared validation for the editable menu commands. Fixed navigation,
/// number selection, preview gestures, and ordinary text editing keep priority.</summary>
public static class QuickMenuShortcutPolicy
{
    public static readonly IReadOnlyList<string> Actions =
    [
        nameof(QuickMenuShortcutSettings.Search),
        nameof(QuickMenuShortcutSettings.PastePlainText),
        nameof(QuickMenuShortcutSettings.ToggleMaskReveal),
        nameof(QuickMenuShortcutSettings.ToggleCapturedAt)
    ];

    public static string DefaultFor(string action) => action switch
    {
        nameof(QuickMenuShortcutSettings.Search) => QuickMenuShortcutSettings.DefaultSearch,
        nameof(QuickMenuShortcutSettings.PastePlainText) => QuickMenuShortcutSettings.DefaultPastePlainText,
        nameof(QuickMenuShortcutSettings.ToggleMaskReveal) => QuickMenuShortcutSettings.DefaultToggleMaskReveal,
        nameof(QuickMenuShortcutSettings.ToggleCapturedAt) => QuickMenuShortcutSettings.DefaultToggleCapturedAt,
        _ => string.Empty
    };

    public static string Get(QuickMenuShortcutSettings settings, string action) => action switch
    {
        nameof(QuickMenuShortcutSettings.Search) => settings.Search,
        nameof(QuickMenuShortcutSettings.PastePlainText) => settings.PastePlainText,
        nameof(QuickMenuShortcutSettings.ToggleMaskReveal) => settings.ToggleMaskReveal,
        nameof(QuickMenuShortcutSettings.ToggleCapturedAt) => settings.ToggleCapturedAt,
        _ => string.Empty
    };

    private static void Set(QuickMenuShortcutSettings settings, string action, string value)
    {
        switch (action)
        {
            case nameof(QuickMenuShortcutSettings.Search): settings.Search = value; break;
            case nameof(QuickMenuShortcutSettings.PastePlainText): settings.PastePlainText = value; break;
            case nameof(QuickMenuShortcutSettings.ToggleMaskReveal): settings.ToggleMaskReveal = value; break;
            case nameof(QuickMenuShortcutSettings.ToggleCapturedAt): settings.ToggleCapturedAt = value; break;
        }
    }

    public static bool TryNormalize(string action, string? value, out string normalized)
    {
        normalized = string.Empty;
        if (!Actions.Contains(action) || string.IsNullOrWhiteSpace(value)) return false;
        var parts = value.Split('+', StringSplitOptions.TrimEntries);
        if (parts.Length is < 1 or > 2) return false;
        var ctrl = parts.Length == 2;
        if (ctrl && !parts[0].Equals("Ctrl", StringComparison.OrdinalIgnoreCase)
            && !parts[0].Equals("Control", StringComparison.OrdinalIgnoreCase)) return false;
        var key = parts[^1].ToUpperInvariant();
        if (key.Length != 1 || key[0] is < 'A' or > 'Z') return false;
        // Bare E edits the selected item. Mask reveal must always be deliberate.
        if (!ctrl && (key == "E" || action == nameof(QuickMenuShortcutSettings.ToggleMaskReveal))) return false;
        // Preserve clipboard, select-all, and undo/redo (including search text).
        if (ctrl && key is "A" or "C" or "V" or "X" or "Y" or "Z") return false;
        normalized = ctrl ? $"Ctrl+{key}" : key;
        return true;
    }

    public static bool ConflictsWithGlobal(QuickMenuShortcutSettings settings, string globalHotkey)
    {
        if (!HotkeyGesture.TryParse(globalHotkey, out var gesture)) return false;
        return Actions.Any(action => string.Equals(Get(settings, action), gesture.ToString(), StringComparison.OrdinalIgnoreCase));
    }

    public static ShortcutInputResult Validate(QuickMenuShortcutSettings settings, string action, string? value, string globalHotkey, out string normalized)
    {
        if (!TryNormalize(action, value, out normalized)) return ShortcutInputResult.Invalid;
        if (HotkeyGesture.TryParse(globalHotkey, out var gesture)
            && normalized.Equals(gesture.ToString(), StringComparison.OrdinalIgnoreCase))
            return ShortcutInputResult.Conflict;
        var candidate = normalized;
        return Actions.Any(other => other != action && string.Equals(Get(settings, other), candidate, StringComparison.OrdinalIgnoreCase))
            ? ShortcutInputResult.Conflict : ShortcutInputResult.Valid;
    }

    public static ShortcutInputResult Change(QuickMenuShortcutSettings settings, string action, string? value, string globalHotkey)
    {
        var result = Validate(settings, action, value, globalHotkey, out var normalized);
        if (result == ShortcutInputResult.Valid) Set(settings, action, normalized);
        return result;
    }

    /// <summary>Keep valid unique old values, repair only invalid/duplicate entries.
    /// Do not rewrite a previously stored global hotkey or menu shortcut on load.</summary>
    public static void Normalize(QuickMenuShortcutSettings settings)
    {
        var used = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
        var missing = new List<string>();
        foreach (var action in Actions)
        {
            if (TryNormalize(action, Get(settings, action), out var normalized) && used.Add(normalized))
                Set(settings, action, normalized);
            else missing.Add(action);
        }
        foreach (var action in missing)
        {
            var candidates = new[] { DefaultFor(action) }.Concat(
                Enumerable.Range('A', 26).Select(key => $"Ctrl+{(char)key}"));
            var replacement = candidates.First(value => TryNormalize(action, value, out _) && used.Add(value));
            Set(settings, action, replacement);
        }
    }
}

public enum ShortcutInputResult
{
    Valid,
    Invalid,
    Conflict,
    SaveFailed,
    RecoveryFailed
}

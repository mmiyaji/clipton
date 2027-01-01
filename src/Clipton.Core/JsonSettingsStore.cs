using System.Text.Json;
using System.Security.Cryptography;

namespace Clipton.Core;

/// <summary>
/// Reads and writes Clipton settings JSON with compatibility normalization.
/// </summary>
/// <remarks>
/// Deserialization stays forgiving: malformed or older files fall back to defaults, and
/// unsupported option values are normalized before the runtime observes them.
/// </remarks>
public sealed class JsonSettingsStore
{
    private readonly string _path;
    private static readonly JsonSerializerOptions Options = new() { WriteIndented = true };

    public JsonSettingsStore(string path)
    {
        _path = path;
    }

    /// <summary>
    /// Loads settings from disk and normalizes missing, legacy or out-of-range values.
    /// </summary>
    public CliptonSettings Load()
    {
        if (!File.Exists(_path))
        {
            return new CliptonSettings();
        }

        CliptonSettings settings;
        bool historyPersistenceConfigured;
        bool maskRuleDefinitionsConfigured;
        try
        {
            var json = File.ReadAllText(_path);
            settings = JsonSerializer.Deserialize<CliptonSettings>(json, Options) ?? new CliptonSettings();
            using var document = JsonDocument.Parse(json);
            if (document.RootElement.ValueKind != JsonValueKind.Object)
            {
                return new CliptonSettings();
            }

            historyPersistenceConfigured = document.RootElement.TryGetProperty(nameof(CliptonSettings.HistoryPersistenceConfigured), out _);
            maskRuleDefinitionsConfigured = document.RootElement.TryGetProperty(nameof(CliptonSettings.MaskRuleDefinitions), out _);
        }
        catch (JsonException)
        {
            return new CliptonSettings();
        }
        catch (IOException)
        {
            return new CliptonSettings();
        }
        catch (UnauthorizedAccessException)
        {
            return new CliptonSettings();
        }

        // Older settings files did not have an explicit history-persistence choice.
        // Preserve the historical default of encrypted local history instead of treating
        // the missing boolean as an opt-out.
        if (!historyPersistenceConfigured)
        {
            settings.PersistEncryptedHistory = true;
        }

        settings.MaxHistoryItems = Math.Clamp(settings.MaxHistoryItems, 1, 1000);
        settings.ClipboardCaptureDelayMilliseconds = NormalizeClipboardCaptureDelay(settings.ClipboardCaptureDelayMilliseconds);
        NormalizeCollections(settings);
        settings.Locale = NormalizeLocale(settings.Locale);
        settings.Theme = NormalizeTheme(settings.Theme);
        settings.QuickMenuDisplayMode = NormalizeQuickMenuDisplayMode(settings.QuickMenuDisplayMode);
        settings.QuickMenuImagePreviewSize = NormalizeQuickMenuImagePreviewSize(settings.QuickMenuImagePreviewSize);
        settings.QuickMenuTopLevelHistoryItems = QuickMenuHistoryBuckets.NormalizeTopLevelHistoryItems(settings.QuickMenuTopLevelHistoryItems);
        settings.ExcludedCaptureApplicationPatterns = ApplicationExclusionList.Normalize(settings.ExcludedCaptureApplicationPatterns);
        NormalizeHistoryAccessLock(settings);
        NormalizeMaskRuleSettings(settings, maskRuleDefinitionsConfigured);
        NormalizeQuickMenuShortcuts(settings);
        NormalizeQuickMenuPasteOptions(settings);
        return settings;
    }

    /// <summary>
    /// Normalizes and writes settings to disk, creating the containing directory if needed.
    /// </summary>
    public void Save(CliptonSettings settings)
    {
        ArgumentNullException.ThrowIfNull(settings);

        NormalizeCollections(settings);
        settings.QuickMenuDisplayMode = NormalizeQuickMenuDisplayMode(settings.QuickMenuDisplayMode);
        NormalizeHistoryAccessLock(settings);
        NormalizeMaskRuleSettings(settings, preferConfiguredDefinitions: true);
        NormalizeQuickMenuShortcuts(settings);
        NormalizeQuickMenuPasteOptions(settings);
        var directory = Path.GetDirectoryName(_path);
        if (!string.IsNullOrWhiteSpace(directory))
        {
            Directory.CreateDirectory(directory);
        }

        var tempDirectory = string.IsNullOrWhiteSpace(directory) ? "." : directory;
        var tempPath = Path.Combine(tempDirectory, $"{Path.GetFileName(_path)}.{Guid.NewGuid():N}.tmp");
        try
        {
            File.WriteAllText(tempPath, JsonSerializer.Serialize(settings, Options));
            ReplaceSettingsFile(tempPath, _path, static (source, destination, overwrite) => File.Move(source, destination, overwrite));
        }
        finally
        {
            TryDeleteTemporaryFile(tempPath);
        }
    }

    // Windows can briefly deny the rename while a scanner or reader has the
    // destination open. Keep atomic publication and bound the extra UI wait
    // to 105 ms; real locks/permissions still surface the original exception.
    private static readonly int[] ReplaceRetryMilliseconds = [15, 30, 60];

    private static void ReplaceSettingsFile(string staged, string destination, Action<string, string, bool> move)
    {
        // An unreadable stamp must not make a previously valid atomic rename
        // fail. Retain the original first attempt; only retry when both paths
        // can be checked against their pre-attempt generations.
        bool destinationKnown = TryReadFileStamp(destination, out var expectedDestination);
        bool stageKnown = TryReadFileStamp(staged, out var expectedStage);
        bool canRetry = destinationKnown && stageKnown && expectedStage is not null;
        for (var attempt = 0; ; attempt++)
        {
            try
            {
                // Preserve the original overwrite semantics on the first attempt.
                // When retrying a formerly absent target, never overwrite a new one.
                move(staged, destination, attempt == 0 || expectedDestination is not null);
                return;
            }
            catch (Exception ex) when (canRetry && attempt < ReplaceRetryMilliseconds.Length && IsTransientReplaceFailure(ex))
            {
                Thread.Sleep(ReplaceRetryMilliseconds[attempt]);
                // Best-effort generation check, not an atomic compare-and-swap.
                // Abort if a competing modification is observed or cannot be
                // ruled out; rethrow the original move error in either case.
                if (!TryReadFileStamp(destination, out var currentDestination) || currentDestination != expectedDestination ||
                    !TryReadFileStamp(staged, out var currentStage) || currentStage != expectedStage)
                    throw;
            }
        }
    }

    private static bool IsTransientReplaceFailure(Exception ex) =>
        (ex is IOException or UnauthorizedAccessException) && ex.HResult is
            unchecked((int)0x80070005) or // ERROR_ACCESS_DENIED (Windows also reports this for a rename blocked by a reader)
            unchecked((int)0x80070020) or // ERROR_SHARING_VIOLATION
            unchecked((int)0x80070021);   // ERROR_LOCK_VIOLATION

    private sealed record FileStamp(long Length, DateTime CreationUtc, DateTime LastWriteUtc, string Sha256);

    private static bool TryReadFileStamp(string path, out FileStamp? stamp)
    {
        try
        {
            using var input = new FileStream(path, FileMode.Open, FileAccess.Read,
                FileShare.ReadWrite | FileShare.Delete);
            var info = new FileInfo(path);
            stamp = new FileStamp(input.Length, info.CreationTimeUtc, info.LastWriteTimeUtc,
                Convert.ToHexString(SHA256.HashData(input)));
            return true;
        }
        catch (FileNotFoundException) { stamp = null; return true; }
        catch (DirectoryNotFoundException) { stamp = null; return true; }
        catch (IOException) { stamp = null; return false; }
        catch (UnauthorizedAccessException) { stamp = null; return false; }
    }

    private static void NormalizeCollections(CliptonSettings settings)
    {
        settings.ExcludedCaptureApplicationPatterns =
            ApplicationExclusionList.Normalize(settings.ExcludedCaptureApplicationPatterns);
        settings.PinnedHistoryIds = (settings.PinnedHistoryIds ?? [])
            .Where(id => !string.IsNullOrWhiteSpace(id))
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        settings.CustomMaskPatterns = (settings.CustomMaskPatterns ?? [])
            .Where(pattern => !string.IsNullOrWhiteSpace(pattern))
            .Select(pattern => pattern.Trim())
            .Distinct(StringComparer.Ordinal)
            .ToArray();
        settings.MaskRuleDefinitions = (settings.MaskRuleDefinitions ?? [])
            .Where(rule => rule is not null)
            .ToArray();
    }

    private static void TryDeleteTemporaryFile(string path)
    {
        try
        {
            File.Delete(path);
        }
        catch (IOException)
        {
            // Preserve the original settings-write failure; temporary-file cleanup is best effort.
        }
        catch (UnauthorizedAccessException)
        {
            // Preserve the original settings-write failure; temporary-file cleanup is best effort.
        }
    }

    private static void NormalizeMaskRuleSettings(CliptonSettings settings, bool preferConfiguredDefinitions)
    {
        settings.MaskRules ??= new MaskRuleSettings();
        var customPatternEnabled = settings.MaskRules.CustomPattern;
        var definitionsLookDefault = DefinitionsMatchDefaults(settings.MaskRuleDefinitions);
        // If a file only contains generated defaults, keep deriving definitions from the
        // legacy switch model so older toggles remain authoritative. Once the user edits
        // definitions, the definition array becomes the source of truth.
        settings.MaskRuleDefinitions = preferConfiguredDefinitions && !definitionsLookDefault
            ? MaskRuleDefinitionDefaults.Normalize(settings.MaskRuleDefinitions, settings.MaskRules)
            : MaskRuleDefinitionDefaults.CreateDefaultRules(settings.MaskRules);
        settings.MaskRules = MaskRuleDefinitionDefaults.ToSettings(settings.MaskRuleDefinitions);
        settings.MaskRules.CustomPattern = customPatternEnabled;
    }

    private static bool DefinitionsMatchDefaults(IEnumerable<MaskRuleDefinition>? definitions)
    {
        var normalized = MaskRuleDefinitionDefaults.Normalize(definitions);
        var defaults = MaskRuleDefinitionDefaults.CreateDefaultRules();
        return normalized.Length == defaults.Length
            && normalized.Zip(defaults).All(pair =>
                string.Equals(pair.First.Id, pair.Second.Id, StringComparison.Ordinal)
                && pair.First.Enabled == pair.Second.Enabled
                && string.Equals(pair.First.Pattern, pair.Second.Pattern, StringComparison.Ordinal));
    }

    private static string NormalizeLocale(string? locale)
    {
        return LocalizationCatalog.NormalizeLocale(locale);
    }

    private static string NormalizeTheme(string? theme)
    {
        if (string.Equals(theme, "system", StringComparison.OrdinalIgnoreCase))
        {
            return "system";
        }

        return string.Equals(theme, "dark", StringComparison.OrdinalIgnoreCase) ? "dark" : "light";
    }

    private static string NormalizeQuickMenuImagePreviewSize(string? value)
    {
        return value?.ToLowerInvariant() switch
        {
            "none" or "small" or "large" => value.ToLowerInvariant(),
            _ => "medium"
        };
    }

    private static string NormalizeQuickMenuDisplayMode(string? value)
    {
        return string.Equals(value, "rich", StringComparison.OrdinalIgnoreCase) ? "rich" : "default";
    }

    private static int NormalizeClipboardCaptureDelay(int value)
    {
        return value is 0 or 50 or 100 or 150 or 250 or 500 or 1000
            ? value
            : 150;
    }

    private static void NormalizeHistoryAccessLock(CliptonSettings settings)
    {
        settings.HistoryAccessLockPinSalt = settings.HistoryAccessLockPinSalt?.Trim() ?? string.Empty;
        settings.HistoryAccessLockPinHash = settings.HistoryAccessLockPinHash?.Trim() ?? string.Empty;
        settings.HistoryAccessLockTimeoutMinutes = HistoryAccessLockCredential.NormalizeTimeoutMinutes(settings.HistoryAccessLockTimeoutMinutes);
        if (!HistoryAccessLockCredential.HasCredential(settings.HistoryAccessLockPinSalt, settings.HistoryAccessLockPinHash))
        {
            settings.HistoryAccessLockEnabled = false;
        }
    }

    private static void NormalizeQuickMenuShortcuts(CliptonSettings settings)
    {
        settings.QuickMenuShortcuts ??= new QuickMenuShortcutSettings();
        QuickMenuShortcutPolicy.Normalize(settings.QuickMenuShortcuts);
    }

    private static void NormalizeQuickMenuPasteOptions(CliptonSettings settings)
    {
        settings.QuickMenuPasteOptions ??= new QuickMenuPasteOptionSettings();
        settings.QuickMenuPasteOptions.DisabledOptionIds =
            QuickMenuPasteOptionSettings.NormalizeDisabledOptionIds(settings.QuickMenuPasteOptions.DisabledOptionIds);
    }

}

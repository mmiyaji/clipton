using Clipton.Core;
using Clipton.WinUI;
using Xunit;

namespace Clipton.WinUI.Tests;

public sealed class CapturePausePersistenceTests
{
    [Fact]
    public void LockedPauseSaveStopsCaptureAndMarkerRestoresOnNextLaunch()
    {
        var directory = TemporaryDirectory();
        var settings = Path.Combine(directory, "settings.json");
        var store = new JsonSettingsStore(settings);
        store.Save(new CliptonSettings());
        try
        {
            using (var runtime = new CliptonRuntime(directory, isSafeMode: true))
            using (var locked = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(runtime.SetPauseCapture(true));
                Assert.True(runtime.IsCapturePaused);
                Assert.True(runtime.PauseCaptureNeedsSave);
                Assert.False(store.Load().PauseCapture);
                Assert.True(File.Exists(Path.Combine(directory, "capture-paused.pending")));
            }
            using var reopened = new CliptonRuntime(directory, isSafeMode: true);
            Assert.True(reopened.IsCapturePaused);
            Assert.True(reopened.PauseCaptureNeedsSave);
            Assert.True(reopened.SetPauseCapture(true));
            Assert.True(store.Load().PauseCapture);
            Assert.False(reopened.PauseCaptureNeedsSave);
            Assert.False(File.Exists(Path.Combine(directory, "capture-paused.pending")));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void ResumeSaveFailureNeverUnpausesAndCanRetry()
    {
        var directory = TemporaryDirectory();
        var settings = Path.Combine(directory, "settings.json");
        var store = new JsonSettingsStore(settings);
        store.Save(new CliptonSettings { PauseCapture = true });
        try
        {
            using var runtime = new CliptonRuntime(directory, isSafeMode: true);
            using (var locked = new FileStream(settings, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(runtime.SetPauseCapture(false));
                Assert.True(runtime.IsCapturePaused);
                Assert.True(store.Load().PauseCapture);
            }
            Assert.True(runtime.SetPauseCapture(false));
            Assert.False(runtime.IsCapturePaused);
            Assert.False(store.Load().PauseCapture);
            Assert.False(File.Exists(Path.Combine(directory, "capture-paused.pending")));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void InterruptedResumeWithFalseSettingsAndExistingMarkerStillStartsPaused()
    {
        var directory = TemporaryDirectory();
        var marker = Path.Combine(directory, "capture-paused.pending");
        new JsonSettingsStore(Path.Combine(directory, "settings.json")).Save(new CliptonSettings { PauseCapture = false });
        File.WriteAllBytes(marker, []); // atomic CreateNew happened, even if process died before writing a byte.
        try
        {
            using var runtime = new CliptonRuntime(directory, isSafeMode: true);
            Assert.True(runtime.IsCapturePaused);
            Assert.True(runtime.PauseCaptureNeedsSave);
            Assert.True(runtime.SetPauseCapture(false));
            Assert.False(runtime.IsCapturePaused);
            Assert.False(File.Exists(marker));
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void MarkerDeletionFailureRemainsPausedAndProtectsRestart()
    {
        var directory = TemporaryDirectory();
        var marker = Path.Combine(directory, "capture-paused.pending");
        var store = new JsonSettingsStore(Path.Combine(directory, "settings.json"));
        store.Save(new CliptonSettings { PauseCapture = true });
        File.WriteAllBytes(marker, [1]);
        try
        {
            using (var runtime = new CliptonRuntime(directory, isSafeMode: true))
            using (var locked = new FileStream(marker, FileMode.Open, FileAccess.Read, FileShare.Read))
            {
                Assert.False(runtime.SetPauseCapture(false));
                Assert.True(runtime.IsCapturePaused);
                Assert.False(store.Load().PauseCapture); // settings saved but marker delete failed
            }
            using var reopened = new CliptonRuntime(directory, isSafeMode: true);
            Assert.True(reopened.IsCapturePaused);
            Assert.True(reopened.SetPauseCapture(false));
            Assert.False(reopened.IsCapturePaused);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    [Fact]
    public void InvalidMarkerPathFailsClosedUntilResolved()
    {
        var directory = TemporaryDirectory();
        var marker = Path.Combine(directory, "capture-paused.pending");
        Directory.CreateDirectory(marker);
        try
        {
            using var runtime = new CliptonRuntime(directory, isSafeMode: true);
            Assert.True(runtime.IsCapturePaused);
            Assert.False(runtime.SetPauseCapture(false));
            Assert.True(runtime.IsCapturePaused);
            Directory.Delete(marker);
            Assert.True(runtime.SetPauseCapture(false));
            Assert.False(runtime.IsCapturePaused);
        }
        finally { Directory.Delete(directory, recursive: true); }
    }

    private static string TemporaryDirectory()
    {
        var directory = Path.Combine(Path.GetTempPath(), "clipton-pause-release-check", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(directory);
        return directory;
    }
}

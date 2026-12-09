namespace Clipton.WinUI;

// UI-thread state for a rich menu window that is hidden and reused.
internal sealed class RichQuickMenuPresentation
{
    internal bool IsActive { get; private set; } = true;
    internal long Version { get; private set; }

    internal void Reset(bool isActive)
    {
        Version++;
        IsActive = isActive;
    }

    internal bool TryDismiss(out long version)
    {
        if (!IsActive)
        {
            version = default;
            return false;
        }

        Reset(isActive: false);
        version = Version;
        return true;
    }

    internal bool CanUpdate(long version) => IsActive && Version == version;

    internal bool IsCurrentDismissal(long version) => !IsActive && Version == version;
}

namespace Clipton.Core;

/// <summary>Only the authoritative ID dispatches hotkey actions. Failed
/// cleanup stays tracked and must be retried before reusing an ID.</summary>
public sealed class HotkeyRegistrationState(int firstId, int secondId)
{
    public int? RegisteredId { get; private set; }
    public HotkeyGesture? Gesture { get; private set; }
    private readonly HashSet<int> _residualIds = [];

    private bool CleanupResiduals(Func<int, bool> unregister)
    {
        foreach (var id in _residualIds.ToArray())
            if (unregister(id)) _residualIds.Remove(id);
        return _residualIds.Count == 0;
    }

    public bool TryChange(HotkeyGesture gesture, Func<int, HotkeyGesture, bool> register, Func<int, bool> unregister)
    {
        if (!CleanupResiduals(unregister)) return false;
        if (RegisteredId is not null && Gesture == gesture) return true;
        var nextId = RegisteredId == firstId ? secondId : firstId;
        if (!register(nextId, gesture)) return false;
        if (RegisteredId is int oldId && !unregister(oldId))
        {
            // Retain the authoritative old binding, and remember a tentative
            // binding whose native unregistration failed.
            if (!unregister(nextId)) _residualIds.Add(nextId);
            return false;
        }
        RegisteredId = nextId;
        Gesture = gesture;
        return true;
    }

    public bool Clear(Func<int, bool> unregister)
    {
        if (RegisteredId is int id)
        {
            if (!unregister(id)) _residualIds.Add(id);
            RegisteredId = null;
            Gesture = null;
        }
        return CleanupResiduals(unregister);
    }
}

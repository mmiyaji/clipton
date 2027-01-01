using Clipton.Core;

namespace Clipton.Core.Tests;

public sealed class HotkeyRegistrationStateTests
{
    [Fact]
    public void RejectedNewBindingNeverUnregistersOldBinding()
    {
        var state = new HotkeyRegistrationState(1,2);
        var old = HotkeyGesture.Default;
        var next = HotkeyGesture.Presets[1];
        var calls = new List<string>();
        bool Register(int id,HotkeyGesture gesture) {calls.Add($"register:{id}");return gesture==old;}
        bool Unregister(int id) {calls.Add($"unregister:{id}");return true;}
        Assert.True(state.TryChange(old,Register,Unregister));
        Assert.False(state.TryChange(next,Register,Unregister));
        Assert.Equal(old,state.Gesture);
        Assert.Equal(1,state.RegisteredId);
        Assert.Equal(["register:1","register:2"],calls);
    }

    [Fact]
    public void SuccessfulReplacementRegistersNewFirstAndIgnoresSameGesture()
    {
        var state = new HotkeyRegistrationState(1,2);
        var calls = new List<string>();
        bool Register(int id,HotkeyGesture gesture) {calls.Add($"register:{id}");return true;}
        bool Unregister(int id) {calls.Add($"unregister:{id}");return true;}
        Assert.True(state.TryChange(HotkeyGesture.Default,Register,Unregister));
        Assert.True(state.TryChange(HotkeyGesture.Presets[1],Register,Unregister));
        Assert.True(state.TryChange(HotkeyGesture.Presets[1],Register,Unregister));
        Assert.Equal(2,state.RegisteredId);
        state.Clear(Unregister);
        Assert.Equal(["register:1","register:2","unregister:1","unregister:2"],calls);
        Assert.Null(state.RegisteredId);
    }

    [Fact]
    public void FailureToRetireOldBindingRollsBackTentativeNewRegistration()
    {
        var state = new HotkeyRegistrationState(1,2);
        var calls = new List<string>();
        bool Register(int id,HotkeyGesture gesture) {calls.Add($"register:{id}");return true;}
        bool Unregister(int id) {calls.Add($"unregister:{id}");return id != 1;}
        Assert.True(state.TryChange(HotkeyGesture.Default,Register,Unregister));
        Assert.False(state.TryChange(HotkeyGesture.Presets[1],Register,Unregister));
        Assert.Equal(1,state.RegisteredId);
        Assert.Equal(HotkeyGesture.Default,state.Gesture);
        Assert.Equal(["register:1","register:2","unregister:1","unregister:2"],calls);
    }

    [Fact]
    public void FailedTentativeUnregisterIsTrackedAndRetriedBeforeIdReuse()
    {
        var state = new HotkeyRegistrationState(1, 2);
        var active = new HashSet<int>();
        bool failCleanup = true;
        bool Register(int id, HotkeyGesture gesture) => active.Add(id);
        bool Unregister(int id) => !failCleanup && active.Remove(id);
        Assert.True(state.TryChange(HotkeyGesture.Default, Register, Unregister));
        Assert.False(state.TryChange(HotkeyGesture.Presets[1], Register, Unregister));
        Assert.Equal(1, state.RegisteredId);
        Assert.Equal(2, active.Count);
        Assert.False(state.TryChange(HotkeyGesture.Presets[1], Register, Unregister));
        failCleanup = false;
        Assert.True(state.TryChange(HotkeyGesture.Presets[1], Register, Unregister));
        Assert.Equal(2, state.RegisteredId);
        Assert.Equal(new[] { 2 }, active);
        failCleanup = true;
        Assert.False(state.Clear(Unregister));
        Assert.Null(state.RegisteredId);
        Assert.Single(active);
        failCleanup = false;
        Assert.True(state.Clear(Unregister));
        Assert.Empty(active);
    }

}

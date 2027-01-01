using Clipton.Core;
using System.Runtime.InteropServices;

namespace Clipton.WinUI;

public sealed class HotkeyMessageWindow : IDisposable
{
    private readonly ManualResetEventSlim _ready = new();
    private readonly Thread _thread;
    private MessageWindow? _window;
    private bool _disposed;

    public HotkeyMessageWindow(Action<IntPtr> onHotkey, Action onClipboardChanged)
    {
        _thread = new Thread(() =>
        {
            using var window = new MessageWindow(onHotkey, onClipboardChanged);
            _window = window;
            _ready.Set();
            window.RunMessageLoop();
        })
        {
            IsBackground = true,
            Name = "Clipton WinUI hotkey listener"
        };
        _thread.SetApartmentState(ApartmentState.STA);
        _thread.Start();
        _ready.Wait();
    }

    public bool Register(HotkeyGesture gesture)
    {
        if (_disposed || _window is null)
        {
            return false;
        }

        return _window.RequestRegister(gesture);
    }

    public void Unregister()
    {
        if (_disposed || _window is null)
        {
            return;
        }

        _window.RequestUnregister();
    }

    public void Dispose()
    {
        if (_disposed)
        {
            return;
        }

        _disposed = true;
        _window?.RequestDispose();
        if (!_thread.Join(TimeSpan.FromSeconds(2)))
        {
            _thread.Interrupt();
        }
    }

    private sealed class MessageWindow : IDisposable
    {
        private readonly HotkeyRegistrationState _registration = new(0x434C, 0x434D);
        private readonly Action<IntPtr> _onHotkey;
        private readonly Action _onClipboardChanged;
        private readonly object _registrationLock = new();
        private readonly Win32MessageWindow _window;
        private readonly Dictionary<int, HotkeyRequest> _pendingRequests = [];
        private int _nextRequestId;
        private bool _disposed;

        public MessageWindow(Action<IntPtr> onHotkey, Action onClipboardChanged)
        {
            _onHotkey = onHotkey;
            _onClipboardChanged = onClipboardChanged;
            _window = new Win32MessageWindow("CliptonHotkeyMessageWindow", WndProc);
            NativeMethods.AddClipboardFormatListener(Handle);
        }

        private IntPtr Handle => _window.Handle;

        public void RunMessageLoop()
        {
            while (NativeMethods.GetMessage(out var message, IntPtr.Zero, 0, 0))
            {
                NativeMethods.TranslateMessage(ref message);
                NativeMethods.DispatchMessage(ref message);
            }
        }

        public bool RequestRegister(HotkeyGesture gesture) =>
            PostRequest(NativeMethods.WmAppRegisterHotkey, new HotkeyRequest(gesture));

        public void RequestDispose()
        {
            NativeMethods.PostMessage(Handle, NativeMethods.WmAppDisposeHotkeyWindow, IntPtr.Zero, IntPtr.Zero);
        }

        public void RequestUnregister() =>
            PostRequest(NativeMethods.WmAppUnregisterHotkey, new HotkeyRequest(null));

        private bool PostRequest(int message, HotkeyRequest request)
        {
            int id;
            lock (_registrationLock)
            {
                if (_disposed) return false;
                id = ++_nextRequestId;
                _pendingRequests.Add(id, request);
            }
            if (!NativeMethods.PostMessage(Handle, message, new IntPtr(id), IntPtr.Zero))
            {
                lock (_registrationLock) _pendingRequests.Remove(id);
                request.CancelPending();
                return false;
            }
            var result = request.Wait(TimeSpan.FromSeconds(1));
            lock (_registrationLock) _pendingRequests.Remove(id);
            return result;
        }

        public void Dispose()
        {
            if (_disposed)
            {
                return;
            }

            lock (_registrationLock)
            {
                _disposed = true;
                foreach (var request in _pendingRequests.Values) request.CancelPending();
                _pendingRequests.Clear();
            }
            _registration.Clear(id => NativeMethods.UnregisterHotKey(Handle, id));
            NativeMethods.RemoveClipboardFormatListener(Handle);
            _window.Dispose();
        }

        private IntPtr WndProc(IntPtr hWnd, uint msg, IntPtr wParam, IntPtr lParam)
        {
            if (msg == NativeMethods.WmAppRegisterHotkey || msg == NativeMethods.WmAppUnregisterHotkey)
            {
                HotkeyRequest? request;
                lock (_registrationLock) _pendingRequests.Remove(wParam.ToInt32(), out request);
                if (request is not null && request.TryClaim())
                {
                    var result = false;
                    try
                    {
                        result = request.Gesture is { } gesture ? Register(gesture) : UnregisterCurrent();
                    }
                    catch (Exception ex)
                    {
                        AppDiagnostics.Log(ex, "Native hotkey request");
                    }
                    finally { request.SetResult(result); }
                }
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WmAppDisposeHotkeyWindow)
            {
                Dispose();
                NativeMethods.PostQuitMessage(0);
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WmHotkey && wParam.ToInt32() == _registration.RegisteredId)
            {
                AppDiagnostics.Info("Hotkey", "Hotkey message received.");
                _onHotkey(NativeMethods.GetForegroundWindow());
                return IntPtr.Zero;
            }

            if (msg == NativeMethods.WmClipboardUpdate)
            {
                _onClipboardChanged();
                return IntPtr.Zero;
            }

            return NativeMethods.DefWindowProc(hWnd, msg, wParam, lParam);
        }

        private bool Register(HotkeyGesture gesture)
        {
            var requestedRegistered = _registration.TryChange(
                gesture,
                (id, requested) => NativeMethods.RegisterHotKey(Handle, id, ToNativeModifiers(requested.Modifiers), ToVirtualKey(requested.Key)),
                id => NativeMethods.UnregisterHotKey(Handle, id));
            AppDiagnostics.Info("Hotkey", requestedRegistered
                ? $"Registered hotkey {gesture}."
                : $"Failed to register hotkey {gesture}. error={Marshal.GetLastWin32Error()}");
            return requestedRegistered;
        }

        private bool UnregisterCurrent() =>
            _registration.Clear(id => NativeMethods.UnregisterHotKey(Handle, id));

        private static uint ToNativeModifiers(HotkeyModifiers modifiers)
        {
            uint result = 0;
            if (modifiers.HasFlag(HotkeyModifiers.Alt)) result |= NativeMethods.ModAlt;
            if (modifiers.HasFlag(HotkeyModifiers.Control)) result |= NativeMethods.ModControl;
            if (modifiers.HasFlag(HotkeyModifiers.Shift)) result |= NativeMethods.ModShift;
            if (modifiers.HasFlag(HotkeyModifiers.Windows)) result |= NativeMethods.ModWin;
            return result;
        }

        private static uint ToVirtualKey(string key)
        {
            if (key.Length == 1)
            {
                var c = char.ToUpperInvariant(key[0]);
                if (c is >= 'A' and <= 'Z' or >= '0' and <= '9')
                {
                    return c;
                }
            }

            if (key.StartsWith('F') && int.TryParse(key[1..], out var functionKey) && functionKey is >= 1 and <= 24)
            {
                return (uint)(0x70 + functionKey - 1);
            }

            if (string.Equals(key, "SPACE", StringComparison.OrdinalIgnoreCase))
            {
                return 0x20;
            }

            return NativeMethods.VkV;
        }

    }
}

// The message carries its own request ID. A timed-out unclaimed request can
// never execute later; once the message thread claims it, return its actual
// result rather than misleading the caller with a timeout.
internal sealed class HotkeyRequest(HotkeyGesture? gesture)
{
    private readonly TaskCompletionSource<bool> _completion = new(TaskCreationOptions.RunContinuationsAsynchronously);
    private int _state; // 0=pending, 1=claimed, 2=cancelled
    public HotkeyGesture? Gesture { get; } = gesture;

    public bool TryClaim() => Interlocked.CompareExchange(ref _state, 1, 0) == 0;

    public bool CancelPending()
    {
        if (Interlocked.CompareExchange(ref _state, 2, 0) != 0) return false;
        _completion.TrySetResult(false);
        return true;
    }

    public void SetResult(bool success) => _completion.TrySetResult(success);

    public bool Wait(TimeSpan timeout)
    {
        if (_completion.Task.Wait(timeout)) return _completion.Task.Result;
        if (CancelPending()) return false;
        // Claimed operations are short synchronous native calls. Wait for the
        // definitive result so persistence never follows a fictitious failure.
        return _completion.Task.GetAwaiter().GetResult();
    }
}

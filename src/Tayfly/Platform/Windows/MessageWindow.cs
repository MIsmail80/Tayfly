using System.Collections.Concurrent;
using System.ComponentModel;
using System.Runtime.InteropServices;
using static Tayfly.Platform.Windows.Native;

namespace Tayfly.Platform.Windows;

/// <summary>
/// A hidden window on its own thread. It receives global shortcuts and mouse wheel notifications.
/// Raw input is used instead of a hook, so the app can never slow the mouse down.
/// </summary>
internal sealed class MessageWindow : IDisposable
{
    private const uint WmClose = 0x10, WmInput = 0xFF, WmHotkey = 0x312, WmRun = 0x8001;

    private readonly ConcurrentQueue<Action> _work = new();
    private readonly WndProc _proc; // keeps the callback alive
    private readonly Thread _thread;
    private IntPtr _hwnd;

    public event Action? Wheel;
    public event Action<int>? Hotkey;

    public MessageWindow()
    {
        _proc = OnMessage;
        using var ready = new ManualResetEventSlim();
        Exception? error = null;
        _thread = new Thread(() =>
        {
            try { Create(); }
            catch (Exception e) { error = e; return; }
            finally { ready.Set(); }
            while (GetMessage(out var m, IntPtr.Zero, 0, 0) > 0) DispatchMessage(ref m);
        })
        { IsBackground = true, Name = "Tayfly messages" };
        _thread.Start();
        ready.Wait();
        if (error is not null) throw error;
    }

    private void Create()
    {
        var cls = new WNDCLASS { ClassName = "TayflyMessages", WndProc = Marshal.GetFunctionPointerForDelegate(_proc) };
        if (RegisterClass(ref cls) == 0) throw new Win32Exception();
        var messageOnly = new IntPtr(-3);
        _hwnd = CreateWindowEx(0, cls.ClassName, null, 0, 0, 0, 0, 0, messageOnly, IntPtr.Zero, IntPtr.Zero, IntPtr.Zero);
        if (_hwnd == IntPtr.Zero) throw new Win32Exception();

        const uint inputSink = 0x100;
        RAWINPUTDEVICE[] mouse = [new() { UsagePage = 1, Usage = 2, Flags = inputSink, Target = _hwnd }];
        RegisterRawInputDevices(mouse, 1, (uint)Marshal.SizeOf<RAWINPUTDEVICE>());
    }

    /// <summary>Runs a function on the window's thread and returns its result.</summary>
    public T Run<T>(Func<T> f)
    {
        var done = new TaskCompletionSource<T>(TaskCreationOptions.RunContinuationsAsynchronously);
        _work.Enqueue(() => { try { done.SetResult(f()); } catch (Exception e) { done.SetException(e); } });
        PostMessage(_hwnd, WmRun, IntPtr.Zero, IntPtr.Zero);
        return done.Task.GetAwaiter().GetResult();
    }

    public bool Register(int id, uint mods, uint vk) => RegisterHotKey(_hwnd, id, mods, vk);
    public void Unregister(int id) => UnregisterHotKey(_hwnd, id);

    private IntPtr OnMessage(IntPtr hwnd, uint msg, IntPtr w, IntPtr l)
    {
        switch (msg)
        {
            case WmRun:
                while (_work.TryDequeue(out var a)) a();
                return IntPtr.Zero;
            case WmHotkey:
                Hotkey?.Invoke((int)w);
                return IntPtr.Zero;
            case WmInput:
                if (IsWheel(l)) Wheel?.Invoke();
                break; // DefWindowProc releases the input data
            case WmClose:
                PostQuitMessage(0);
                return IntPtr.Zero;
        }
        return DefWindowProc(hwnd, msg, w, l);
    }

    private static unsafe bool IsWheel(IntPtr handle)
    {
        const uint ridInput = 0x10000003;
        const int header = 24, buttonFlags = header + 4, wheelBits = 0x0400 | 0x0800;
        var data = stackalloc byte[128];
        uint size = 128;
        var read = GetRawInputData(handle, ridInput, data, ref size, header);
        return read != uint.MaxValue && read >= buttonFlags + 2 && *(uint*)data == 0 && (*(ushort*)(data + buttonFlags) & wheelBits) != 0;
    }

    public void Dispose()
    {
        PostMessage(_hwnd, WmClose, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(1000);
    }
}

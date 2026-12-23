using System.Diagnostics;
using System.Runtime.InteropServices.WindowsRuntime;
using System.Text;
using Tayfly.Core;
using Microsoft.Win32;
using Windows.ApplicationModel;
using Windows.Media.Core;
using Windows.Media.Playback;
using Windows.Storage.Streams;
using static Tayfly.Platform.Windows.Native;

namespace Tayfly.Platform.Windows;

public sealed class WindowsPlatform : IPlatform
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string AppName = "Tayfly";
    private static readonly TimeSpan UiaLimit = TimeSpan.FromMilliseconds(1200);

    private static readonly HashSet<string> Browsers = new(StringComparer.OrdinalIgnoreCase)
        { "chrome.exe", "msedge.exe", "brave.exe", "opera.exe", "vivaldi.exe", "chromium.exe", "arc.exe" };

    private readonly MessageWindow _messages = new();
    private readonly ScreenOcr _ocr = new();
    private readonly Lazy<UiaText> _uia = new(() => new UiaText());
    private readonly SemaphoreSlim _uiaFree = new(1);

    public WindowsPlatform()
    {
        _messages.Wheel += () => Scrolled?.Invoke();
        _messages.Hotkey += id => HotkeyPressed?.Invoke((GlobalHotkey)id);
    }

    public bool SupportsHover => true;
    public event Action? Scrolled;
    public event Action<GlobalHotkey>? HotkeyPressed;

    public (int X, int Y) CursorPosition => GetCursorPos(out var p) ? (p.X, p.Y) : default;

    // Swapped mouse buttons: GetAsyncKeyState reports the physical ones.
    public bool IsLeftButtonDown => Down(GetSystemMetrics(23) != 0 ? 0x02 : 0x01);

    public bool IsKeyDown(TriggerKey key) => key switch
    {
        TriggerKey.Alt => Down(0x12),
        TriggerKey.Control => Down(0x11),
        TriggerKey.Enter => Down(0x0D),
        TriggerKey.Escape => Down(0x1B),
        TriggerKey.Meta => Down(0x5B) || Down(0x5C),
        TriggerKey.Shift => Down(0x10),
        _ => false,
    };

    private static bool Down(int vk) => (GetAsyncKeyState(vk) & 0x8000) != 0;

    public AppWindow? WindowAt(int x, int y) => Describe(RootAt(x, y));

    public AppWindow? ForegroundWindow()
    {
        var hwnd = GetForegroundWindow();
        // The taskbar and tray are not what the user was working in.
        return ClassName(hwnd) is "Shell_TrayWnd" or "Shell_SecondaryTrayWnd" or "NotifyIconOverflowWindow"
            or "TopLevelWindowForOverflowXamlIsland" or "XamlExplorerHostIslandWindow" ? null : Describe(hwnd);
    }

    private static IntPtr RootAt(int x, int y)
    {
        const uint gaRoot = 2;
        return GetAncestor(WindowFromPoint(new POINT { X = x, Y = y }), gaRoot);
    }

    private static AppWindow? Describe(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero) return null;
        GetWindowThreadProcessId(hwnd, out var pid);
        var title = new StringBuilder(512);
        InternalGetWindowText(hwnd, title, title.Capacity);
        try
        {
            using var p = Process.GetProcessById((int)pid);
            return new(p.ProcessName + ".exe", title.ToString(), pid == Environment.ProcessId);
        }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return null; } // it just exited
    }

    /// <summary>
    /// Electron programs (VS Code, Slack, ...) switch to a "screen reader mode" as soon as anything asks for
    /// their text through UI Automation, so they are read by OCR only.
    /// </summary>
    private static bool AllowsUia(int x, int y)
    {
        var root = RootAt(x, y);
        return root != IntPtr.Zero && (ClassName(root) != "Chrome_WidgetWin_1" || Browsers.Contains(Describe(root)?.Process ?? ""));
    }

    public async Task<CapturedText?> CaptureSelectionAsync(int x, int y, bool requirePointerInside, CancellationToken ct)
    {
        if (!AllowsUia(x, y)) return null;
        // A browser prepares the text of its pages only when it is first asked for it, so the first answer is empty.
        if (ClassName(RootAt(x, y)) == "Chrome_WidgetWin_1")
            for (var i = 0; i < 3 && await UiaAsync(u => u.HasTextAt(x, y) ? "" : null, ct) is null; i++)
                await Task.Delay(120, ct);
        return await UiaAsync(u => u.SelectionAt(x, y, requirePointerInside), ct);
    }

    public async Task<CapturedText?> CaptureWordAsync(int x, int y, string fromLang, CancellationToken ct)
    {
        string? itemName = null;
        if (AllowsUia(x, y))
        {
            var hit = await UiaAsync(u => u.WordAt(x, y), ct);
            if (hit?.IsPassword == true) return null;
            if (hit?.Word is { } exact) return new(exact, false);
            itemName = hit?.ItemName;
        }
        ct.ThrowIfCancellationRequested();
        var dpi = GetDpiForWindow(RootAt(x, y));
        var word = await _ocr.WordAtAsync(x, y, fromLang, dpi == 0 ? 1 : dpi / 96.0, ct);
        // Icon captions are hard to read over a wallpaper, but the exact name is known.
        if (!string.IsNullOrWhiteSpace(itemName))
            word = (word is null ? null : WordFinder.Correct(word, itemName)) ?? WordFinder.CleanName(itemName);
        return word is null ? null : new(word, false);
    }

    /// <summary>Runs a query in the background. A program that does not answer in time is treated as having no text.</summary>
    private async Task<T?> UiaAsync<T>(Func<UiaText, T?> query, CancellationToken ct) where T : class
    {
        if (!await _uiaFree.WaitAsync(UiaLimit, ct)) return null;
        var task = Task.Run(() =>
        {
            try { return query(_uia.Value); }
            catch (Exception e) when (UiaText.IsExpected(e)) { return null; }
            finally { _uiaFree.Release(); }
        }, CancellationToken.None);
        try { return await task.WaitAsync(UiaLimit, ct); }
        catch (TimeoutException) { return null; }
    }

    public void MakePassive(IntPtr window)
    {
        const int exStyle = -20;
        const long transparent = 0x20, toolWindow = 0x80, layered = 0x80000, noActivate = 0x08000000;
        SetWindowLongPtr(window, exStyle, (nint)((long)GetWindowLongPtr(window, exStyle) | transparent | toolWindow | layered | noActivate));
    }

    public IReadOnlyList<GlobalHotkey> SetHotkeys(IReadOnlyDictionary<GlobalHotkey, string> hotkeys) => _messages.Run(() =>
    {
        List<GlobalHotkey> failed = [];
        foreach (var (id, text) in hotkeys)
        {
            _messages.Unregister((int)id);
            if (text.Length == 0) continue;
            if (!TryParseHotkey(text, out var mods, out var vk) || !_messages.Register((int)id, mods, vk)) failed.Add(id);
        }
        return failed;
    });

    internal static bool TryParseHotkey(string text, out uint mods, out uint vk)
    {
        mods = 0x4000; // do not repeat while held
        vk = 0;
        foreach (var part in text.Split('+', StringSplitOptions.TrimEntries | StringSplitOptions.RemoveEmptyEntries))
        {
            switch (part)
            {
                case "Alt": mods |= 1; break;
                case "Ctrl": mods |= 2; break;
                case "Shift": mods |= 4; break;
                case "Win": mods |= 8; break;
                case [>= 'A' and <= 'Z' or >= '0' and <= '9'] when vk == 0: vk = part[0]; break;
                case ['F', ..] when vk == 0 && int.TryParse(part.AsSpan(1), out var n) && n is >= 1 and <= 24: vk = (uint)(0x6F + n); break;
                default: return false;
            }
        }
        return vk != 0;
    }

    /// <summary>A Store package has a private copy of the registry, so Windows starts it through a startup task instead.</summary>
    private static readonly bool IsPackaged = IsPackagedNow();

    private static bool IsPackagedNow()
    {
        var length = 0;
        return GetCurrentPackageFullName(ref length, IntPtr.Zero) != 15700; // APPMODEL_ERROR_NO_PACKAGE
    }

    // On a pool thread, so that waiting cannot block the UI thread's own message queue.
    private static T WithStartupTask<T>(Func<StartupTask, Task<T>> use) =>
        Task.Run(async () => await use(await StartupTask.GetAsync("TayflyStartup"))).GetAwaiter().GetResult();

    public bool StartWithSystem
    {
        get
        {
            if (IsPackaged)
                return WithStartupTask(t => Task.FromResult(t.State is StartupTaskState.Enabled or StartupTaskState.EnabledByPolicy));
            using var key = Registry.CurrentUser.OpenSubKey(RunKey);
            return key?.GetValue(AppName) is not null;
        }
        set
        {
            if (IsPackaged)
            {
                WithStartupTask(async t =>
                {
                    if (value) await t.RequestEnableAsync(); // stays off if the user turned it off in Windows
                    else t.Disable();
                    return true;
                });
                return;
            }
            using var key = Registry.CurrentUser.CreateSubKey(RunKey);
            if (value) key.SetValue(AppName, $"\"{Environment.ProcessPath}\"");
            else key.DeleteValue(AppName, throwOnMissingValue: false);
        }
    }

    public async Task PlayAsync(byte[] mp3, CancellationToken ct)
    {
        using var stream = new InMemoryRandomAccessStream();
        await stream.WriteAsync(mp3.AsBuffer()).AsTask(ct);
        stream.Seek(0);
        using var source = MediaSource.CreateFromStream(stream, "audio/mpeg");
        using var player = new MediaPlayer { Source = source };
        player.CommandManager.IsEnabled = false; // keep it out of the system media controls
        var done = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        player.MediaEnded += (_, _) => done.TrySetResult();
        player.MediaFailed += (_, e) => done.TrySetException(new InvalidOperationException($"Playback failed: {e.Error} {e.ErrorMessage}"));
        player.Play();
        await done.Task.WaitAsync(ct);
    }

    public void Dispose() => _messages.Dispose();
}

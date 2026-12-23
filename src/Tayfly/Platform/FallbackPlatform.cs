#if !WINDOWS
using System.Diagnostics;
using Tayfly.Core;

namespace Tayfly.Platform;

/// <summary>
/// macOS and Linux for now: only "type and translate" works.
/// Hovering needs the Accessibility API and Vision on macOS, and AT-SPI and Tesseract on Linux.
/// </summary>
public sealed class FallbackPlatform : IPlatform
{
    public bool SupportsHover => false;
    public (int X, int Y) CursorPosition => default;
    public bool IsLeftButtonDown => false;
    public bool IsKeyDown(TriggerKey key) => false;
    public event Action? Scrolled { add { } remove { } }
    public event Action<GlobalHotkey>? HotkeyPressed { add { } remove { } }
    public AppWindow? WindowAt(int x, int y) => null;
    public AppWindow? ForegroundWindow() => null;
    public Task<CapturedText?> CaptureSelectionAsync(int x, int y, bool inside, CancellationToken ct) => Task.FromResult<CapturedText?>(null);
    public Task<CapturedText?> CaptureWordAsync(int x, int y, string fromLang, CancellationToken ct) => Task.FromResult<CapturedText?>(null);
    public void MakePassive(IntPtr window) { }
    public IReadOnlyList<GlobalHotkey> SetHotkeys(IReadOnlyDictionary<GlobalHotkey, string> hotkeys) =>
        hotkeys.Where(h => h.Value.Length > 0).Select(h => h.Key).ToList();
    public bool StartWithSystem { get => false; set { } }

    public async Task PlayAsync(byte[] mp3, CancellationToken ct)
    {
        var file = Path.Combine(Path.GetTempPath(), $"tayfly-{Guid.NewGuid():N}.mp3");
        await File.WriteAllBytesAsync(file, mp3, ct);
        try
        {
            using var p = OperatingSystem.IsMacOS()
                ? Process.Start("afplay", [file])
                : Process.Start("ffplay", ["-nodisp", "-autoexit", "-loglevel", "quiet", file]);
            using var _ = ct.Register(() => { try { p.Kill(); } catch (InvalidOperationException) { } });
            await p.WaitForExitAsync(CancellationToken.None);
        }
        finally { File.Delete(file); }
    }

    public void Dispose() { }
}
#endif

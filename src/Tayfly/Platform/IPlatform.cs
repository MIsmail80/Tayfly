using Tayfly.Core;

namespace Tayfly.Platform;

/// <param name="Bounds">Bounds of the selection, used to place the popup; null for a single word.</param>
public sealed record CapturedText(string Text, bool IsSelection, RectPx? Bounds = null);

public sealed record AppWindow(string Process, string Title, bool IsOwn);

public enum GlobalHotkey { TypeAndTranslate = 1, CopyTranslation = 2 }

/// <summary>Everything the app needs from the operating system. One implementation per OS.</summary>
public interface IPlatform : IDisposable
{
    /// <summary>False when reading text from other programs is not implemented for this OS.</summary>
    bool SupportsHover { get; }

    (int X, int Y) CursorPosition { get; }
    bool IsLeftButtonDown { get; }
    bool IsKeyDown(TriggerKey key);

    event Action? Scrolled;
    event Action<GlobalHotkey>? HotkeyPressed;

    AppWindow? WindowAt(int x, int y);
    AppWindow? ForegroundWindow();

    Task<CapturedText?> CaptureSelectionAsync(int x, int y, bool requirePointerInside, CancellationToken ct);
    Task<CapturedText?> CaptureWordAsync(int x, int y, string fromLang, CancellationToken ct);

    /// <summary>Makes a window ignore the mouse and never take focus.</summary>
    void MakePassive(IntPtr window);

    /// <returns>The shortcuts that could not be registered.</returns>
    IReadOnlyList<GlobalHotkey> SetHotkeys(IReadOnlyDictionary<GlobalHotkey, string> hotkeys);

    bool StartWithSystem { get; set; }

    Task PlayAsync(byte[] mp3, CancellationToken ct);
}

public static class PlatformFactory
{
    public static IPlatform Create()
    {
#if WINDOWS
        return new Windows.WindowsPlatform();
#else
        return new FallbackPlatform();
#endif
    }
}

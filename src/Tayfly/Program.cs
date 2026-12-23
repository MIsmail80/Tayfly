using Avalonia;
using Tayfly.UI;

namespace Tayfly;

internal static class Program
{
    [STAThread]
    public static void Main(string[] args)
    {
        using var single = new Mutex(true, SecondInstance.Name("SingleInstance"), out var first);
        if (!first)
        {
            SecondInstance.AskFirstToOpenSettings();
            return;
        }
        BuildAvaloniaApp().StartWithClassicDesktopLifetime(args, Avalonia.Controls.ShutdownMode.OnExplicitShutdown);
    }

    public static AppBuilder BuildAvaloniaApp() => AppBuilder.Configure<App>().UsePlatformDetect();
}

/// <summary>Starting the app again opens the settings of the running one.</summary>
internal static class SecondInstance
{
    /// <summary>A copy started with its own settings file is independent of the normal one.</summary>
    public static string Name(string purpose) =>
        Environment.GetEnvironmentVariable("TAYFLY_CONFIG") is { Length: > 0 } path
            ? $"Tayfly.{purpose}.{Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes(path)))[..12]}"
            : $"Tayfly.{purpose}";

    public static void AskFirstToOpenSettings()
    {
        // Named events exist on Windows only.
        if (OperatingSystem.IsWindows() && EventWaitHandle.TryOpenExisting(Name("OpenSettings"), out var e))
            using (e) e.Set();
    }

    public static void Listen(Action open)
    {
        if (!OperatingSystem.IsWindows()) return;
        var e = new EventWaitHandle(false, EventResetMode.AutoReset, Name("OpenSettings"));
        ThreadPool.RegisterWaitForSingleObject(e, (_, _) => open(), null, Timeout.Infinite, executeOnlyOnce: false);
    }
}

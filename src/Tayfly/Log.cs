using Tayfly.Core;

namespace Tayfly;

/// <summary>Errors only. Never logs text from the screen.</summary>
public static class Log
{
    private const long MaxSize = 1_000_000;
    private static readonly Lock Gate = new();

    public static void Error(Exception e)
    {
        lock (Gate)
        {
            try
            {
                var path = Path.Combine(Path.GetDirectoryName(Settings.DefaultPath)!, "errors.log");
                Directory.CreateDirectory(Path.GetDirectoryName(path)!);
                if (File.Exists(path) && new FileInfo(path).Length > MaxSize) File.Delete(path);
                File.AppendAllText(path, $"{DateTime.Now:s} {e}\n");
            }
            catch (IOException) { } // logging must not break the app
            catch (UnauthorizedAccessException) { }
        }
    }
}

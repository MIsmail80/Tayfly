using System.Text.Json;
using System.Text.RegularExpressions;

namespace Tayfly.Core;

public enum TranslateBy { Click, Point }
public enum PopupTheme { Light, Dark, Auto }
public enum AccentPalette { Glacier, Ember, Mint, Lilac, Graphite }
public enum TriggerKey { Alt, Control, Enter, Escape, Meta, Shift }

/// <summary>User configuration. Mirrors the options of the TransOver extension.</summary>
public sealed class Settings
{
    private const int CurrentVersion = 2;

    /// <summary>The user agreed that text is sent to Google. Nothing is sent before that.</summary>
    public bool OnlineTranslationAccepted { get; set; }

    /// <summary>Empty until the user picks a language; nothing is translated before that.</summary>
    public string TargetLang { get; set; } = "";
    public string FromLang { get; set; } = "auto";
    public string ReverseLang { get; set; } = "";
    public TranslateBy TranslateBy { get; set; } = TranslateBy.Point;
    public bool Tts { get; set; }
    public TriggerKey TtsKey { get; set; } = TriggerKey.Shift;
    public bool ShowFromLang { get; set; } = true;
    public bool WordKeyOnly { get; set; }
    public bool SelectionKeyOnly { get; set; }
    public TriggerKey PopupShowTrigger { get; set; } = TriggerKey.Alt;
    public int Delay { get; set; } = 700;
    public bool DoNotShowOops { get; set; }
    public int FontSize { get; set; } = 14;
    public PopupTheme Theme { get; set; } = PopupTheme.Dark;
    public AccentPalette Palette { get; set; } = AccentPalette.Glacier;
    public bool DisableEverywhere { get; set; }

    /// <summary>Patterns matched against the program name and window title.</summary>
    public List<string> ExceptApps { get; set; } = [];
    public List<string> OnlyApps { get; set; } = [];

    /// <summary>Global shortcuts such as "Ctrl+Alt+T"; empty means not set.</summary>
    public string TypeAndTranslateHotkey { get; set; } = "";
    public string CopyTranslationHotkey { get; set; } = "";

    /// <summary>Files without a version come from 0.1, where a light popup was the default rather than a choice.</summary>
    public int Version { get; set; }

    public string LastTypedFrom { get; set; } = "";
    public string LastTypedTo { get; set; } = "";

    public bool IsEnabledFor(string process, string title)
    {
        if (DisableEverywhere) return false;
        if (ExceptApps.Any(p => Matches(p, process, title))) return false;
        return OnlyApps.Count == 0 || OnlyApps.Any(p => Matches(p, process, title));
    }

    public static bool Matches(string pattern, string process, string title)
    {
        if (string.IsNullOrWhiteSpace(pattern)) return false;
        try
        {
            const RegexOptions o = RegexOptions.IgnoreCase | RegexOptions.CultureInvariant;
            var limit = TimeSpan.FromMilliseconds(50);
            return Regex.IsMatch(process, pattern, o, limit) || Regex.IsMatch(title, pattern, o, limit);
        }
        catch (Exception e) when (e is ArgumentException or RegexMatchTimeoutException)
        {
            return process.Contains(pattern, StringComparison.OrdinalIgnoreCase)
                || title.Contains(pattern, StringComparison.OrdinalIgnoreCase);
        }
    }

    private static readonly JsonSerializerOptions Json = new()
    {
        WriteIndented = true,
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static string DefaultPath =>
        Environment.GetEnvironmentVariable("TAYFLY_CONFIG") is { Length: > 0 } p
            ? p
            : Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Tayfly", "settings.json");

    public static Settings Load(string path)
    {
        if (!File.Exists(path)) return new() { Version = CurrentVersion };
        try
        {
            var s = JsonSerializer.Deserialize<Settings>(File.ReadAllText(path), Json) ?? new();
            if (s.Version < CurrentVersion) s.Theme = PopupTheme.Dark;
            s.Version = CurrentVersion;
            s.Delay = Math.Clamp(s.Delay, 0, 10_000);
            s.FontSize = Math.Clamp(s.FontSize, 10, 24);
            s.ExceptApps ??= [];
            s.OnlyApps ??= [];
            return s;
        }
        catch (JsonException)
        {
            // Keep the unreadable file so hand-edited settings are not lost on the next save.
            File.Copy(path, path + ".bad", overwrite: true);
            return new() { Version = CurrentVersion };
        }
    }

    public void Save(string path)
    {
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);
        var tmp = path + ".tmp";
        File.WriteAllText(tmp, JsonSerializer.Serialize(this, Json));
        File.Move(tmp, path, overwrite: true);
    }
}

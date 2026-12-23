using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Input.Platform;
using Avalonia.Markup.Xaml;
using Avalonia.Platform;
using Avalonia.Threading;
using Tayfly.Core;
using Tayfly.Platform;

namespace Tayfly.UI;

public sealed class App : Application
{
    public const string ProductName = AppInfo.Name;

    public static readonly Avalonia.Media.FontFamily TextFont =
        new("avares://Tayfly/Assets/Fonts#Figtree, avares://Tayfly/Assets/Fonts#IBM Plex Sans Arabic, Segoe UI, sans-serif");

    private readonly CancellationTokenSource _stop = new();
    private readonly string _settingsPath = Settings.DefaultPath;
    private Settings _settings = new();
    private IPlatform _platform = null!;
    private Translator _translator = null!;
    private HoverController _hover = null!;
    private PopupWindow _popup = null!;
    private TrayIcon _tray = null!;
    private NativeMenuItem _disableItem = null!;
    private SettingsWindow? _settingsWindow;
    private TypeTranslateWindow? _typeWindow;

    public override void Initialize() => AvaloniaXamlLoader.Load(this);

    public override void OnFrameworkInitializationCompleted()
    {
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop)
        {
            Dispatcher.UIThread.UnhandledException += (_, e) => Log.Error(e.Exception);
            _settings = Settings.Load(_settingsPath);
            UI.Palette.Apply(_settings.Palette);
            _platform = PlatformFactory.Create();
            _translator = new Translator(new HttpClient { Timeout = TimeSpan.FromSeconds(8) });
            _popup = new PopupWindow(_platform, () => _settings);
            _hover = new HoverController(_platform, _translator, _popup, () => _settings);

            CreateTray(desktop);
            _platform.HotkeyPressed += id => Dispatcher.UIThread.Post(() => OnHotkey(id));
            ApplyHotkeys();
            SecondInstance.Listen(() => Dispatcher.UIThread.Post(OpenSettings));

            desktop.Exit += (_, _) => { _stop.Cancel(); _tray.Dispose(); _platform.Dispose(); };
            if (_platform.SupportsHover) _ = Task.Run(RunHoverAsync);
            if (_settings.TargetLang.Length == 0) OpenSettings(); // first run
        }
        base.OnFrameworkInitializationCompleted();
    }

    private async Task RunHoverAsync()
    {
        while (!_stop.IsCancellationRequested)
        {
            try { await _hover.RunAsync(_stop.Token); }
            catch (OperationCanceledException) { }
            catch (Exception e)
            {
                Log.Error(e);
                await Task.Delay(1000);
            }
        }
    }

    private void CreateTray(IClassicDesktopStyleApplicationLifetime desktop)
    {
        NativeMenuItem Item(string text, Action click)
        {
            var i = new NativeMenuItem(text);
            i.Click += (_, _) => click();
            return i;
        }

        _disableItem = Item("Disable everywhere", () => SetDisabled(!_settings.DisableEverywhere));
        _disableItem.ToggleType = MenuItemToggleType.CheckBox;
        _tray = new TrayIcon
        {
            Menu =
            [
                Item("Type and translate...", ToggleTypeWindow),
                _disableItem,
                Item("Settings...", OpenSettings),
                new NativeMenuItemSeparator(),
                Item("Exit", () => desktop.Shutdown()),
            ],
        };
        _tray.Clicked += (_, _) => ToggleTypeWindow();
        UpdateTray();
        TrayIcon.SetIcons(this, [_tray]); // an icon that is not attached to the application is never shown
    }

    private void UpdateTray()
    {
        var off = _settings.DisableEverywhere;
        _disableItem.IsChecked = off;
        _tray.Icon = Icon(off ? "icon_disabled.ico" : "icon.ico");
        _tray.ToolTipText = off ? ProductName + " (disabled)" : ProductName;
    }

    public static Uri Asset(string name) => new($"avares://Tayfly/Assets/{name}");
    public static WindowIcon Icon(string name) => new(AssetLoader.Open(Asset(name)));

    private void SaveSettings()
    {
        try { _settings.Save(_settingsPath); }
        catch (Exception e) when (e is IOException or UnauthorizedAccessException) { Log.Error(e); }
        UpdateTray();
    }

    private void SetDisabled(bool disabled)
    {
        _settings.DisableEverywhere = disabled;
        if (disabled) _popup.Hide();
        SaveSettings();
        _settingsWindow?.Refresh();
    }

    private IReadOnlyList<GlobalHotkey> ApplyHotkeys() => _platform.SetHotkeys(new Dictionary<GlobalHotkey, string>
    {
        [GlobalHotkey.TypeAndTranslate] = _settings.TypeAndTranslateHotkey,
        [GlobalHotkey.CopyTranslation] = _settings.CopyTranslationHotkey,
    });

    private async void OnHotkey(GlobalHotkey id)
    {
        try
        {
            if (id == GlobalHotkey.TypeAndTranslate) ToggleTypeWindow();
            else if (((IPopup)_popup).IsVisible && _hover.Last is { } last && _popup.Clipboard is { } clipboard)
                await clipboard.SetTextAsync(last.ToClipboardText());
        }
        catch (Exception e) { Log.Error(e); }
    }

    private void OpenSettings()
    {
        if (_settingsWindow is null)
        {
            _settingsWindow = new SettingsWindow(() => _settings, _platform);
            _settingsWindow.Saved += s =>
            {
                _settings = s;
                SaveSettings();
                return ApplyHotkeys();
            };
            _settingsWindow.Closed += (_, _) => _settingsWindow = null;
            _settingsWindow.Show();
        }
        _settingsWindow.Activate();
    }

    private void ToggleTypeWindow()
    {
        if (_typeWindow is not null) { _typeWindow.Close(); return; }
        var app = _platform.ForegroundWindow() is { IsOwn: false } current ? current : _hover.LastApp;
        _typeWindow = new TypeTranslateWindow(_settings, app?.Process);
        _typeWindow.TranslateRequested += TranslateTypedAsync;
        _typeWindow.DisableInAppChanged += (process, off) =>
        {
            // Replace the list: the hover thread may be reading the old one.
            var pattern = AppPattern(process);
            _settings.ExceptApps = [.. _settings.ExceptApps.Where(p => !Settings.Matches(p, process, "")), .. off ? [pattern] : Array.Empty<string>()];
            SaveSettings();
            _settingsWindow?.Refresh();
        };
        _typeWindow.DisableEverywhereChanged += SetDisabled;
        _typeWindow.Closed += (_, _) => { _typeWindow = null; _popup.Hide(); };
        _typeWindow.Show();
        _typeWindow.Activate();
    }

    public static string AppPattern(string process) => "^" + System.Text.RegularExpressions.Regex.Escape(process) + "$";

    private async Task TranslateTypedAsync(string text, string from, string to)
    {
        if (_typeWindow is not { } window) return;
        _settings.LastTypedFrom = from;
        _settings.LastTypedTo = to;
        SaveSettings();
        var anchor = window.ScreenBounds;
        try
        {
            var result = await _translator.TranslateAsync(text, from, to, _stop.Token);
            if (result is null || _typeWindow != window) return;
            if (result.Succeeded) _hover.Last = result;
            _popup.Show(result, anchor);
        }
        catch (TranslationException e) { _popup.ShowError(e.Message, anchor); }
        catch (OperationCanceledException) { }
    }
}

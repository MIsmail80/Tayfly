using Avalonia.Controls;
using Avalonia.Input;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Avalonia.Threading;
using Tayfly.Core;
using Tayfly.Platform;

namespace Tayfly.UI;

/// <summary>Every change is saved right away.</summary>
public partial class SettingsWindow : Window
{
    private static readonly Choice Choose = new("", "Choose...");
    private readonly Func<Settings> _current;
    private readonly IPlatform _platform;
    private readonly DispatcherTimer _save = new() { Interval = TimeSpan.FromMilliseconds(350) };
    private readonly DispatcherTimer _flash = new() { Interval = TimeSpan.FromSeconds(1.8) };
    private readonly Bubble _preview = new() { HorizontalAlignment = Avalonia.Layout.HorizontalAlignment.Center, VerticalAlignment = Avalonia.Layout.VerticalAlignment.Center };
    private bool _loading = true;

    /// <summary>Stores the settings and returns the hotkeys that another program already uses.</summary>
    public event Func<Settings, IReadOnlyList<GlobalHotkey>>? Saved;

    public event Action? ConsentWithdrawn;

    public SettingsWindow() : this(() => new Settings(), PlatformFactory.Create()) { } // for the XAML previewer

    public SettingsWindow(Func<Settings> current, IPlatform platform)
    {
        _current = current;
        _platform = platform;
        InitializeComponent();
        FontFamily = App.TextFont;
        Icon = App.Icon("icon.png");
        Logo.Source = new Bitmap(AssetLoader.Open(App.Asset("icon.png")));
        Title = App.ProductName + " Options";
        ProductText.Text = App.ProductName;
        StartupCard.IsVisible = platform.SupportsHover;
        if (!platform.SupportsHover)
            FooterText.Text = "On this system only 'type and translate' is available for now. Click the tray icon to open it.";

        FillAbout();
        Load(current());
        Preview.Children.Add(_preview);
        Listen();
        UpdateState();
        DoneLoading();
    }

    /// <summary>Controls report their first values a little later, which must not count as changes by the user.</summary>
    private void DoneLoading() => Dispatcher.UIThread.Post(() => _loading = false, DispatcherPriority.Background);

    private void FillAbout()
    {
        AboutLogo.Source = Logo.Source;
        AboutName.Text = AppInfo.Name;
        AboutVersion.Text = "Version " + AppInfo.Version;
        foreach (var (label, value) in new[] { ("Author", AppInfo.Author), ("License", AppInfo.License) })
        {
            if (value.Length == 0) continue;
            var name = new TextBlock { Text = label, Width = 110 };
            name.Classes.Add("note");
            AboutRows.Children.Add(new StackPanel { Orientation = Avalonia.Layout.Orientation.Horizontal, Children = { name, new TextBlock { Text = value } } });
        }
        AboutRows.IsVisible = AboutRows.Children.Count > 0;
        RepositoryButton.IsVisible = AppInfo.Repository.Length > 0;
        RepositoryButton.Click += (_, _) => App.OpenLink(this, AppInfo.Repository);
        PrivacyButton.Click += (_, _) => App.OpenLink(this, AppInfo.PrivacyPolicy);
        WithdrawButton.Click += (_, _) => ConsentWithdrawn?.Invoke();
    }

    private void Load(Settings s)
    {
        LanguageBox.Fill(TargetLang, s.TargetLang, Choose);
        LanguageBox.Fill(FromLang, s.FromLang, new("auto", "Autodetect"));
        LanguageBox.Fill(ReverseLang, s.ReverseLang, Choose);
        (s.TranslateBy == TranslateBy.Point ? ByPoint : ByClick).IsChecked = true;
        TriggerKeyBox.ItemsSource = TtsKey.ItemsSource = Enum.GetValues<TriggerKey>();
        TriggerKeyBox.SelectedItem = s.PopupShowTrigger;
        TtsKey.SelectedItem = s.TtsKey;
        EnabledSwitch.IsChecked = !s.DisableEverywhere;
        Tts.IsChecked = s.Tts;
        ShowFromLang.IsChecked = s.ShowFromLang;
        WordKeyOnly.IsChecked = s.WordKeyOnly;
        SelectionKeyOnly.IsChecked = s.SelectionKeyOnly;
        Delay.Maximum = Math.Max(Delay.Maximum, s.Delay);
        Delay.Value = s.Delay;
        ShowOops.IsChecked = !s.DoNotShowOops;
        FontSizeBox.Value = s.FontSize;
        (s.Theme switch { PopupTheme.Light => ThemeLight, PopupTheme.Auto => ThemeAuto, _ => ThemeDark }).IsChecked = true;
        foreach (var p in Enum.GetValues<AccentPalette>())
        {
            var swatch = new RadioButton
            {
                Theme = (Avalonia.Styling.ControlTheme)Avalonia.Application.Current!.FindResource("Swatch")!,
                GroupName = "palette", Content = p.ToString(), Tag = p, Background = UI.Palette.Of(p).Swatch, IsChecked = p == s.Palette,
            };
            swatch.IsCheckedChanged += (_, _) => Changed();
            Palettes.Children.Add(swatch);
        }
        TypeHotkey.Text = s.TypeAndTranslateHotkey;
        CopyHotkey.Text = s.CopyTranslationHotkey;
        StartWithSystem.IsChecked = _platform.StartWithSystem;
        FillApps(ExceptApps, s.ExceptApps);
        FillApps(OnlyApps, s.OnlyApps);
    }

    private void Listen()
    {
        foreach (var box in new[] { TargetLang, ReverseLang, TriggerKeyBox, TtsKey }) box.SelectionChanged += (_, _) => Changed();
        FromLang.SelectionChanged += (_, _) =>
        {
            var from = LanguageBox.Value(FromLang);
            if (from != "auto") LanguageBox.Select(ReverseLang, from);
            Changed();
        };
        foreach (var toggle in new Avalonia.Controls.Primitives.ToggleButton[]
            { ByPoint, ByClick, EnabledSwitch, Tts, ShowFromLang, WordKeyOnly, SelectionKeyOnly, ShowOops, ThemeDark, ThemeLight, ThemeAuto, StartWithSystem })
            toggle.IsCheckedChanged += (_, _) => Changed();
        Delay.ValueChanged += (_, _) => Changed();
        FontSizeBox.ValueChanged += (_, _) => Changed();
        foreach (var box in new[] { TypeHotkey, CopyHotkey })
        {
            box.AddHandler(KeyDownEvent, OnHotkeyDown, Avalonia.Interactivity.RoutingStrategies.Tunnel);
            box.TextChanged += (_, _) => Changed();
        }

        var pages = new (RadioButton Tab, Control Page)[] { (TabGeneral, PageGeneral), (TabKeys, PageKeys), (TabLook, PageLook), (TabApps, PageApps), (TabAbout, PageAbout) };
        foreach (var (tab, page) in pages) tab.IsCheckedChanged += (_, _) => page.IsVisible = tab.IsChecked == true;

        Header.PointerPressed += (_, e) => { if (e.GetCurrentPoint(this).Properties.IsLeftButtonPressed) BeginMoveDrag(e); };
        MinimizeButton.Click += (_, _) => WindowState = WindowState.Minimized;
        CloseButton.Click += (_, _) => Close();
        Closing += (_, _) => { if (_save.IsEnabled) Save(); };
        _save.Tick += (_, _) => Save();
        _flash.Tick += (_, _) => { _flash.Stop(); SavedText.Opacity = 0; };
    }

    /// <summary>Shows a change that was made elsewhere, such as in the tray menu.</summary>
    public void Refresh()
    {
        _loading = true;
        EnabledSwitch.IsChecked = !_current().DisableEverywhere;
        FillApps(ExceptApps, _current().ExceptApps);
        UpdateState();
        DoneLoading();
    }

    private void Changed()
    {
        if (_loading) return;
        UpdateState();
        _save.Stop();
        _save.Start();
    }

    private void UpdateState()
    {
        var s = Read();
        ReverseLang.IsEnabled = s.FromLang == "auto";
        DelayCard.IsEnabled = s.TranslateBy == TranslateBy.Point && !s.WordKeyOnly;
        DelayCard.Opacity = DelayCard.IsEnabled ? 1 : 0.45;
        DelayText.Text = s.Delay.ToString();
        FontSizeText.Text = s.FontSize.ToString();
        EnabledText.Text = s.DisableEverywhere ? "Off" : "On";
        HeroNote.Text = s.TargetLang.Length == 0 ? "Choose a language to start"
            : s.DisableEverywhere ? "Paused everywhere"
            : s.TranslateBy == TranslateBy.Point ? "Point at any word on the screen" : "Click any word on the screen";
        UI.Palette.Apply(s.Palette);

        var sample = s.TargetLang == "ar"
            ? new Translation("discover", "en", "ar", false, true, [new("verb", ["اكتشف", "وجد", "كشف"]), new("noun", ["اكتشاف"])])
            : new Translation("découvrir", "fr", "en", false, true, [new("verb", ["discover", "find out", "uncover"]), new("noun", ["discovery"])]);
        _preview.Show(sample, s, PopupWindow.IsDark(s.Theme));
    }

    private void FillApps(StackPanel list, IEnumerable<string> values)
    {
        list.Children.Clear();
        foreach (var v in values) AddAppRow(list, v);
        AddAppRow(list, null);
    }

    private void AddAppRow(StackPanel list, string? value)
    {
        var box = new TextBox { Text = value, PlaceholderText = "Add a program..." };
        var button = new Button
        {
            Content = value is null ? "+" : "✕",
            Theme = (Avalonia.Styling.ControlTheme)Avalonia.Application.Current!.FindResource("Round")!,
            Margin = new Avalonia.Thickness(8, 0, 0, 0),
        };
        DockPanel.SetDock(button, Dock.Right);
        var row = new DockPanel { Children = { button, box } };
        var added = value is not null;
        void Add()
        {
            if (added || string.IsNullOrWhiteSpace(box.Text)) return;
            added = true;
            button.Content = "✕";
            AddAppRow(list, null);
            Changed();
        }
        button.Click += (_, _) =>
        {
            if (!added) { Add(); return; }
            list.Children.Remove(row);
            Changed();
        };
        box.KeyDown += (_, e) => { if (e.Key == Key.Enter) Add(); };
        box.TextChanged += (_, _) => Changed();
        list.Children.Add(row);
    }

    private static List<string> AppValues(StackPanel list) =>
        [.. list.Children.OfType<DockPanel>().Select(r => ((TextBox)r.Children[1]).Text?.Trim() ?? "").Where(t => t.Length > 0)];

    private static void OnHotkeyDown(object? sender, KeyEventArgs e)
    {
        if (e.Key == Key.Tab) return;
        e.Handled = true;
        var box = (TextBox)sender!;
        if (e.Key is Key.Back or Key.Delete) { box.Text = ""; return; }

        var name = e.Key switch
        {
            >= Key.A and <= Key.Z => e.Key.ToString(),
            >= Key.D0 and <= Key.D9 => ((char)('0' + (e.Key - Key.D0))).ToString(),
            >= Key.F1 and <= Key.F24 => e.Key.ToString(),
            _ => null,
        };
        var mods = e.KeyModifiers;
        // Without Ctrl, Alt or Win the shortcut would block normal typing.
        if (name is null || (mods & (KeyModifiers.Control | KeyModifiers.Alt | KeyModifiers.Meta)) == 0) return;
        List<string> parts = [];
        if (mods.HasFlag(KeyModifiers.Control)) parts.Add("Ctrl");
        if (mods.HasFlag(KeyModifiers.Alt)) parts.Add("Alt");
        if (mods.HasFlag(KeyModifiers.Shift)) parts.Add("Shift");
        if (mods.HasFlag(KeyModifiers.Meta)) parts.Add("Win");
        box.Text = string.Join("+", [.. parts, name]);
    }

    private Settings Read()
    {
        var now = _current();
        return new Settings
        {
            Version = now.Version,
            OnlineTranslationAccepted = now.OnlineTranslationAccepted,
            TargetLang = LanguageBox.Value(TargetLang),
            FromLang = LanguageBox.Value(FromLang),
            ReverseLang = LanguageBox.Value(ReverseLang),
            TranslateBy = ByClick.IsChecked == true ? TranslateBy.Click : TranslateBy.Point,
            Tts = Tts.IsChecked == true,
            TtsKey = (TriggerKey)TtsKey.SelectedItem!,
            ShowFromLang = ShowFromLang.IsChecked == true,
            WordKeyOnly = WordKeyOnly.IsChecked == true,
            SelectionKeyOnly = SelectionKeyOnly.IsChecked == true,
            PopupShowTrigger = (TriggerKey)TriggerKeyBox.SelectedItem!,
            Delay = (int)Delay.Value,
            DoNotShowOops = ShowOops.IsChecked != true,
            FontSize = (int)FontSizeBox.Value,
            Theme = ThemeLight.IsChecked == true ? PopupTheme.Light : ThemeAuto.IsChecked == true ? PopupTheme.Auto : PopupTheme.Dark,
            Palette = Palettes.Children.OfType<RadioButton>().FirstOrDefault(r => r.IsChecked == true)?.Tag as AccentPalette? ?? now.Palette,
            DisableEverywhere = EnabledSwitch.IsChecked != true,
            ExceptApps = AppValues(ExceptApps),
            OnlyApps = AppValues(OnlyApps),
            TypeAndTranslateHotkey = TypeHotkey.Text ?? "",
            CopyTranslationHotkey = CopyHotkey.Text ?? "",
            LastTypedFrom = now.LastTypedFrom,
            LastTypedTo = now.LastTypedTo,
        };
    }

    private void Save()
    {
        _save.Stop();
        var s = Read();
        var startup = StartWithSystem.IsChecked == true;
        var startupRefused = false;
        if (_platform.SupportsHover && _platform.StartWithSystem != startup)
        {
            _platform.StartWithSystem = startup;
            startupRefused = _platform.StartWithSystem != startup;
            if (startupRefused)
            {
                _loading = true;
                StartWithSystem.IsChecked = !startup;
                _loading = false;
            }
        }

        var failed = Saved?.Invoke(s) ?? [];
        ProblemText.IsVisible = failed.Count > 0 || startupRefused;
        ProblemText.Text = startupRefused ? "Windows did not change this. Use Settings > Apps > Startup." : "Already used by another program: " + string.Join(", ",
            failed.Select(f => f == GlobalHotkey.TypeAndTranslate ? s.TypeAndTranslateHotkey : s.CopyTranslationHotkey));
        SavedText.Opacity = 1;
        _flash.Stop();
        _flash.Start();
    }
}

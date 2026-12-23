using Avalonia;
using Avalonia.Controls;
using Avalonia.Input;
using Tayfly.Core;

namespace Tayfly.UI;

public partial class TypeTranslateWindow : Window
{
    public event Func<string, string, string, Task>? TranslateRequested;
    public event Action<string, bool>? DisableInAppChanged;
    public event Action<bool>? DisableEverywhereChanged;

    public TypeTranslateWindow() : this(new Settings(), null) { } // for the XAML previewer

    public TypeTranslateWindow(Settings s, string? process)
    {
        InitializeComponent();
        Icon = App.Icon("icon.png");
        FontFamily = App.TextFont;

        LanguageBox.Fill(From, s.LastTypedFrom.Length > 0 ? s.LastTypedFrom : "auto", new("auto", "Autodetect"));
        LanguageBox.Fill(To, s.LastTypedTo.Length > 0 ? s.LastTypedTo : s.TargetLang.Length > 0 ? s.TargetLang : "en");
        DisableEverywhere.IsChecked = s.DisableEverywhere;
        DisableInAppRow.IsVisible = process is not null;
        if (process is not null)
        {
            DisableInAppText.Text = $"Disable in {process}";
            DisableInApp.IsChecked = s.ExceptApps.Any(p => Settings.Matches(p, process, ""));
            DisableInApp.IsCheckedChanged += (_, _) => DisableInAppChanged?.Invoke(process, DisableInApp.IsChecked == true);
        }
        DisableEverywhere.IsCheckedChanged += (_, _) => DisableEverywhereChanged?.Invoke(DisableEverywhere.IsChecked == true);

        void UpdateSwap() => Swap.IsEnabled = LanguageBox.Value(From) != "auto";
        From.SelectionChanged += (_, _) => UpdateSwap();
        UpdateSwap();
        Swap.Click += (_, _) =>
        {
            var (from, to) = (LanguageBox.Value(From), LanguageBox.Value(To));
            LanguageBox.Select(From, to);
            LanguageBox.Select(To, from);
        };
        CloseButton.Click += (_, _) => Close();
        KeyDown += (_, e) => { if (e.Key == Key.Escape) Close(); };
        Go.Click += async (_, _) =>
        {
            if (string.IsNullOrWhiteSpace(Input.Text) || TranslateRequested is null) return;
            try { await TranslateRequested(Input.Text, LanguageBox.Value(From), LanguageBox.Value(To)); }
            catch (Exception e) { Log.Error(e); }
        };
        Opened += (_, _) =>
        {
            if (Screens.ScreenFromWindow(this) is { } screen)
            {
                var gap = (int)(15 * screen.Scaling);
                Position = new PixelPoint(screen.WorkingArea.Right - ScreenBounds.Width - gap, screen.WorkingArea.Y + gap);
            }
            Input.Focus();
        };
    }

    public RectPx ScreenBounds => new(Position.X, Position.Y,
        Position.X + (int)(Bounds.Width * RenderScaling), Position.Y + (int)(Bounds.Height * RenderScaling));
}

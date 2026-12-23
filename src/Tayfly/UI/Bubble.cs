using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.Documents;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Media.Imaging;
using Avalonia.Platform;
using Tayfly.Core;

namespace Tayfly.UI;

/// <summary>The card that shows a translation. Used by the popup and by the preview in the settings.</summary>
public sealed class Bubble : Border
{
    private const int MaxTitle = 28;
    private static readonly Lazy<Bitmap> Logo = new(() => new Bitmap(AssetLoader.Open(App.Asset("icon.png"))));
    private readonly StackPanel _rows = new() { Spacing = 6 };

    private sealed record Colors(string Text, string Muted, string Error, string Card, string Edge, string Chip)
    {
        public static readonly Colors Dark = new("#F5F5F7", "#9A9AA0", "#F78FA7", "#1C1C1E", "#3A3A3E", "#2E2E32");
        public static readonly Colors Light = new("#1A1A1C", "#74747A", "#C62F4B", "#FCFCFD", "#D9D9DE", "#ECECF0");
    }

    public Bubble()
    {
        Padding = new Thickness(14, 11, 14, 12);
        CornerRadius = new CornerRadius(14);
        BorderThickness = new Thickness(1);
        Child = _rows;
    }

    private Colors Begin(Settings s, bool dark)
    {
        var c = dark ? Colors.Dark : Colors.Light;
        Background = Brush.Parse(c.Card);
        BorderBrush = Brush.Parse(c.Edge);
        BoxShadow = BoxShadows.Parse(dark ? "0 6 18 0 #80000000" : "0 6 18 0 #38000000");
        TextElement.SetFontSize(this, s.FontSize);
        TextElement.SetFontFamily(this, App.TextFont);
        _rows.Children.Clear();
        AddBrand(s, c);
        return c;
    }

    /// <summary>The app name on top, so that it is clear which program the popup belongs to.</summary>
    private void AddBrand(Settings s, Colors c)
    {
        var name = Text(App.ProductName, c.Muted, FontWeight.Medium);
        name.FontSize = s.FontSize * 0.78;
        name.VerticalAlignment = VerticalAlignment.Center;
        var logo = new Image { Source = Logo.Value, Width = s.FontSize * 1.15, Height = s.FontSize * 1.15 };
        RenderOptions.SetBitmapInterpolationMode(logo, BitmapInterpolationMode.HighQuality);
        _rows.Children.Add(new Border
        {
            BorderBrush = Brush.Parse(c.Chip),
            BorderThickness = new Thickness(0, 0, 0, 1),
            Padding = new Thickness(0, 0, 0, 7),
            Margin = new Thickness(0, 0, 0, 2),
            Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 6, Children = { logo, name } },
        });
    }

    public void Show(Translation t, Settings s, bool dark)
    {
        var c = Begin(s, dark);
        if (!t.Succeeded)
        {
            _rows.Children.Add(Text("Oops.. No translation found.", c.Muted));
            return;
        }

        var source = s.ShowFromLang ? Languages.Find(t.SourceLang) : null;
        var isShort = t.Word.Length <= MaxTitle && !t.Word.Contains('\n');
        if (isShort || source is not null)
        {
            var header = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 8 };
            header.Children.Add(new Ellipse
            {
                Width = 7, Height = 7, VerticalAlignment = VerticalAlignment.Center,
                Fill = UI.Palette.Of(s.Palette).AccentBrush is var accent && dark ? accent : Brush.Parse(c.Text),
            });
            if (isShort) header.Children.Add(Text(t.Word, c.Text, FontWeight.SemiBold));
            if (source is not null)
            {
                var label = Text(source.Label, c.Muted);
                label.FontSize = s.FontSize * 0.82;
                label.VerticalAlignment = VerticalAlignment.Center;
                header.Children.Add(label);
            }
            _rows.Children.Add(header);
        }

        var rtl = Languages.IsRtl(t.TargetLang);
        foreach (var m in t.Meanings)
        {
            var row = new DockPanel { FlowDirection = rtl ? FlowDirection.RightToLeft : FlowDirection.LeftToRight };
            if (!string.IsNullOrEmpty(m.PartOfSpeech))
            {
                var label = Text(m.PartOfSpeech, c.Muted);
                label.FontSize = s.FontSize * 0.78;
                label.FlowDirection = FlowDirection.LeftToRight;
                var chip = new Border
                {
                    Child = label, Background = Brush.Parse(c.Chip), CornerRadius = new CornerRadius(99),
                    Padding = new Thickness(8, 2), Margin = new Thickness(0, 2, 8, 0), VerticalAlignment = VerticalAlignment.Top,
                };
                DockPanel.SetDock(chip, Dock.Left);
                row.Children.Add(chip);
            }
            var words = Text(m.Display, c.Text);
            words.FontSize = s.FontSize * 1.1;
            words.TextWrapping = TextWrapping.Wrap;
            row.Children.Add(words);
            _rows.Children.Add(row);
        }
    }

    public void ShowError(string message, Settings s, bool dark)
    {
        var c = Begin(s, dark);
        _rows.Children.Add(Text("Something went wrong", c.Error, FontWeight.SemiBold));
        var text = Text(message, c.Muted);
        text.TextWrapping = TextWrapping.Wrap;
        _rows.Children.Add(text);
    }

    private static TextBlock Text(string text, string color, FontWeight weight = FontWeight.Normal) =>
        new() { Text = text, Foreground = Brush.Parse(color), FontWeight = weight };
}

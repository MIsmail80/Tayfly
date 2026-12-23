using Avalonia;
using Avalonia.Media;
using Tayfly.Core;

namespace Tayfly.UI;

/// <summary>Accent colours. The neutral colours are in Theme.axaml.</summary>
public sealed record Palette(string Accent, string Second, string Soft, string From, string Mid, string To)
{
    public static Palette Of(AccentPalette p) => p switch
    {
        AccentPalette.Ember => new("#FFB354", "#FF8A7A", "#FDE0C4", "#F3AE7E", "#FFFDFB", "#FAD9B8"),
        AccentPalette.Mint => new("#5FDDB0", "#F5C265", "#CDF3E6", "#8AD7BA", "#F7FFFC", "#B9E9D6"),
        AccentPalette.Lilac => new("#A9B4FF", "#F29AD2", "#E2D8FB", "#B9A3F0", "#FBFAFF", "#D1C3F7"),
        AccentPalette.Graphite => new("#C6F04D", "#FFFFFF", "#CDD0D8", "#B4B8C2", "#F6F7FA", "#CFD3DB"),
        _ => new("#4DD6E0", "#E58AEF", "#CFE5FB", "#8CB7EE", "#F8FBFF", "#B8D5F8"),
    };

    public IBrush AccentBrush => Brush.Parse(Accent);

    public IBrush Hero => new LinearGradientBrush
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = RelativePoint.BottomRight,
        GradientStops = { new(Color.Parse(From), 0), new(Color.Parse(Mid), 0.55), new(Color.Parse(To), 1) },
    };

    /// <summary>Two-tone swatch for the palette picker.</summary>
    public IBrush Swatch => new LinearGradientBrush
    {
        StartPoint = RelativePoint.TopLeft,
        EndPoint = RelativePoint.BottomRight,
        GradientStops = { new(Color.Parse(Soft), 0), new(Color.Parse(From), 0.6), new(Color.Parse(Accent), 0.62), new(Color.Parse(Accent), 1) },
    };

    public static void Apply(AccentPalette p)
    {
        if (Application.Current is not { } app) return;
        var palette = Of(p);
        app.Resources["AccentBrush"] = palette.AccentBrush;
        app.Resources["HeroBrush"] = palette.Hero;
    }
}

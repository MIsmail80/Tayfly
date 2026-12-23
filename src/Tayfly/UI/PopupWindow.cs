using Avalonia;
using Avalonia.Animation;
using Avalonia.Controls;
using Avalonia.Media;
using Avalonia.Platform;
using Avalonia.Threading;
using Tayfly.Core;
using Tayfly.Platform;

namespace Tayfly.UI;

/// <summary>The translation bubble. It ignores the mouse and never takes focus.</summary>
public sealed class PopupWindow : Window, IPopup
{
    private const double ShadowMargin = 26, MaxTextWidth = 560;

    private readonly IPlatform _platform;
    private readonly Func<Settings> _settings;
    private readonly Bubble _bubble;
    private volatile bool _visible;
    private int _version;

    public PopupWindow(IPlatform platform, Func<Settings> settings)
    {
        _platform = platform;
        _settings = settings;
        Title = "Tayfly popup";
        WindowDecorations = WindowDecorations.None;
        Topmost = true;
        ShowInTaskbar = false;
        ShowActivated = false;
        CanResize = false;
        Focusable = false;
        SizeToContent = SizeToContent.WidthAndHeight;
        WindowStartupLocation = WindowStartupLocation.Manual;
        Background = Brushes.Transparent;
        TransparencyLevelHint = [WindowTransparencyLevel.Transparent];
        Content = _bubble = new Bubble
        {
            Margin = new Thickness(ShadowMargin),
            MaxWidth = MaxTextWidth,
            Transitions = [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(160) }],
        };
    }

    bool IPopup.IsVisible => _visible;

    void IPopup.Hide() => Hide();

    public new void Hide()
    {
        Interlocked.Increment(ref _version);
        if (!_visible) return;
        _visible = false;
        Dispatcher.UIThread.Post(() => { if (!_visible) base.Hide(); });
    }

    public void Show(Translation t, RectPx anchor) => ShowBubble(anchor, (s, dark) => _bubble.Show(t, s, dark));

    public void ShowError(string message, RectPx anchor) => ShowBubble(anchor, (s, dark) => _bubble.ShowError(message, s, dark));

    public static bool IsDark(PopupTheme theme) => theme == PopupTheme.Dark
        || theme == PopupTheme.Auto && Application.Current?.PlatformSettings?.GetColorValues().ThemeVariant == PlatformThemeVariant.Dark;

    private void ShowBubble(RectPx anchor, Action<Settings, bool> fill)
    {
        // Anything that hides the popup before the UI thread gets here cancels it.
        var version = Interlocked.Increment(ref _version);
        _visible = true;
        Dispatcher.UIThread.Post(() =>
        {
            if (version != Volatile.Read(ref _version)) return;

            var s = _settings();
            fill(s, IsDark(s.Theme));

            var screen = Screens.ScreenFromPoint(new PixelPoint(anchor.Left, anchor.Top)) ?? Screens.Primary;
            if (screen is null) return;
            var area = screen.WorkingArea;
            _bubble.MaxWidth = Math.Min(MaxTextWidth, area.Width / screen.Scaling - 40);
            _bubble.Opacity = 0;

            // Go to the target screen first, so that the size is measured with its scaling.
            if (!base.IsVisible) Position = area.Position;
            base.Show();
            if (TryGetPlatformHandle()?.Handle is { } handle) _platform.MakePassive(handle);
            UpdateLayout();

            var margin = ShadowMargin * screen.Scaling;
            var width = (int)Math.Ceiling(_bubble.Bounds.Width * screen.Scaling);
            var height = (int)Math.Ceiling(_bubble.Bounds.Height * screen.Scaling);
            var (x, y) = PopupPlacement.Place(anchor, width, height, new(area.X, area.Y, area.Right, area.Bottom));
            Position = new PixelPoint((int)(x - margin), (int)(y - margin));
            _bubble.Opacity = 1;
        });
    }
}

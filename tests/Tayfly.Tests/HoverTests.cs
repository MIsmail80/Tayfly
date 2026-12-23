using System.Net;
using Tayfly.Core;
using Tayfly.Platform;

namespace Tayfly.Tests;

public class HoverTests
{
    private sealed class FakePlatform : IPlatform
    {
        public (int X, int Y) CursorPosition { get; set; }
        public bool IsLeftButtonDown { get; set; }
        public HashSet<TriggerKey> Keys { get; } = [];
        public CapturedText? Selection { get; set; }
        public bool SupportsHover => true;
        public bool IsKeyDown(TriggerKey k) => Keys.Contains(k);
        public event Action? Scrolled { add { } remove { } }
        public event Action<GlobalHotkey>? HotkeyPressed { add { } remove { } }
        public AppWindow? WindowAt(int x, int y) => new("a.exe", "", false);
        public AppWindow? ForegroundWindow() => null;
        public Task<CapturedText?> CaptureSelectionAsync(int x, int y, bool i, CancellationToken ct) => Task.FromResult(Selection);
        public Task<CapturedText?> CaptureWordAsync(int x, int y, string f, CancellationToken ct) => Task.FromResult<CapturedText?>(new("house", false));
        public void MakePassive(IntPtr w) { }
        public IReadOnlyList<GlobalHotkey> SetHotkeys(IReadOnlyDictionary<GlobalHotkey, string> h) => [];
        public bool StartWithSystem { get; set; }
        public Task PlayAsync(byte[] mp3, CancellationToken ct) => Task.CompletedTask;
        public void Dispose() { }
    }

    private sealed class FakePopup : IPopup
    {
        public readonly SemaphoreSlim Shown = new(0);
        public string? Word;
        public bool IsVisible { get; private set; }
        public void Show(Translation t, RectPx a) { Word = t.Word; IsVisible = true; Shown.Release(); }
        public void ShowError(string m, RectPx a) => throw new InvalidOperationException(m);
        public void Hide() => IsVisible = false;
    }

    private sealed class Answer : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct) =>
            Task.FromResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent("""{"sentences":[{"trans":"x"}],"src":"en"}""") });
    }

    private readonly FakePlatform _os = new();
    private readonly FakePopup _popup = new();
    private readonly Settings _s = new() { TargetLang = "ar", OnlineTranslationAccepted = true };
    private readonly HoverController _c;
    public HoverTests() => _c = new(_os, new Translator(new(new Answer())), _popup, () => _s);

    private void Move(int x, long now) { _os.CursorPosition = (x, 0); _c.Step(now); }
    private Task<bool> Shown() => _popup.Shown.WaitAsync(2000);
    private Task<bool> NotShown() => _popup.Shown.WaitAsync(150);

    [Fact]
    public async Task ShowsAfterDelayAndHidesOnMove()
    {
        Move(100, 0);
        _c.Step(699);
        Assert.False(await NotShown());
        _c.Step(700);
        Assert.True(await Shown());
        Move(103, 800);
        Assert.True(_popup.IsVisible); // small movements are ignored
        Move(120, 900);
        Assert.False(_popup.IsVisible);
    }

    [Fact]
    public async Task ClickModeIgnoresHover()
    {
        _s.TranslateBy = TranslateBy.Click;
        Move(100, 0);
        _c.Step(1000);
        Assert.False(await NotShown());
        _os.IsLeftButtonDown = true; _c.Step(1025);
        _os.IsLeftButtonDown = false; _c.Step(1050);
        Assert.True(await Shown());
    }

    [Fact]
    public async Task KeyModeNeedsKey()
    {
        _s.WordKeyOnly = true;
        Move(100, 0);
        _c.Step(200);
        Assert.False(await NotShown());
        _os.Keys.Add(TriggerKey.Alt); _c.Step(300);
        Assert.True(await Shown());
    }

    [Fact]
    public async Task SelectionWinsAfterDragEnds()
    {
        _os.Selection = new("two words", true);
        _os.IsLeftButtonDown = true;
        Move(100, 0);
        _c.Step(700);
        Assert.False(await NotShown());
        _os.IsLeftButtonDown = false;
        _c.Step(1400);
        Assert.True(await Shown());
        Assert.Equal("two words", _popup.Word);
    }

    [Fact]
    public async Task NothingIsSentWithoutConsent()
    {
        _s.OnlineTranslationAccepted = false;
        _os.Selection = new("two words", true);
        Move(100, 0);
        _c.Step(700);
        Assert.False(await NotShown());
        _s.TranslateBy = TranslateBy.Click;
        _os.IsLeftButtonDown = true; _c.Step(1025);
        _os.IsLeftButtonDown = false; _c.Step(1050);
        Assert.False(await NotShown());
    }

    [Fact]
    public async Task DisabledShowsNothing()
    {
        _s.ExceptApps = ["a.exe"];
        Move(100, 0);
        _c.Step(700);
        Assert.False(await NotShown());
    }
}

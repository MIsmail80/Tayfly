using Tayfly.Core;
using Tayfly.Platform;

namespace Tayfly;

/// <summary>Where the controller shows its results. Called from background threads.</summary>
public interface IPopup
{
    bool IsVisible { get; }
    void Show(Translation translation, RectPx anchor);
    void ShowError(string message, RectPx anchor);
    void Hide();
}

/// <summary>
/// Watches the pointer and a few keys, and decides when to translate. Follows the rules of the TransOver extension.
/// The state is polled, so no keyboard hook is installed and no typed text is ever seen.
/// </summary>
public sealed class HoverController(IPlatform platform, Translator translator, IPopup popup, Func<Settings> settings)
{
    private const int MoveTolerance = 5, KeyModeDelay = 200;
    private static readonly TimeSpan Tick = TimeSpan.FromMilliseconds(25);

    private (int X, int Y) _last, _rest;
    private long? _stopAt;
    private bool _wasButtonDown, _wasTriggerDown, _wasTtsDown, _wasEscapeDown;
    private (int X, int Y) _pressedAt;
    private int _scrolled;
    private CancellationTokenSource _request = new();
    private CancellationTokenSource _speech = new();

    /// <summary>The most recent translation shown, for copying and reading aloud.</summary>
    public Translation? Last { get; set; }

    /// <summary>The last program the user worked in, for "Disable in this app".</summary>
    public AppWindow? LastApp { get; private set; }

    public async Task RunAsync(CancellationToken ct)
    {
        platform.Scrolled += () => Interlocked.Exchange(ref _scrolled, 1);
        _last = _rest = platform.CursorPosition;
        using var timer = new PeriodicTimer(Tick);
        while (await timer.WaitForNextTickAsync(ct))
            Step(Environment.TickCount64);
    }

    public void Step(long now)
    {
        var s = settings();
        var pos = platform.CursorPosition;

        if (Interlocked.Exchange(ref _scrolled, 0) == 1) Dismiss();

        if (pos != _last)
        {
            _last = pos;
            if (Math.Abs(pos.X - _rest.X) > MoveTolerance || Math.Abs(pos.Y - _rest.Y) > MoveTolerance)
            {
                Dismiss();
                _stopAt = now + (s.WordKeyOnly ? KeyModeDelay : s.Delay);
            }
        }

        var button = platform.IsLeftButtonDown;
        if (button && !_wasButtonDown) _pressedAt = pos;
        var clicked = !button && _wasButtonDown
            && Math.Abs(pos.X - _pressedAt.X) <= MoveTolerance && Math.Abs(pos.Y - _pressedAt.Y) <= MoveTolerance;
        _wasButtonDown = button;

        var trigger = platform.IsKeyDown(s.PopupShowTrigger);
        var triggerPressed = trigger && !_wasTriggerDown;
        _wasTriggerDown = trigger;

        var tts = platform.IsKeyDown(s.TtsKey);
        if (tts && !_wasTtsDown && s.Tts && popup.IsVisible) Speak();
        _wasTtsDown = tts;

        var escape = platform.IsKeyDown(TriggerKey.Escape);
        if (escape && !_wasEscapeDown) _speech.Cancel();
        _wasEscapeDown = escape;

        if (_stopAt is { } at && now >= at)
        {
            if (button) _stopAt = now + s.Delay; // dragging: wait until the selection is finished
            else
            {
                _stopAt = null;
                _rest = pos;
                if (platform.ForegroundWindow() is { IsOwn: false } app) LastApp = app;
                Start(s, pos,
                    word: s.TranslateBy == TranslateBy.Point && (!s.WordKeyOnly || trigger),
                    selection: !s.SelectionKeyOnly, pointerInside: true);
            }
        }
        else if (triggerPressed && _stopAt is null && (s.WordKeyOnly || s.SelectionKeyOnly))
        {
            _rest = pos;
            Start(s, pos,
                word: s.WordKeyOnly && s.TranslateBy == TranslateBy.Point,
                selection: s.SelectionKeyOnly, pointerInside: false);
        }

        if (clicked && s.TranslateBy == TranslateBy.Click && (!s.WordKeyOnly || trigger))
        {
            _rest = pos;
            _stopAt = null;
            Start(s, pos, word: true, selection: false, pointerInside: true);
        }
    }

    /// <summary>Drops the current translation and anything being read aloud.</summary>
    public void Stop()
    {
        _request.Cancel();
        _speech.Cancel();
        popup.Hide();
    }

    private void Dismiss()
    {
        _stopAt = null;
        _request.Cancel();
        popup.Hide();
    }

    private void Start(Settings s, (int X, int Y) pos, bool word, bool selection, bool pointerInside)
    {
        if (!s.OnlineTranslationAccepted || s.TargetLang.Length == 0 || s.DisableEverywhere || !(word || selection)) return;
        _request.Cancel();
        _request = new();
        var ct = _request.Token;
        _ = Task.Run(() => TranslateAtAsync(s, pos, word, selection, pointerInside, ct), CancellationToken.None);
    }

    private async Task TranslateAtAsync(Settings s, (int X, int Y) pos, bool word, bool selection, bool pointerInside, CancellationToken ct)
    {
        var anchor = new RectPx(pos.X, pos.Y, pos.X, pos.Y);
        try
        {
            if (platform.WindowAt(pos.X, pos.Y) is not { IsOwn: false } window || !s.IsEnabledFor(window.Process, window.Title)) return;

            CapturedText? text = null;
            if (selection) text = await platform.CaptureSelectionAsync(pos.X, pos.Y, pointerInside, ct);
            if (text is null && word) text = await platform.CaptureWordAsync(pos.X, pos.Y, s.FromLang, ct);
            if (text is null) return;

            anchor = text.Bounds ?? anchor;
            var result = await translator.TranslateAsync(text.Text, text.IsSelection, s, ct);
            if (ct.IsCancellationRequested || result is null) return;
            if (!result.Succeeded && s.DoNotShowOops) return;
            if (result.Succeeded) Last = result;
            popup.Show(result, anchor);
        }
        catch (OperationCanceledException) { }
        catch (TranslationException e)
        {
            if (!ct.IsCancellationRequested) popup.ShowError(e.Message, anchor);
        }
        catch (Exception e) { Log.Error(e); }
    }

    public void Speak()
    {
        if (Last is not { } t || !settings().OnlineTranslationAccepted) return;
        _speech.Cancel();
        _speech = new();
        var ct = _speech.Token;
        _ = Task.Run(async () =>
        {
            try
            {
                var (text, lang) = t.Speech;
                await platform.PlayAsync(await translator.GetSpeechAsync(text, lang, ct), ct);
            }
            catch (OperationCanceledException) { }
            catch (Exception e) { Log.Error(e); }
        }, CancellationToken.None);
    }
}

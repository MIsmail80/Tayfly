using System.Runtime.InteropServices;
using Tayfly.Core;
using Interop.UIAutomationClient;

namespace Tayfly.Platform.Windows;

/// <summary>Reads exact text from programs that expose it through UI Automation (browsers, Office, Notepad, ...).</summary>
internal sealed class UiaText
{
    private const int MaxSelection = 2000;
    private const int TextPatternId = 10014;
    private const int IsTextPatternAvailableId = 30040;
    private const int ListItemType = 50007;

    private readonly IUIAutomation _uia;
    private readonly IUIAutomationTreeWalker _textWalker;

    public UiaText()
    {
        var uia = new CUIAutomation8();
        // Hung programs must not hold the app for the default 20 seconds.
        if (uia is IUIAutomation2 v2)
        {
            v2.ConnectionTimeout = 1000;
            v2.TransactionTimeout = 1000;
        }
        _uia = uia;
        _textWalker = _uia.CreateTreeWalker(_uia.CreatePropertyCondition(IsTextPatternAvailableId, true));
    }

    /// <param name="ItemName">Name of the list item under the pointer, such as a desktop icon, when it has no readable text.</param>
    public sealed record Hit(string? Word, bool IsPassword, string? ItemName = null);

    public Hit WordAt(int x, int y)
    {
        var point = new tagPOINT { x = x, y = y };
        var element = ElementAt(point);
        if (element is null) return new(null, false);
        if (element.CurrentIsPassword != 0) return new(null, true);

        if (TextPattern(element) is not { } pattern)
            return new(null, false, element.CurrentControlType == ListItemType ? element.CurrentName : null);
        if (pattern.RangeFromPoint(point) is not { } range) return new(null, false);
        range.ExpandToEnclosingUnit(TextUnit.TextUnit_Word);

        // RangeFromPoint returns the nearest text, so make sure the pointer is really on it.
        foreach (var r in Rects(range))
            if (r.Contains(x, y, slack: 2))
                return new(WordFinder.WordAt(range.GetText(200), (x - r.Left) / (double)Math.Max(1, r.Width)), false);
        return new(null, false);
    }

    public bool HasTextAt(int x, int y) => ElementAt(new tagPOINT { x = x, y = y }) is { } element && TextPattern(element) is not null;

    public CapturedText? SelectionAt(int x, int y, bool requirePointerInside)
    {
        var element = requirePointerInside
            ? ElementAt(new tagPOINT { x = x, y = y })
            : _uia.GetFocusedElement();
        if (element is null || element.CurrentIsPassword != 0) return null;

        var selection = TextPattern(element)?.GetSelection();
        if (selection is null) return null;
        for (var i = 0; i < selection.Length; i++)
        {
            var range = selection.GetElement(i);
            var text = range.GetText(MaxSelection).Trim();
            if (text.Length == 0) continue;
            var rects = Rects(range).ToList();
            if (requirePointerInside && !rects.Any(r => r.Contains(x, y, slack: 6))) continue;
            RectPx? bounds = rects.Count == 0 ? null : new RectPx(
                rects.Min(r => r.Left), rects.Min(r => r.Top), rects.Max(r => r.Right), rects.Max(r => r.Bottom));
            return new(text, true, bounds);
        }
        return null;
    }

    /// <summary>
    /// Like ElementFromPoint, but looks through invisible full-screen overlays (NVIDIA, screen recorders, ...),
    /// which UI Automation reports instead of the window the user sees.
    /// </summary>
    private IUIAutomationElement? ElementAt(tagPOINT point)
    {
        var element = _uia.ElementFromPoint(point);
        var window = Native.WindowFromPoint(new Native.POINT { X = point.x, Y = point.y });
        if (element is null || window == IntPtr.Zero) return element;
        Native.GetWindowThreadProcessId(window, out var pid);
        if (element.CurrentProcessId == pid || Root(HandleOf(element)) == Root(window)) return element;

        element = _uia.ElementFromHandle(window);
        for (var depth = 0; depth < 8 && element is not null; depth++)
        {
            var children = element.FindAll(TreeScope.TreeScope_Children, _uia.ControlViewCondition);
            var inside = Enumerable.Range(0, Math.Min(children.Length, 500)).Select(children.GetElement).FirstOrDefault(c =>
            {
                var r = c.CurrentBoundingRectangle;
                return new RectPx(r.left, r.top, r.right, r.bottom).Contains(point.x, point.y);
            });
            if (inside is null) break;
            element = inside;
        }
        return element;
    }

    private IntPtr HandleOf(IUIAutomationElement? element)
    {
        for (; element is not null; element = _uia.RawViewWalker.GetParentElement(element))
            if (element.CurrentNativeWindowHandle is var h && h != IntPtr.Zero) return h;
        return IntPtr.Zero;
    }

    private static IntPtr Root(IntPtr window) => Native.GetAncestor(window, 2);

    private IUIAutomationTextPattern? TextPattern(IUIAutomationElement element)
    {
        try { return _textWalker.NormalizeElement(element)?.GetCurrentPattern(TextPatternId) as IUIAutomationTextPattern; }
        catch (COMException) { return null; } // thrown when neither the element nor its parents have text
    }

    private static IEnumerable<RectPx> Rects(IUIAutomationTextRange range)
    {
        if (range.GetBoundingRectangles() is not double[] d) yield break;
        for (var i = 0; i + 3 < d.Length; i += 4)
            yield return new((int)d[i], (int)d[i + 1], (int)Math.Ceiling(d[i] + d[i + 2]), (int)Math.Ceiling(d[i + 1] + d[i + 3]));
    }

    public static bool IsExpected(Exception e) =>
        e is COMException or InvalidCastException or UnauthorizedAccessException or ArgumentException or TimeoutException or NotImplementedException or InvalidOperationException;
}

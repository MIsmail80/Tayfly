using System.Runtime.InteropServices;
using System.Runtime.InteropServices.WindowsRuntime;
using Tayfly.Core;
using WinLanguage = Windows.Globalization.Language;
using Windows.Graphics.Imaging;
using Windows.Media.Ocr;
using static Tayfly.Platform.Windows.Native;

namespace Tayfly.Platform.Windows;

/// <summary>Reads the word under a screen point with the OCR engine built into Windows. Works with any program.</summary>
internal sealed class ScreenOcr
{
    private readonly Dictionary<string, OcrEngine?> _engines = [];

    public async Task<string?> WordAtAsync(int x, int y, string lang, double dpiScale, CancellationToken ct)
    {
        var engine = Engine(lang);
        if (engine is null) return null;

        // A strip around the pointer: wide enough for whole words, small enough to be fast.
        var screen = VirtualScreen();
        var left = Math.Max(screen.Left, x - (int)(240 * dpiScale));
        var right = Math.Min(screen.Right, x + (int)(240 * dpiScale));
        var top = Math.Max(screen.Top, y - (int)(50 * dpiScale));
        var bottom = Math.Min(screen.Bottom, y + (int)(50 * dpiScale));
        if (right <= left || bottom <= top) return null;

        // Small UI text is recognised far better when enlarged.
        var zoom = dpiScale >= 1.5 ? 2 : 3;
        int w = (right - left) * zoom, h = (bottom - top) * zoom;
        var pixels = Capture(left, top, right - left, bottom - top, w, h);
        if (pixels is null) return null;

        double px = (x - left + 0.5) * zoom, py = (y - top + 0.5) * zoom, slack = 3 * dpiScale * zoom;
        return await FindAsync(pixels) ?? (IsolateBrightText(pixels) ? await FindAsync(pixels) : null);

        async Task<string?> FindAsync(byte[] image)
        {
            using var bitmap = SoftwareBitmap.CreateCopyFromBuffer(image.AsBuffer(), BitmapPixelFormat.Bgra8, w, h, BitmapAlphaMode.Ignore);
            var result = await engine.RecognizeAsync(bitmap).AsTask(ct);
            foreach (var word in result.Lines.SelectMany(l => l.Words))
            {
                var r = word.BoundingRect;
                if (px >= r.Left - slack / 2 && px <= r.Right + slack / 2 && py >= r.Top - slack && py <= r.Bottom + slack)
                    return WordFinder.WordAt(word.Text, (px - r.Left) / r.Width);
            }
            return null;
        }
    }

    /// <summary>Turns white text on a picture, such as a desktop caption, into black on white.</summary>
    /// <returns>False when there is too little or too much white for it to be text.</returns>
    private static bool IsolateBrightText(byte[] bgra)
    {
        const byte white = 205;
        var bright = 0;
        for (var i = 0; i < bgra.Length; i += 4)
        {
            var isText = Math.Min(bgra[i], Math.Min(bgra[i + 1], bgra[i + 2])) >= white;
            if (isText) bright++;
            bgra[i] = bgra[i + 1] = bgra[i + 2] = isText ? (byte)0 : (byte)255;
        }
        var share = bright / (bgra.Length / 4.0);
        return share is > 0.002 and < 0.35;
    }

    private OcrEngine? Engine(string lang)
    {
        lock (_engines)
        {
            if (_engines.TryGetValue(lang, out var e)) return e;
            if (lang != "auto")
            {
                var tag = lang switch { "iw" => "he", "zh-CN" => "zh-Hans", "zh-TW" => "zh-Hant", "no" => "nb", _ => lang };
                if (WinLanguage.IsWellFormed(tag)) e = OcrEngine.TryCreateFromLanguage(new WinLanguage(tag));
            }
            e ??= OcrEngine.TryCreateFromUserProfileLanguages();
            e ??= OcrEngine.AvailableRecognizerLanguages.Select(OcrEngine.TryCreateFromLanguage).FirstOrDefault(x => x is not null);
            return _engines[lang] = e;
        }
    }

    private static RectPx VirtualScreen()
    {
        int x = GetSystemMetrics(76), y = GetSystemMetrics(77);
        return new(x, y, x + GetSystemMetrics(78), y + GetSystemMetrics(79));
    }

    private static byte[]? Capture(int x, int y, int sw, int sh, int w, int h)
    {
        const uint srcCopy = 0x00CC0020;
        const int halftone = 4;
        var screen = GetDC(IntPtr.Zero);
        var dc = CreateCompatibleDC(screen);
        var info = new BITMAPINFOHEADER { Size = Marshal.SizeOf<BITMAPINFOHEADER>(), Width = w, Height = -h, Planes = 1, BitCount = 32 };
        var dib = CreateDIBSection(dc, ref info, 0, out var bits, IntPtr.Zero, 0);
        try
        {
            if (dib == IntPtr.Zero) return null;
            var old = SelectObject(dc, dib);
            SetStretchBltMode(dc, halftone);
            SetBrushOrgEx(dc, 0, 0, IntPtr.Zero);
            var ok = StretchBlt(dc, 0, 0, w, h, screen, x, y, sw, sh, srcCopy);
            byte[]? data = null;
            if (ok)
            {
                data = new byte[w * h * 4];
                Marshal.Copy(bits, data, 0, data.Length);
            }
            SelectObject(dc, old);
            return data;
        }
        finally
        {
            if (dib != IntPtr.Zero) DeleteObject(dib);
            DeleteDC(dc);
            ReleaseDC(IntPtr.Zero, screen);
        }
    }
}

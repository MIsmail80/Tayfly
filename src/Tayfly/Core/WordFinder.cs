using System.Text.RegularExpressions;

namespace Tayfly.Core;

public static partial class WordFinder
{
    [GeneratedRegex(@"[\p{L}\p{M}]+(?:['’][\p{L}\p{M}]+)*")]
    private static partial Regex WordRegex();

    /// <summary>
    /// Picks the word at a horizontal position inside a chunk of text such as "foo-bar," or "(word)".
    /// </summary>
    /// <param name="fraction">Pointer position from the left edge (0) to the right edge (1) of the chunk.</param>
    public static string? WordAt(string text, double fraction)
    {
        text = text.Trim();
        var words = WordRegex().Matches(text);
        if (words.Count == 0) return null;
        if (IsRtl(words[0].Value[0])) fraction = 1 - fraction;
        var pos = Math.Clamp(fraction, 0, 1) * text.Length;
        return words.MinBy(m => pos < m.Index ? m.Index - pos : Math.Max(0, pos - m.Index - m.Length))!.Value;
    }

    /// <summary>Turns a file or icon name into text that can be translated: "annual_report.pdf" gives "annual report".</summary>
    public static string? CleanName(string name)
    {
        var text = SeparatorRegex().Replace(ExtensionRegex().Replace(name.Trim(), ""), " ").Trim();
        return text.Length is > 0 and <= 80 && text.Any(char.IsLetter) ? text : null;
    }

    /// <summary>Fixes small OCR mistakes with the help of the text that is known to be there. Null when it is a different text.</summary>
    public static string? Correct(string word, string knownText)
    {
        var best = WordRegex().Matches(knownText).Select(m => m.Value)
            .Select(w => (Word: w, Distance: Distance(w.ToLowerInvariant(), word.ToLowerInvariant())))
            .OrderBy(x => x.Distance).FirstOrDefault();
        return best.Word is not null && best.Distance <= Math.Max(1, word.Length / 3) ? best.Word : null;
    }

    private static int Distance(string a, string b)
    {
        var row = Enumerable.Range(0, b.Length + 1).ToArray();
        for (var i = 1; i <= a.Length; i++)
        {
            var diagonal = row[0];
            row[0] = i;
            for (var j = 1; j <= b.Length; j++)
                (diagonal, row[j]) = (row[j], Math.Min(Math.Min(row[j], row[j - 1]) + 1, diagonal + (a[i - 1] == b[j - 1] ? 0 : 1)));
        }
        return row[^1];
    }

    [GeneratedRegex(@"\.[A-Za-z0-9]{1,5}$")]
    private static partial Regex ExtensionRegex();

    [GeneratedRegex(@"[_\-\s]+")]
    private static partial Regex SeparatorRegex();

    private static bool IsRtl(char c) => c is >= '\u0590' and <= '\u08FF' or >= '\uFB1D' and <= '\uFEFC';
}

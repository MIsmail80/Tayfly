using System.Net;
using System.Text.Json;

namespace Tayfly.Core;

/// <summary>One dictionary line (with a part of speech) or a plain translation (without one).</summary>
public sealed record Meaning(string? PartOfSpeech, IReadOnlyList<string> Words)
{
    private const int Shown = 5;
    public string Display => string.Join(", ", Words.Take(Shown)) + (Words.Count > Shown ? "..." : "");
    public string Plain => string.Join(", ", Words.Take(Shown));
}

public sealed record Translation(
    string Word, string SourceLang, string TargetLang, bool IsReverse, bool Succeeded, IReadOnlyList<Meaning> Meanings)
{
    public string ToClipboardText() => string.Join("\n",
        Meanings.Select(m => string.IsNullOrEmpty(m.PartOfSpeech) ? m.Plain : $"{m.PartOfSpeech}: {m.Plain}"));

    /// <summary>The text to read aloud: always the foreign-language side.</summary>
    public (string Text, string Lang) Speech => IsReverse
        ? (string.Join("\n", Meanings.Select(m => m.Plain)), TargetLang)
        : (Word, SourceLang);
}

/// <summary>An error that should be shown to the user.</summary>
public sealed class TranslationException(string message) : Exception(message);

/// <summary>Client for the key-less Google Translate endpoints that the TransOver extension uses.</summary>
public sealed class Translator(HttpClient http, TimeProvider? clock = null)
{
    private const string DictUrl = "https://clients5.google.com/translate_a/single?dj=1&dt=t&dt=sp&dt=ld&dt=bd&client=dict-chrome-ex";
    private const string GtxUrl = "https://translate.googleapis.com/translate_a/single?client=gtx&dt=t&dt=bd&dj=1&source=input";
    private const int CacheSize = 500;

    private readonly TimeProvider _clock = clock ?? TimeProvider.System;
    private readonly Dictionary<(string, string, string), Translation> _cache = [];
    private DateTimeOffset _blockedUntil;
    private int _blockedCount;

    /// <summary>Translates with the user's settings, including the reverse direction.</summary>
    /// <returns>Null when there is nothing to show.</returns>
    public async Task<Translation?> TranslateAsync(string text, bool isSelection, Settings s, CancellationToken ct)
    {
        var from = isSelection ? "auto" : s.FromLang;
        var (result, detected) = await RequestAsync(text, from, s.TargetLang, ct);

        // The text is already in the target language, so translate it the other way round.
        var alreadyTarget = Languages.Same(detected, s.TargetLang) && (from == "auto" || result is { Succeeded: false });
        if (alreadyTarget && s.ReverseLang.Length > 0 && !Languages.Same(s.ReverseLang, s.TargetLang))
        {
            var (reversed, _) = await RequestAsync(text, s.TargetLang, s.ReverseLang, ct);
            return reversed is null ? null : reversed with { IsReverse = true };
        }
        return result;
    }

    public async Task<Translation?> TranslateAsync(string text, string from, string to, CancellationToken ct) =>
        (await RequestAsync(text, from, to, ct)).Result;

    private async Task<(Translation? Result, string? Detected)> RequestAsync(string text, string from, string to, CancellationToken ct)
    {
        text = text.Trim();
        var key = (text, from, to);
        lock (_cache)
            if (_cache.TryGetValue(key, out var hit)) return (hit, hit.SourceLang);

        var now = _clock.GetUtcNow();
        if (now < _blockedUntil)
        {
            // Remind the user now and then instead of on every word.
            if (_blockedCount++ % 3 == 0) throw new TranslationException(BlockedMessage(now));
            return (null, null);
        }

        var query = $"&sl={from}&tl={to}&q={Uri.EscapeDataString(text)}";
        var (status, doc) = await GetAsync(DictUrl + query, ct);
        if (doc is null)
        {
            (var second, doc) = await GetAsync(GtxUrl + query, ct);
            if (doc is null)
            {
                // Pause only when both services refuse; one of them often stays blocked on shared networks.
                if (status == HttpStatusCode.TooManyRequests && second == HttpStatusCode.TooManyRequests)
                {
                    _blockedUntil = now.AddMinutes(30);
                    _blockedCount = 1;
                    throw new TranslationException(BlockedMessage(now));
                }
                throw new TranslationException($"Translation request failed with status {(int)(status == HttpStatusCode.OK ? second : status)}.");
            }
        }

        using (doc)
        {
            var (result, detected) = Parse(doc.RootElement, text, from, to);
            if (result.Succeeded)
                lock (_cache)
                {
                    if (_cache.Count >= CacheSize) _cache.Clear();
                    _cache[key] = result;
                }
            return (result, detected);
        }
    }

    private string BlockedMessage(DateTimeOffset now) =>
        $"Too many requests - translation is temporarily disabled. Will retry in {Math.Ceiling((_blockedUntil - now).TotalMinutes)} minutes.";

    private async Task<(HttpStatusCode, JsonDocument?)> GetAsync(string url, CancellationToken ct)
    {
        try
        {
            using var response = await http.GetAsync(url, ct);
            if (!response.IsSuccessStatusCode) return (response.StatusCode, null);
            var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync(ct));
            if (doc.RootElement.ValueKind == JsonValueKind.Object
                && (doc.RootElement.TryGetProperty("sentences", out _) || doc.RootElement.TryGetProperty("dict", out _)))
                return (response.StatusCode, doc);
            doc.Dispose();
            return (response.StatusCode, null);
        }
        catch (JsonException)
        {
            return (HttpStatusCode.OK, null);
        }
        catch (HttpRequestException)
        {
            throw new TranslationException("Cannot reach the translation service. Check your internet connection.");
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            throw new TranslationException("The translation service did not answer in time.");
        }
    }

    public static (Translation Result, string? Detected) Parse(JsonElement root, string text, string from, string to)
    {
        var src = Str(root, "src");
        var detected = root.TryGetProperty("ld_result", out var ld)
            && ld.TryGetProperty("srclangs", out var langs) && langs.ValueKind == JsonValueKind.Array && langs.GetArrayLength() > 0
                ? langs[0].GetString() : src;
        var source = src ?? (from == "auto" ? "" : from);

        List<Meaning> meanings = [];
        if (root.TryGetProperty("dict", out var dict) && dict.ValueKind == JsonValueKind.Array)
        {
            foreach (var d in dict.EnumerateArray())
            {
                if (!d.TryGetProperty("entry", out var entries)) continue;
                var words = entries.EnumerateArray().Select(e =>
                {
                    // "previous_word" carries an article, e.g. "la" + "maison" or "l'" + "eau".
                    var word = Str(e, "word") ?? "";
                    var previous = Str(e, "previous_word");
                    return string.IsNullOrEmpty(previous) ? word
                        : previous.EndsWith('\'') ? previous + word : $"{previous} {word}";
                }).Where(w => w.Length > 0).ToList();
                if (words.Count > 0) meanings.Add(new(Str(d, "pos"), words));
            }
        }

        if (meanings.Count == 0 && root.TryGetProperty("sentences", out var sentences) && sentences.ValueKind == JsonValueKind.Array)
        {
            var translated = string.Concat(sentences.EnumerateArray().Select(x => Str(x, "trans"))).Trim();
            // Google echoes the input when it has no translation.
            if (translated.Length > 0 && !translated.Equals(text.Trim(), StringComparison.OrdinalIgnoreCase))
                meanings.Add(new(null, [translated]));
        }

        return (new(text, source, to, false, meanings.Count > 0, meanings), detected);
    }

    private static string? Str(JsonElement e, string name) =>
        e.TryGetProperty(name, out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;

    public async Task<byte[]> GetSpeechAsync(string text, string lang, CancellationToken ct)
    {
        if (text.Length > 200) text = text[..200]; // limit of the service
        return await http.GetByteArrayAsync(
            $"https://translate.google.com/translate_tts?client=tw-ob&q={Uri.EscapeDataString(text)}&tl={lang}", ct);
    }
}

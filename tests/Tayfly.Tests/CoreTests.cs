using System.Net;
using Tayfly.Core;

namespace Tayfly.Tests;

public class CoreTests
{
    [Theory]
    [InlineData("house", 0.5, "house")]
    [InlineData("(house),", 0.5, "house")]
    [InlineData("don't ", 0.9, "don't")]
    [InlineData("left-right", 0.1, "left")]
    [InlineData("left-right", 0.9, "right")]
    [InlineData("كتاب،", 0.5, "كتاب")]
    [InlineData("1234", 0.5, null)]
    [InlineData("", 0.5, null)]
    public void FindsWord(string text, double at, string? expected) => Assert.Equal(expected, WordFinder.WordAt(text, at));

    [Theory]
    [InlineData("annual_report-2026.pdf", "annual report 2026")]
    [InlineData("Recycle Bin", "Recycle Bin")]
    [InlineData("123", null)]
    public void CleansNames(string name, string? expected) => Assert.Equal(expected, WordFinder.CleanName(name));

    [Theory]
    [InlineData("Recyc1e", "Recycle Bin", "Recycle")]
    [InlineData("bin", "Recycle Bin", "Bin")]
    [InlineData("nne", "OpenVPN Connect", null)]
    public void CorrectsOcr(string read, string known, string? expected) => Assert.Equal(expected, WordFinder.Correct(read, known));

    private static readonly RectPx Screen = new(0, 0, 1000, 800);

    [Theory]
    [InlineData(500, 400, 510, 340)]  // above, right
    [InlineData(950, 400, 740, 340)]  // no space at the right
    [InlineData(500, 20, 510, 30)]    // no space above
    public void PlacesPopup(int x, int y, int left, int top) =>
        Assert.Equal((left, top), PopupPlacement.Place(new(x, y, x, y), 200, 50, Screen));

    [Fact]
    public void PlacesPopupOnSecondScreen() =>
        Assert.Equal((-1090, 340), PopupPlacement.Place(new(-1100, 400, -1100, 400), 200, 50, new(-1920, 0, 0, 800)));

    [Fact]
    public void AppLists()
    {
        var s = new Settings { ExceptApps = ["^winword\\.exe$", "YouTube", "C++ ("] };
        Assert.False(s.IsEnabledFor("WINWORD.exe", "Doc"));
        Assert.False(s.IsEnabledFor("chrome.exe", "Cats - YouTube"));
        Assert.False(s.IsEnabledFor("x.exe", "about c++ (book)")); // invalid regex is plain text
        Assert.True(s.IsEnabledFor("chrome.exe", "News"));
        s.OnlyApps = ["chrome"];
        Assert.True(s.IsEnabledFor("chrome.exe", "News"));
        Assert.False(s.IsEnabledFor("notepad.exe", "News"));
    }

    [Fact]
    public void SettingsRoundTripAndBadFile()
    {
        var path = Path.Combine(Directory.CreateTempSubdirectory().FullName, "s.json");
        new Settings { Version = 2, TargetLang = "ar", Theme = PopupTheme.Auto, ExceptApps = ["a"] }.Save(path);
        var s = Settings.Load(path);
        Assert.Equal(("ar", PopupTheme.Auto, "a"), (s.TargetLang, s.Theme, s.ExceptApps.Single()));
        File.WriteAllText(path, """{"TargetLang":"ar","Theme":"Light"}"""); // written by 0.1
        Assert.Equal(PopupTheme.Dark, Settings.Load(path).Theme);
        File.WriteAllText(path, "{oops");
        Assert.Equal("", Settings.Load(path).TargetLang);
        Assert.True(File.Exists(path + ".bad"));
    }
}

public class TranslatorTests
{
    private sealed class Fake(Func<string, (HttpStatusCode, string)> answer) : HttpMessageHandler
    {
        public List<string> Urls { get; } = [];
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage r, CancellationToken ct)
        {
            Urls.Add(r.RequestUri!.AbsoluteUri);
            var (code, body) = answer(r.RequestUri.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(code) { Content = new StringContent(body) });
        }
    }

    private const string House = """{"sentences":[{"trans":"منزل","orig":"house"}],"dict":[{"pos":"noun","entry":[{"word":"منزل"},{"word":"بيت"},{"word":"دار"},{"word":"مسكن"},{"word":"عائلة"},{"word":"أسرة"}]}],"src":"en"}""";
    private const string Echo = """{"sentences":[{"trans":"كتاب","orig":"كتاب"}],"src":"en","ld_result":{"srclangs":["ar"]}}""";
    private const string Book = """{"sentences":[{"trans":"book","orig":"كتاب"}],"src":"ar"}""";
    private static readonly Settings EnAr = new() { FromLang = "en", TargetLang = "ar", ReverseLang = "en" };

    [Fact]
    public async Task ParsesDictionaryAndCaches()
    {
        var fake = new Fake(_ => (HttpStatusCode.OK, House));
        var t = new Translator(new(fake));
        var r = await t.TranslateAsync("house", false, EnAr, default);
        await t.TranslateAsync("house", false, EnAr, default);
        Assert.Equal("noun", r!.Meanings.Single().PartOfSpeech);
        Assert.Equal("منزل, بيت, دار, مسكن, عائلة...", r.Meanings.Single().Display);
        Assert.Equal(("house", "en"), r.Speech);
        Assert.Contains("sl=en&tl=ar&q=house", fake.Urls.Single());
    }

    [Fact]
    public async Task SelectionIsAutodetected()
    {
        var fake = new Fake(_ => (HttpStatusCode.OK, House));
        await new Translator(new(fake)).TranslateAsync("a house", true, EnAr, default);
        Assert.Contains("sl=auto", fake.Urls.Single());
    }

    [Theory]
    [InlineData("en")]
    [InlineData("auto")]
    public async Task ReversesWhenTextIsAlreadyInTargetLanguage(string from)
    {
        var fake = new Fake(u => (HttpStatusCode.OK, u.Contains("tl=ar") ? Echo : Book));
        var s = new Settings { FromLang = from, TargetLang = "ar", ReverseLang = "en" };
        var r = await new Translator(new(fake)).TranslateAsync("كتاب", false, s, default);
        Assert.True(r!.IsReverse);
        Assert.Equal(("book", "en"), r.Speech);
    }

    [Fact]
    public async Task EchoIsNotATranslation()
    {
        var s = new Settings { FromLang = "en", TargetLang = "ar" };
        var r = await new Translator(new(new Fake(_ => (HttpStatusCode.OK, Echo)))).TranslateAsync("كتاب", false, s, default);
        Assert.False(r!.Succeeded);
    }

    [Fact]
    public async Task UsesSecondServiceWhenFirstFails()
    {
        var fake = new Fake(u => u.Contains("clients5") ? (HttpStatusCode.InternalServerError, "") : (HttpStatusCode.OK, House));
        Assert.True((await new Translator(new(fake)).TranslateAsync("house", false, EnAr, default))!.Succeeded);
        Assert.Equal(2, fake.Urls.Count);
    }

    [Fact]
    public async Task PausesWhenBothServicesRefuse()
    {
        var fake = new Fake(_ => (HttpStatusCode.TooManyRequests, ""));
        var t = new Translator(new(fake));
        await Assert.ThrowsAsync<TranslationException>(() => t.TranslateAsync("a", false, EnAr, default));
        Assert.Null(await t.TranslateAsync("b", false, EnAr, default));
        Assert.Equal(2, fake.Urls.Count); // no requests during the pause
    }

    [Fact]
    public async Task DoesNotPauseWhenOnlyFallbackRefuses()
    {
        var fake = new Fake(u => (u.Contains("clients5") ? HttpStatusCode.InternalServerError : HttpStatusCode.TooManyRequests, ""));
        var t = new Translator(new(fake));
        for (var i = 0; i < 2; i++)
            await Assert.ThrowsAsync<TranslationException>(() => t.TranslateAsync("a", false, EnAr, default));
        Assert.Equal(4, fake.Urls.Count);
    }
}

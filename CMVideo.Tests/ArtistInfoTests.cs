using System.Net;
using CMVideo.Core.Artists;
using CMVideo.Core.Library;
using Microsoft.Data.Sqlite;
using Xunit;

namespace CMVideo.Tests;

public sealed class ArtistInfoTests : IDisposable
{
    private const string Match = """{"artists":[{"id":"mbid","score":100}]}""";
    private readonly string _root = Directory.CreateTempSubdirectory("cmvideo-tests-").FullName;
    private readonly FakeWeb _web = new();
    private readonly ArtistInfoService _service;

    public ArtistInfoTests() => _service = new ArtistInfoService(
        new HttpClient(_web), new AppDatabase(Path.Combine(_root, "library.db")), TimeSpan.Zero);

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        Directory.Delete(_root, recursive: true);
    }

    private Task<ArtistPage?> Get() => _service.GetAsync("佐井好子", "en", TestContext.Current.CancellationToken);

    [Fact]
    public async Task Retries_when_busy_then_remembers_the_answer()
    {
        int calls = 0;
        _web.Handler = url => url.Contains("musicbrainz")
            ? ++calls < 3 ? (HttpStatusCode.ServiceUnavailable, "") : (HttpStatusCode.OK, Match)
            : (HttpStatusCode.OK, """{"artists":[{"idArtist":"1","strBiographyEN":"Bio","strArtistThumb":"http://img"}]}""");

        var page = await Get();
        Assert.Equal(("Bio", "http://img", "TheAudioDB"), (page!.Biography, page.ImageUrl, page.SourceName));

        _web.Handler = _ => throw new InvalidOperationException("should have used the saved page");
        Assert.Equal("Bio", (await Get())!.Biography);
    }

    [Fact]
    public async Task Falls_back_to_wikipedia()
    {
        _web.Handler = url => (HttpStatusCode.OK, url switch
        {
            _ when url.Contains("query=artist") => Match,
            _ when url.Contains("theaudiodb") => """{"artists":null}""",
            _ when url.Contains("musicbrainz") => """{"relations":[{"type":"wikidata","url":{"resource":"https://www.wikidata.org/wiki/Q1"}}]}""",
            _ when url.Contains("wikidata.org") => """{"entities":{"Q1":{"sitelinks":{"enwiki":{"title":"Yoshiko Sai"}}}}}""",
            _ => """{"query":{"pages":[{"extract":"From Wikipedia"}]}}"""
        });
        var page = await Get();
        Assert.Equal(("From Wikipedia", "Wikipedia", "https://en.wikipedia.org/wiki/Yoshiko%20Sai"),
            (page!.Biography, page.SourceName, page.SourceUrl));
    }

    [Fact]
    public async Task Weak_matches_are_rejected()
    {
        _web.Handler = _ => (HttpStatusCode.OK, """{"artists":[{"id":"mbid","score":60}]}""");
        Assert.Null((await Get())!.Biography);
    }

    [Fact]
    public async Task Being_offline_is_not_saved_as_an_answer()
    {
        _web.Handler = _ => throw new HttpRequestException("offline");
        Assert.Null(await Get());
        Assert.Null(_service.GetSaved("佐井好子"));
    }

    private sealed class FakeWeb : HttpMessageHandler
    {
        public Func<string, (HttpStatusCode, string)> Handler { get; set; } = _ => (HttpStatusCode.NotFound, "");

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancel)
        {
            var (status, body) = Handler(request.RequestUri!.AbsoluteUri);
            return Task.FromResult(new HttpResponseMessage(status) { Content = new StringContent(body) });
        }
    }
}

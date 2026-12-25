using System.Net;
using System.Text;
using Good.Family.Core;
using Microsoft.Extensions.Time.Testing;

namespace Good.Family.Core.Tests;

public class CatalogTests
{
    private const string Game = """{"id":"good-pixel","name":"Good Pixel","description":"Art.","status":"released"}""";

    private static byte[] Json(string games, int version = 1, int revision = 5, string extra = "") =>
        Encoding.UTF8.GetBytes($$"""{"schemaVersion":{{version}},"revision":{{revision}}{{extra}},"games":[{{games}}]}""");

    [Fact]
    public void Bundled_catalog_is_valid()
    {
        var catalog = CatalogParser.Bundled();
        Assert.Contains(catalog.Games, g => g is { Id: "good-pixel", Status: GameStatus.Released });
        Assert.Contains(catalog.Games, g => g is { Id: "good-draw", Status: GameStatus.Planned });
        Assert.DoesNotContain(catalog.Games, g => g.Id == "good-family");
        Assert.True(catalog.Revision >= 3);
        Assert.Contains(catalog.Games, g => g is { Id: "good-puzzles", Status: GameStatus.Planned, Description: "Sliding picture and numbered puzzles, and traditional jigsaw puzzles." });
        Assert.All(catalog.Games.Where(g => g.Id != "good-pixel"), g => Assert.Equal(GameStatus.Planned, g.Status));
    }

    public static TheoryData<string> Invalid => new()
    {
        "", "[]", "{", "null",
        Encoding.UTF8.GetString(Json("")),
        Encoding.UTF8.GetString(Json(Game, version: 2)),
        Encoding.UTF8.GetString(Json(Game, revision: 0)),
        Encoding.UTF8.GetString(Json(Game + "," + Game)),
        Encoding.UTF8.GetString(Json(Game, extra: ",\"tracking\":true")),
        Encoding.UTF8.GetString(Json(Game.Replace("good-pixel", "Good Pixel"))),
        Encoding.UTF8.GetString(Json(Game.Replace("released", "beta"))),
        Encoding.UTF8.GetString(Json(Game.Replace("\"Good Pixel\"", "\" \""))),
        Encoding.UTF8.GetString(Json(Game.Replace("}", ",\"links\":{\"ios\":\"http://example.com\"}}"))),
        Encoding.UTF8.GetString(Json(Game.Replace("}", ",\"links\":{\"ios\":\"nope\"}}"))),
    };

    [Theory]
    [MemberData(nameof(Invalid))]
    public void Invalid_catalogs_are_rejected(string json) =>
        Assert.Throws<CatalogFormatException>(() => CatalogParser.Parse(Encoding.UTF8.GetBytes(json)));

    [Fact]
    public void Oversized_catalog_is_rejected() =>
        Assert.Throws<CatalogFormatException>(() => CatalogParser.Parse(new byte[CatalogParser.MaxBytes + 1]));

    [Fact]
    public void Policies_for_unknown_games_stay_visible() =>
        Assert.Equal("old-game", CatalogRows.Build(CatalogParser.Bundled(), ["old-game", "good-pixel"])[^1].Id);

    [Fact]
    public async Task Refresh_runs_once_a_day_unless_forced_and_uses_the_etag()
    {
        var store = new FakeCatalogStore();
        var http = new FakeHandler(_ => Ok(Json(Game)));
        var time = new FakeTimeProvider(DateTimeOffset.Parse("2026-12-21T12:00:00Z"));
        using var service = new CatalogService(store, new HttpClient(http), time);

        Assert.True(await service.RefreshAsync(false, TestContext.Current.CancellationToken));
        Assert.False(await service.RefreshAsync(false, TestContext.Current.CancellationToken));
        Assert.Equal(5, (await service.GetAsync(TestContext.Current.CancellationToken)).Revision);

        http.Respond = r =>
        {
            Assert.Equal("\"v1\"", r.Headers.IfNoneMatch.Single().ToString());
            return new HttpResponseMessage(HttpStatusCode.NotModified);
        };
        Assert.True(await service.RefreshAsync(true, TestContext.Current.CancellationToken));
        time.Advance(TimeSpan.FromDays(1));
        Assert.True(await service.RefreshAsync(false, TestContext.Current.CancellationToken));
        Assert.Equal(3, http.Count);
        Assert.Equal(5, (await service.GetAsync(TestContext.Current.CancellationToken)).Revision);
        Assert.Null(store.State.LastError);
    }

    [Fact]
    public async Task Bad_downloads_keep_the_last_good_catalog_and_only_record_status()
    {
        var store = new FakeCatalogStore();
        var http = new FakeHandler(_ => Ok(Json(Game)));
        using var service = new CatalogService(store, new HttpClient(http), TimeProvider.System);
        await service.RefreshAsync(true, TestContext.Current.CancellationToken);
        var good = store.State;

        foreach (var respond in new Func<HttpRequestMessage, HttpResponseMessage>[]
        {
            _ => new HttpResponseMessage(HttpStatusCode.InternalServerError),
            _ => Ok(Encoding.UTF8.GetBytes("<html>")),
            _ => Ok(new byte[CatalogParser.MaxBytes + 10]),
            _ => Ok(Json(Game, revision: 1)),
            _ => throw new HttpRequestException("offline"),
        })
        {
            http.Respond = respond;
            await service.RefreshAsync(true, TestContext.Current.CancellationToken);
            Assert.NotNull(store.State.LastError);
            Assert.Equal((good.Json, good.ETag, good.LastSuccess), (store.State.Json, store.State.ETag, store.State.LastSuccess));
        }
    }

    [Fact]
    public async Task Damaged_cache_falls_back_to_the_bundle()
    {
        var store = new FakeCatalogStore { State = new CatalogState("{", null, null, null, null) };
        using var service = new CatalogService(store, new HttpClient(new FakeHandler(_ => Ok([]))), TimeProvider.System);
        Assert.Equal(CatalogParser.Bundled().Revision, (await service.GetAsync(TestContext.Current.CancellationToken)).Revision);
    }

    private static HttpResponseMessage Ok(byte[] body)
    {
        var response = new HttpResponseMessage(HttpStatusCode.OK) { Content = new ByteArrayContent(body) };
        response.Headers.TryAddWithoutValidation("ETag", "\"v1\"");
        return response;
    }

    private sealed class FakeHandler(Func<HttpRequestMessage, HttpResponseMessage> respond) : HttpMessageHandler
    {
        public Func<HttpRequestMessage, HttpResponseMessage> Respond { get; set; } = respond;

        public int Count { get; private set; }

        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Count++;
            return Task.FromResult(Respond(request));
        }
    }
}

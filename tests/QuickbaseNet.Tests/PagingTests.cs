using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class PagingTests
{
    [Fact]
    public async Task Advances_skip_by_records_received_on_short_pages()
    {
        // Asked for 100 per page, Quickbase sent 40 then 35 then the remaining 25.
        var handler = new FakeHandler()
            .RespondJson(Responses.Page(1, 40, 100, 0))
            .RespondJson(Responses.Page(41, 35, 100, 40))
            .RespondJson(Responses.Page(76, 25, 100, 75));
        var qb = TestClient.Create(handler);
        var query = new RecordQuery { From = "t", Options = new QueryOptions { Top = 100 } };

        var rids = new List<long>();
        await foreach (var record in qb.Records.QueryAllAsync(query, TestContext.Current.CancellationToken))
        {
            rids.Add(record.Rid!.Value);
        }

        Assert.Equal(Enumerable.Range(1, 100).Select(i => (long)i), rids);
        Assert.Equal([0, 40, 75], handler.Requests.Select(SkipOf));
        Assert.All(handler.Requests, r => Assert.Equal(100, TopOf(r)));
    }

    [Fact]
    public async Task Stops_on_empty_page_even_if_total_says_more()
    {
        var handler = new FakeHandler()
            .RespondJson(Responses.Page(1, 10, 50, 0))
            .RespondJson(Responses.Page(11, 0, 50, 10));
        var qb = TestClient.Create(handler);

        var count = 0;
        await foreach (var _ in qb.Records.QueryAllAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken))
        {
            count++;
        }

        Assert.Equal(10, count);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Starts_from_callers_skip()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(21, 5, 25, 20));
        var qb = TestClient.Create(handler);
        var query = new RecordQuery { From = "t", Options = new QueryOptions { Skip = 20 } };

        await foreach (var _ in qb.Records.QueryAllAsync(query, TestContext.Current.CancellationToken))
        {
        }

        Assert.Equal(20, SkipOf(Assert.Single(handler.Requests)));
    }

    [Fact]
    public async Task Single_request_when_everything_fits()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 3, 3, 0));
        var qb = TestClient.Create(handler);

        var list = await ToListAsync(qb.Records.QueryAllAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken));

        Assert.Equal(3, list.Count);
        Assert.Single(handler.Requests);
    }

    internal static async Task<List<T>> ToListAsync<T>(IAsyncEnumerable<T> source)
    {
        var list = new List<T>();
        await foreach (var item in source)
        {
            list.Add(item);
        }

        return list;
    }

    private static int SkipOf(CapturedRequest request) =>
        JsonDocument.Parse(request.Body!).RootElement.GetProperty("options").GetProperty("skip").GetInt32();

    private static int TopOf(CapturedRequest request) =>
        JsonDocument.Parse(request.Body!).RootElement.GetProperty("options").GetProperty("top").GetInt32();
}

using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class KeysetPagingTests
{
    [Fact]
    public async Task Pages_after_the_last_record_id_until_nothing_is_left()
    {
        // Quickbase caps pages by size, so the first page holds 3 of 7 and the second 3 of the remaining 4.
        var handler = new FakeHandler()
            .RespondJson(Responses.Page(1, 3, 7, 0))
            .RespondJson(Responses.Page(4, 3, 4, 0))
            .RespondJson(Responses.Page(7, 1, 1, 0));
        var qb = TestClient.Create(handler);

        var rids = await Collect(qb.Records.QueryAllByRecordIdAsync(
            new RecordQuery { From = "t", Select = [6], Where = Filter.Fid(7).Is("Open").Or(Filter.Fid(7).Is("Late")) },
            cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([1L, 2, 3, 4, 5, 6, 7], rids);
        Assert.Equal(3, handler.Requests.Count);

        using var first = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("({7.EX.'Open'}OR{7.EX.'Late'})AND{3.GT.'0'}", first.RootElement.GetProperty("where").GetString());
        Assert.Equal([6, 3], first.RootElement.GetProperty("select").EnumerateArray().Select(e => e.GetInt32()));
        Assert.Equal("""[{"fieldId":3,"order":"ASC"}]""", first.RootElement.GetProperty("sortBy").GetRawText());

        using var third = JsonDocument.Parse(handler.Requests[2].Body!);
        Assert.Equal("({7.EX.'Open'}OR{7.EX.'Late'})AND{3.GT.'6'}", third.RootElement.GetProperty("where").GetString());
    }

    [Fact]
    public async Task Stops_on_an_empty_page()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 2, 5, 0)).RespondJson(Responses.Page(3, 0, 0, 0));
        var qb = TestClient.Create(handler);

        var rids = await Collect(qb.Records.QueryAllByRecordIdAsync(new RecordQuery { From = "t" }, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Equal([1L, 2], rids);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Resumes_after_a_record_id_and_ignores_skip()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(501, 2, 2, 0));
        var qb = TestClient.Create(handler);

        await Collect(qb.Records.QueryAllByRecordIdAsync(
            new RecordQuery { From = "t", Options = new QueryOptions { Skip = 40, Top = 1000 } },
            afterRecordId: 500,
            TestContext.Current.CancellationToken));

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("{3.GT.'500'}", body.RootElement.GetProperty("where").GetString());
        var options = body.RootElement.GetProperty("options");
        Assert.Equal(1000, options.GetProperty("top").GetInt32());
        Assert.False(options.TryGetProperty("skip", out _));
    }

    [Fact]
    public async Task Refuses_a_custom_sort()
    {
        var qb = TestClient.Create(new FakeHandler());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            Collect(qb.Records.QueryAllByRecordIdAsync(new RecordQuery { From = "t", SortBy = [Sort.Desc(6)] }, cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Fails_clearly_when_record_id_is_missing()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[{"6":{"value":"x"}}],"fields":[],"metadata":{"totalRecords":1,"numRecords":1,"numFields":1,"skip":0}}""");
        var qb = TestClient.Create(handler);

        await Assert.ThrowsAsync<InvalidOperationException>(() =>
            Collect(qb.Records.QueryAllByRecordIdAsync(new RecordQuery { From = "t" }, cancellationToken: TestContext.Current.CancellationToken)));
    }

    [Fact]
    public async Task Maps_typed_records_and_selects_record_id()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 2, 2, 0));
        var qb = TestClient.Create(handler);

        var projects = new List<Mapping.Project>();
        await foreach (var project in qb.Records.QueryAllByRecordIdAsync<Mapping.Project>(new RecordQuery { From = "t" }, cancellationToken: TestContext.Current.CancellationToken))
        {
            projects.Add(project);
        }

        Assert.Equal(["Row 1", "Row 2"], projects.Select(p => p.Name));
        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Contains(3, body.RootElement.GetProperty("select").EnumerateArray().Select(e => e.GetInt32()));
    }

    private static async Task<List<long>> Collect(IAsyncEnumerable<Record> records)
    {
        var rids = new List<long>();
        await foreach (var record in records)
        {
            rids.Add(record.Rid!.Value);
        }

        return rids;
    }
}

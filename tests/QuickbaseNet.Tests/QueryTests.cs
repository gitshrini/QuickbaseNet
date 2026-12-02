using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class QueryTests
{
    [Fact]
    public async Task Posts_query_body_without_nulls()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 1, 1, 0));
        var qb = TestClient.Create(handler);

        await qb.Records.QueryAsync(
            new RecordQuery
            {
                From = "bqx7xre7m",
                Select = [3, 6, 7],
                Where = Filter.Fid(7).Is("Open"),
                SortBy = [Sort.Asc(6), Sort.Desc(3)],
                Options = new QueryOptions { Top = 50 },
            },
            TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/records/query", request.Uri.ToString());
        Assert.Equal(
            """{"from":"bqx7xre7m","select":[3,6,7],"where":"{7.EX.'Open'}","sortBy":[{"fieldId":6,"order":"ASC"},{"fieldId":3,"order":"DESC"}],"options":{"top":50}}""",
            Normalize(request.Body!));
    }

    [Fact]
    public async Task Sends_group_by_and_compare_option()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 0, 0, 0));
        var qb = TestClient.Create(handler);

        await qb.Records.QueryAsync(
            new RecordQuery
            {
                From = "t",
                GroupBy = [new GroupBy(6)],
                Options = new QueryOptions { Skip = 10, CompareWithAppLocalTime = true },
            },
            TestContext.Current.CancellationToken);

        using var body = JsonDocument.Parse(handler.Requests[0].Body!);
        Assert.Equal("equal-values", body.RootElement.GetProperty("groupBy")[0].GetProperty("grouping").GetString());
        Assert.Equal(10, body.RootElement.GetProperty("options").GetProperty("skip").GetInt32());
        Assert.True(body.RootElement.GetProperty("options").GetProperty("compareWithAppLocalTime").GetBoolean());
    }

    [Fact]
    public async Task Parses_page()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 2, 5, 0));
        var qb = TestClient.Create(handler);

        var page = await qb.Records.QueryAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);

        Assert.Equal(2, page.Records.Count);
        Assert.Equal(5, page.TotalRecords);
        Assert.True(page.HasMore);
        Assert.Equal("Row 2", page.Records[1].GetString(6));
        Assert.Equal(new ResultField(6, "Name", "text"), page.Fields[1]);
    }

    // System.Text.Json escapes quotes as \u0027. Quickbase reads either form, so compare decoded JSON.
    private static readonly JsonSerializerOptions s_relaxed = new() { Encoder = System.Text.Encodings.Web.JavaScriptEncoder.UnsafeRelaxedJsonEscaping };

    private static string Normalize(string json) => JsonSerializer.Serialize(JsonDocument.Parse(json).RootElement, s_relaxed);
}

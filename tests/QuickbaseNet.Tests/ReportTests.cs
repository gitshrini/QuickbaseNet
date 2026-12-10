namespace QuickbaseNet.Tests;

public sealed class ReportTests
{
    [Fact]
    public async Task Runs_report_with_paging_in_query_string()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 2, 2, 10));
        var qb = TestClient.Create(handler);

        var page = await qb.Reports.RunAsync("bqx7xre7m", "7", skip: 10, top: 50, TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/reports/7/run?tableId=bqx7xre7m&skip=10&top=50", request.Uri.ToString());
        Assert.Equal(2, page.Records.Count);
    }

    [Fact]
    public async Task Leaves_out_paging_when_not_given()
    {
        var handler = new FakeHandler().RespondJson(Responses.Page(1, 1, 1, 0));
        var qb = TestClient.Create(handler);

        await qb.Reports.RunAsync("t", "7", cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/reports/7/run?tableId=t", handler.Requests[0].Uri.ToString());
    }

    [Fact]
    public async Task Run_all_follows_short_pages()
    {
        var handler = new FakeHandler()
            .RespondJson(Responses.Page(1, 3, 7, 0))
            .RespondJson(Responses.Page(4, 4, 7, 3));
        var qb = TestClient.Create(handler);

        var records = await PagingTests.ToListAsync(qb.Reports.RunAllAsync("t", "7", pageSize: 5, TestContext.Current.CancellationToken));

        Assert.Equal(7, records.Count);
        Assert.EndsWith("skip=3&top=5", handler.Requests[1].Uri.Query, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Lists_reports_for_a_table()
    {
        var handler = new FakeHandler().RespondJson(
            """[{"id":"7","name":"Open","type":"table","description":"Open items"},{"id":"8","name":"By status","type":"summary"}]""");
        var qb = TestClient.Create(handler);

        var reports = await qb.Reports.ListAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/reports?tableId=bqx7xre7m", handler.Requests[0].Uri.ToString());
        Assert.Equal(2, reports.Count);
        Assert.Equal("7", reports[0].Id);
        Assert.Equal("Open", reports[0].Name);
        Assert.Equal("table", reports[0].Type);
    }

    [Fact]
    public async Task Gets_report_metadata_by_id()
    {
        var handler = new FakeHandler().RespondJson(
            """{"id":"7","name":"Open","type":"table","description":"Open items"}""");
        var qb = TestClient.Create(handler);

        var report = await qb.Reports.GetAsync("bqx7xre7m", "7", TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/reports/7?tableId=bqx7xre7m", handler.Requests[0].Uri.ToString());
        Assert.Equal("7", report.Id);
        Assert.Equal("Open", report.Name);
        Assert.Equal("table", report.Type);
        Assert.Equal("Open items", report.Description);
    }
}

using System.Net;

namespace QuickbaseNet.Tests;

public sealed class ErrorTests
{
    [Fact]
    public async Task Maps_quickbase_error_body()
    {
        var handler = new FakeHandler().Respond(
            HttpStatusCode.BadRequest,
            """{"message":"Bad Request","description":"Field 99 does not exist."}""",
            r => r.Headers.Add("QB-API-RAY", "7f3a9c-SJC"));
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal("Bad Request", ex.QuickbaseMessage);
        Assert.Equal("Field 99 does not exist.", ex.Description);
        Assert.Equal("7f3a9c-SJC", ex.RequestId);
        Assert.Contains("Field 99 does not exist.", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Html_error_body_keeps_raw_text()
    {
        const string Html = "<html><body>502 Bad Gateway</body></html>";
        var handler = new FakeHandler().Respond(HttpStatusCode.BadGateway, Html);
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.BadGateway, ex.StatusCode);
        Assert.Equal("Bad Gateway", ex.QuickbaseMessage);
        Assert.Null(ex.Description);
        Assert.Equal(Html, ex.ResponseBody);
        Assert.Null(ex.RequestId);
    }

    [Fact]
    public async Task Empty_error_body_still_maps()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.Unauthorized, "");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => qb.Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.Unauthorized, ex.StatusCode);
        Assert.Equal("Quickbase returned 401: Unauthorized.", ex.Message);
    }

    [Fact]
    public async Task Get_field_not_found_throws()
    {
        var handler = new FakeHandler().Respond(
            HttpStatusCode.NotFound,
            """{"message":"Not Found","description":"Field not found."}""");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<QuickbaseException>(
            () => qb.Fields.GetAsync("bqx7xre7m", 999, TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.NotFound, ex.StatusCode);
    }
}

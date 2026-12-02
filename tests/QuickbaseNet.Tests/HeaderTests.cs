namespace QuickbaseNet.Tests;

public sealed class HeaderTests
{
    private const string AppJson = """{"id":"bqx7xre7m","name":"Projects"}""";

    [Fact]
    public async Task Sends_realm_user_token_and_user_agent()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var qb = TestClient.Create(handler);

        await qb.Apps.GetAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("acme.quickbase.com", request.Headers["QB-Realm-Hostname"]);
        Assert.Equal("QB-USER-TOKEN b1234_abc", request.Headers["Authorization"]);
        Assert.StartsWith("QuickbaseNet/", request.Headers["User-Agent"], StringComparison.Ordinal);
        Assert.Equal("https://api.quickbase.com/v1/apps/bqx7xre7m", request.Uri.ToString());
    }

    [Fact]
    public async Task Full_hostname_is_used_as_is()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var qb = TestClient.Create(handler, o => o.Realm = "acme.quickbase.com");

        await qb.Apps.GetAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("acme.quickbase.com", handler.Requests[0].Headers["QB-Realm-Hostname"]);
    }

    [Fact]
    public async Task Temp_token_uses_its_own_scheme()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var qb = TestClient.Create(handler, o => (o.UserToken, o.TempToken) = (null, "temp_123"));

        await qb.Apps.GetAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("QB-TEMP-TOKEN temp_123", handler.Requests[0].Headers["Authorization"]);
    }

    [Fact]
    public async Task Token_source_is_called_for_every_request()
    {
        var calls = 0;
        var handler = new FakeHandler().RespondJson(AppJson).RespondJson(AppJson);
        var qb = TestClient.Create(handler, o =>
        {
            o.UserToken = null;
            o.TokenSource = _ => new ValueTask<QuickbaseToken>(QuickbaseToken.User("rotated_" + ++calls));
        });

        await qb.Apps.GetAsync("a", TestContext.Current.CancellationToken);
        await qb.Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal("QB-USER-TOKEN rotated_1", handler.Requests[0].Headers["Authorization"]);
        Assert.Equal("QB-USER-TOKEN rotated_2", handler.Requests[1].Headers["Authorization"]);
    }

    [Fact]
    public async Task App_user_agent_goes_first()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var qb = TestClient.Create(handler, o => o.UserAgent = "InvoiceSync/2.1");

        await qb.Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.StartsWith("InvoiceSync/2.1 QuickbaseNet/", handler.Requests[0].Headers["User-Agent"], StringComparison.Ordinal);
    }

    [Fact]
    public async Task Passed_in_http_client_is_left_untouched()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        using var http = new HttpClient(handler);
        var qb = new QuickbaseClient(http, new QuickbaseOptions { Realm = "acme", UserToken = "t" });

        await qb.Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.Empty(http.DefaultRequestHeaders);
        Assert.Null(http.BaseAddress);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("user", "temp")]
    public void Requires_exactly_one_token(string? user, string? temp)
    {
        var options = new QuickbaseOptions { Realm = "acme", UserToken = user, TempToken = temp };

        Assert.Throws<ArgumentException>(() => new QuickbaseClient(options));
    }

    [Fact]
    public void Requires_realm()
    {
        Assert.Throws<ArgumentException>(() => new QuickbaseClient(new QuickbaseOptions { UserToken = "t" }));
    }

    [Fact]
    public void Token_text_never_shows_in_to_string()
    {
        Assert.Equal("User token", QuickbaseToken.User("secret").ToString());
    }
}

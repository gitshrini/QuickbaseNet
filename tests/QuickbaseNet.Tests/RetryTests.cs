using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Time.Testing;

namespace QuickbaseNet.Tests;

public sealed class RetryTests : IDisposable
{
    private readonly FakeTimeProvider _time = new(new DateTimeOffset(2025, 6, 1, 12, 0, 0, TimeSpan.Zero));
    private readonly FakeHandler _inner = new();

    [Fact]
    public async Task Waits_for_retry_after_seconds()
    {
        _inner.Respond((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(5)))
              .RespondJson("{}");
        using var http = CreateClient();

        var send = http.GetAsync("https://api.quickbase.com/v1/apps/a", TestContext.Current.CancellationToken);
        await WaitForRequestsAsync(1);

        _time.Advance(TimeSpan.FromSeconds(4.9));
        await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Single(_inner.Requests);

        _time.Advance(TimeSpan.FromSeconds(0.1));
        using var response = await send;

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(2, _inner.Requests.Count);
    }

    [Fact]
    public void Retry_after_date_counts_from_now()
    {
        var handler = CreateHandler();

        Assert.Equal(TimeSpan.FromSeconds(8), handler.GetDelay(WithRetryAfter(new RetryConditionHeaderValue(_time.GetUtcNow().AddSeconds(8))), attempt: 1));
        Assert.Equal(TimeSpan.Zero, handler.GetDelay(WithRetryAfter(new RetryConditionHeaderValue(_time.GetUtcNow().AddSeconds(-3))), attempt: 1));
    }

    [Fact]
    public void Retry_after_is_capped_at_max_delay()
    {
        var handler = CreateHandler(new RetryOptions { MaxDelay = TimeSpan.FromSeconds(30) });

        Assert.Equal(TimeSpan.FromSeconds(30), handler.GetDelay(WithRetryAfter(new RetryConditionHeaderValue(TimeSpan.FromHours(1))), attempt: 1));
    }

    [Theory]
    [InlineData(0.0, 1, 500)]
    [InlineData(1.0, 1, 1000)]
    [InlineData(0.0, 2, 1000)]
    [InlineData(1.0, 3, 4000)]
    [InlineData(0.5, 3, 3000)]
    [InlineData(1.0, 10, 30000)]
    public void Backoff_doubles_with_jitter_in_upper_half(double jitter, int attempt, int expectedMs)
    {
        var handler = CreateHandler();
        handler.Jitter = () => jitter;

        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), handler.GetDelay(new HttpResponseMessage(HttpStatusCode.BadGateway), attempt));
    }

    [Fact]
    public async Task Backs_off_between_attempts_then_succeeds()
    {
        _inner.Respond(HttpStatusCode.BadGateway, "<html/>")
              .Respond(HttpStatusCode.GatewayTimeout, "")
              .RespondJson("{}");
        using var http = CreateClient(jitter: 1.0);

        var send = http.GetAsync("https://api.quickbase.com/v1/apps/a", TestContext.Current.CancellationToken);

        await WaitForRequestsAsync(1);
        _time.Advance(TimeSpan.FromMilliseconds(999));
        await Task.Delay(20, TestContext.Current.CancellationToken);
        Assert.Single(_inner.Requests);
        _time.Advance(TimeSpan.FromMilliseconds(1));

        await WaitForRequestsAsync(2);
        _time.Advance(TimeSpan.FromSeconds(2));

        using var response = await send;
        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.Equal(3, _inner.Requests.Count);
    }

    [Fact]
    public async Task Gives_up_after_max_retries()
    {
        for (var i = 0; i < 3; i++)
        {
            _inner.Respond(HttpStatusCode.ServiceUnavailable, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero));
        }

        using var http = CreateClient(options: new RetryOptions { MaxRetries = 2 });

        using var response = await http.GetAsync("https://api.quickbase.com/v1/apps/a", TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.ServiceUnavailable, response.StatusCode);
        Assert.Equal(3, _inner.Requests.Count);
    }

    [Theory]
    [InlineData(HttpStatusCode.BadRequest)]
    [InlineData(HttpStatusCode.Unauthorized)]
    [InlineData(HttpStatusCode.InternalServerError)]
    public async Task Does_not_retry_other_errors(HttpStatusCode status)
    {
        _inner.Respond(status, "{}");
        using var http = CreateClient();

        using var response = await http.GetAsync("https://api.quickbase.com/v1/apps/a", TestContext.Current.CancellationToken);

        Assert.Equal(status, response.StatusCode);
        Assert.Single(_inner.Requests);
    }

    [Fact]
    public async Task Resends_the_same_body()
    {
        _inner.Respond((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero))
              .RespondJson("{}");
        using var http = CreateClient();
        using var content = new StreamContent(new MemoryStream("""{"from":"t"}"""u8.ToArray()));

        using var response = await http.PostAsync("https://api.quickbase.com/v1/records/query", content, TestContext.Current.CancellationToken);

        Assert.Equal(HttpStatusCode.OK, response.StatusCode);
        Assert.All(_inner.Requests, r => Assert.Equal("""{"from":"t"}""", r.Body));
    }

    [Fact]
    public async Task Cancellation_stops_the_wait()
    {
        _inner.Respond((HttpStatusCode)429, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.FromSeconds(30)));
        using var http = CreateClient();
        using var cts = new CancellationTokenSource();

        var send = http.GetAsync("https://api.quickbase.com/v1/apps/a", cts.Token);
        await WaitForRequestsAsync(1);
        await cts.CancelAsync();

        await Assert.ThrowsAnyAsync<OperationCanceledException>(() => send);
        Assert.Single(_inner.Requests);
    }

    public void Dispose() => _inner.Dispose();

    private RetryHandler CreateHandler(RetryOptions? options = null) =>
        new(options ?? new RetryOptions(), _time) { InnerHandler = _inner };

    private HttpClient CreateClient(RetryOptions? options = null, double? jitter = null)
    {
        var handler = CreateHandler(options);
        if (jitter is { } fixedJitter)
        {
            handler.Jitter = () => fixedJitter;
        }

        return new HttpClient(handler);
    }

    private static HttpResponseMessage WithRetryAfter(RetryConditionHeaderValue value)
    {
        var response = new HttpResponseMessage((HttpStatusCode)429);
        response.Headers.RetryAfter = value;
        return response;
    }

    private async Task WaitForRequestsAsync(int count)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
        while (_inner.Requests.Count < count)
        {
            await Task.Delay(5, timeout.Token);
        }

        // Let the handler reach its Task.Delay before the clock moves.
        await Task.Delay(20, timeout.Token);
    }
}

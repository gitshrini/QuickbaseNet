using System.Text;
using Microsoft.Extensions.Time.Testing;

namespace QuickbaseNet.Tests;

public sealed class LargeWriteTests
{
    private const string Ok = """{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":0}}""";

    [Fact]
    public async Task Splits_batches_by_size_before_row_count()
    {
        var handler = new FakeHandler();
        for (var i = 0; i < 5; i++)
        {
            handler.RespondJson(i == 2
                ? """{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":2,"lineErrors":{"1":["Bad"]}}}"""
                : Ok);
        }

        var qb = TestClient.Create(handler);
        var rows = Enumerable.Range(1, 10).Select(i => new RecordData { [6] = new string('x', 100) + i }).ToList();

        // Each row is about 120 bytes as JSON, so 1,024 bytes of envelope plus 250 holds two rows.
        var result = await qb.Records.UpsertAsync("t", rows, new UpsertOptions { MaxRequestBytes = 1024 + 250 }, TestContext.Current.CancellationToken);

        Assert.Equal(5, handler.Requests.Count);
        Assert.All(handler.Requests, r => Assert.True(Encoding.UTF8.GetByteCount(r.Body!) <= 1024 + 250));
        Assert.Equal(["Bad"], result.LineErrors[5]);
    }

    [Fact]
    public async Task Row_too_large_for_one_request_saves_earlier_rows_then_stops()
    {
        var handler = new FakeHandler().RespondJson("""{"data":[],"metadata":{"createdRecordIds":[1],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);
        RecordData[] rows = [new() { [6] = "small" }, new() { [6] = new string('x', 5000) }, new() { [6] = "never sent" }];

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", rows, new UpsertOptions { MaxRequestBytes = 2048 }, TestContext.Current.CancellationToken));

        Assert.Single(handler.Requests);
        Assert.Equal([1L], ex.Completed.CreatedRecordIds);
        Assert.Equal(1, ex.FailedRowIndex);
        Assert.Equal(1, ex.FailedRowCount);
        Assert.False(ex.OutcomeUnknown);
        Assert.Contains("Row 2 is", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public async Task Largest_allowed_file_fits_under_the_default_request_limit()
    {
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Files.UploadAsync("t", 12, 8, "max.bin", new byte[FilesClient.MaxFileSize], TestContext.Current.CancellationToken);

        var body = Assert.Single(handler.Requests).Body!;
        Assert.True(body.Length < 24_000_000, $"Body is {body.Length} bytes.");
    }

    [Fact]
    public async Task Files_over_the_limit_are_refused_before_sending()
    {
        var handler = new FakeHandler();
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<ArgumentException>(() =>
            qb.Files.UploadAsync("t", 12, 8, "video.mp4", new byte[FilesClient.MaxFileSize + 1], TestContext.Current.CancellationToken));

        Assert.Contains("video.mp4", ex.Message, StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Unseekable_streams_over_the_limit_stop_reading_early()
    {
        var handler = new FakeHandler();
        var qb = TestClient.Create(handler);
        using var source = new ForwardOnlyStream(new MemoryStream(new byte[FilesClient.MaxFileSize + 100_000]));

        await Assert.ThrowsAsync<ArgumentException>(() =>
            qb.Files.UploadAsync("t", 12, 8, "big.bin", source, TestContext.Current.CancellationToken));

        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Paces_requests_per_token_across_clients()
    {
        var time = new FakeTimeProvider();
        var handler = new FakeHandler();
        for (var i = 0; i < 3; i++)
        {
            handler.RespondJson(Responses.Page(1, 1, 1, 0));
        }

        var options = new QuickbaseOptions { Realm = "acme", UserToken = "b_pacing_" + Guid.NewGuid().ToString("N"), MaxRequestsPerTenSeconds = 2 };
        var first = new QuickbaseClient(new HttpClient(handler), options, timeProvider: time);
        var second = new QuickbaseClient(new HttpClient(handler), options, timeProvider: time);
        var query = new RecordQuery { From = "t" };

        await first.Records.QueryAsync(query, TestContext.Current.CancellationToken);
        time.Advance(TimeSpan.FromSeconds(4));
        await second.Records.QueryAsync(query, TestContext.Current.CancellationToken);

        var third = first.Records.QueryAsync(query, TestContext.Current.CancellationToken);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(2, handler.Requests.Count);

        // The first request leaves the window ten seconds after it started.
        time.Advance(TimeSpan.FromSeconds(6));
        await third;
        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Pacing_can_be_turned_off()
    {
        var handler = new FakeHandler();
        for (var i = 0; i < 5; i++)
        {
            handler.RespondJson(Responses.Page(1, 1, 1, 0));
        }

        var qb = new QuickbaseClient(
            new HttpClient(handler),
            new QuickbaseOptions { Realm = "acme", UserToken = "b_off_" + Guid.NewGuid().ToString("N"), MaxRequestsPerTenSeconds = 0 },
            timeProvider: new FakeTimeProvider());

        for (var i = 0; i < 5; i++)
        {
            await qb.Records.QueryAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);
        }

        Assert.Equal(5, handler.Requests.Count);
    }

    [Fact]
    public void Negative_pacing_is_rejected()
    {
        Assert.Throws<ArgumentException>(() =>
            new QuickbaseClient(new QuickbaseOptions { Realm = "acme", UserToken = "b", MaxRequestsPerTenSeconds = -1 }));
    }

    [Fact]
    public async Task Dropped_connections_are_retried_for_reads()
    {
        var (qb, handler) = CreateRetryingClient(h => h.Throw(new HttpRequestException("Connection reset by peer")).RespondJson(Responses.Page(1, 1, 1, 0)));

        var page = await qb.Records.QueryAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);

        Assert.Single(page.Records);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Dropped_connections_are_not_retried_for_creates_without_a_merge_field()
    {
        var (qb, handler) = CreateRetryingClient(h => h.Throw(new HttpRequestException("Connection reset by peer")));

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", [new RecordData { [6] = "New" }], cancellationToken: TestContext.Current.CancellationToken));

        Assert.Single(handler.Requests);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Dropped_connections_give_up_after_max_retries()
    {
        var (qb, handler) = CreateRetryingClient(h =>
        {
            for (var i = 0; i < 4; i++)
            {
                h.Throw(new HttpRequestException("Name or service not known"));
            }
        });

        await Assert.ThrowsAsync<HttpRequestException>(() => qb.Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.Equal(4, handler.Requests.Count);
    }

    private static (QuickbaseClient Client, FakeHandler Handler) CreateRetryingClient(Action<FakeHandler> responses)
    {
        var handler = new FakeHandler();
        responses(handler);

        // A zero base delay keeps the backoff from waiting on the fake clock.
        var retry = new RetryHandler(new RetryOptions { MaxRetries = 3, BaseDelay = TimeSpan.Zero }, new FakeTimeProvider()) { InnerHandler = handler };
        var client = new QuickbaseClient(new HttpClient(retry), new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc", MaxRequestsPerTenSeconds = 0 });
        return (client, handler);
    }

    private sealed class ForwardOnlyStream(Stream inner) : Stream
    {
        public override bool CanRead => true;

        public override bool CanSeek => false;

        public override bool CanWrite => false;

        public override long Length => throw new NotSupportedException();

        public override long Position { get => throw new NotSupportedException(); set => throw new NotSupportedException(); }

        public override int Read(byte[] buffer, int offset, int count) => inner.Read(buffer, offset, count);

        public override void Flush()
        {
        }

        public override long Seek(long offset, SeekOrigin origin) => throw new NotSupportedException();

        public override void SetLength(long value) => throw new NotSupportedException();

        public override void Write(byte[] buffer, int offset, int count) => throw new NotSupportedException();

        protected override void Dispose(bool disposing)
        {
            if (disposing)
            {
                inner.Dispose();
            }

            base.Dispose(disposing);
        }
    }
}

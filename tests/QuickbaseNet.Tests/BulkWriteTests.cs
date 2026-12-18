using System.Collections.Concurrent;
using System.Net;
using System.Text;
using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class BulkWriteTests
{
    [Fact]
    public async Task Streams_rows_from_an_async_source()
    {
        var handler = new FakeHandler()
            .RespondJson(Created(1000, 1))
            .RespondJson(Created(1000, 1001, ""","lineErrors":{"3":["Bad"]}"""))
            .RespondJson(Created(500, 2001));
        var qb = TestClient.Create(handler);

        var result = await qb.Records.UpsertAsync("t", Rows(2500), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal(2500, result.CreatedRecordIds.Count);
        Assert.Equal(["Bad"], result.LineErrors[1003]);
    }

    [Fact]
    public async Task Reports_a_checkpoint_after_each_saved_batch()
    {
        var handler = new FakeHandler().RespondJson(Created(2, 1)).RespondJson(Created(2, 3)).RespondJson(Created(1, 5));
        var qb = TestClient.Create(handler);
        var checkpoints = new List<UpsertCheckpoint>();

        await qb.Records.UpsertAsync(
            "t",
            Rows(5),
            new UpsertOptions { BatchSize = 2, OnBatchSaved = (c, _) => { checkpoints.Add(c); return Task.CompletedTask; } },
            TestContext.Current.CancellationToken);

        Assert.Equal([2, 4, 5], checkpoints.Select(c => c.NextRow));
        Assert.Equal([0, 2, 4], checkpoints.Select(c => c.BatchStartRow));
        Assert.Equal([5L], checkpoints[2].Batch.CreatedRecordIds);
    }

    [Fact]
    public async Task Resumes_from_a_checkpoint_with_row_numbers_against_the_full_input()
    {
        var handler = new FakeHandler().RespondJson(Created(1, 9, ""","lineErrors":{"2":["Bad"]}"""));
        var qb = TestClient.Create(handler);

        var result = await qb.Records.UpsertAsync("t", Rows(5), new UpsertOptions { StartAtRow = 3 }, TestContext.Current.CancellationToken);

        using var body = JsonDocument.Parse(Assert.Single(handler.Requests).Body!);
        Assert.Equal(["Row 4", "Row 5"], body.RootElement.GetProperty("data").EnumerateArray().Select(r => r.GetProperty("6").GetProperty("value").GetString()));
        Assert.Equal(["Bad"], result.LineErrors[5]);
    }

    [Fact]
    public async Task Failure_after_a_resume_reports_the_input_index()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.BadRequest, "{}");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", Rows(5), new UpsertOptions { StartAtRow = 3 }, TestContext.Current.CancellationToken));

        Assert.Equal(3, ex.FailedRowIndex);
        Assert.Equal(2, ex.FailedRowCount);
    }

    [Fact]
    public async Task Parallel_batches_need_a_merge_field()
    {
        var qb = TestClient.Create(new FakeHandler());

        await Assert.ThrowsAsync<ArgumentException>(() =>
            qb.Records.UpsertAsync("t", Rows(5), new UpsertOptions { MaxParallelBatches = 2 }, TestContext.Current.CancellationToken));
    }

    [Fact]
    public async Task Parallel_batches_report_checkpoints_in_input_order()
    {
        var handler = new GatedHandler();
        var qb = Client(handler);
        var checkpoints = new List<int>();
        var options = new UpsertOptions
        {
            MergeFieldId = 6,
            BatchSize = 1,
            MaxParallelBatches = 2,
            OnBatchSaved = (c, _) => { checkpoints.Add(c.NextRow); return Task.CompletedTask; },
        };

        var run = qb.Records.UpsertAsync("t", Rows(3), options, TestContext.Current.CancellationToken);

        await handler.WaitForRequestsAsync(2);

        // Batch 2 frees a slot for batch 3, but its checkpoint waits for batch 1.
        handler.Complete(1, Created(1, 102));
        await handler.WaitForRequestsAsync(3);
        Assert.Empty(checkpoints);

        handler.Complete(0, Created(1, 101));
        for (var i = 0; i < 200 && checkpoints.Count < 2; i++)
        {
            await Task.Delay(10, TestContext.Current.CancellationToken);
        }

        Assert.Equal([1, 2], checkpoints);

        handler.Complete(2, Created(1, 103));
        var result = await run;

        Assert.Equal([1, 2, 3], checkpoints);
        Assert.Equal([101L, 102L, 103L], result.CreatedRecordIds);
        Assert.Equal(2, handler.MaxConcurrent);
    }

    [Fact]
    public async Task A_slow_batch_limits_how_far_later_batches_run_ahead()
    {
        var handler = new GatedHandler();
        var qb = Client(handler);
        var options = new UpsertOptions { MergeFieldId = 6, BatchSize = 1, MaxParallelBatches = 2 };

        var run = qb.Records.UpsertAsync("t", Rows(8), options, TestContext.Current.CancellationToken);

        // Batch 1 stalls; batches 2-4 finish, which fills the window of 2 x MaxParallelBatches.
        for (var i = 1; i <= 3; i++)
        {
            await handler.WaitForRequestsAsync(i + 1);
            handler.Complete(i, Created(1, 100 + i));
        }

        await Task.Delay(50, TestContext.Current.CancellationToken);
        Assert.Equal(4, handler.Started);

        handler.Complete(0, Created(1, 100));
        for (var i = 4; i < 8; i++)
        {
            for (var wait = 0; wait < 200 && handler.Started <= i; wait++)
            {
                await Task.Delay(10, TestContext.Current.CancellationToken);
            }

            handler.Complete(i, Created(1, 100 + i));
        }

        var result = await run;
        Assert.Equal(8, result.CreatedRecordIds.Count);
    }

    [Fact]
    public async Task Parallel_failure_keeps_later_saved_batches_but_resumes_from_the_failure()
    {
        var handler = new GatedHandler();
        var qb = Client(handler);
        var checkpoints = new List<int>();
        var options = new UpsertOptions
        {
            MergeFieldId = 6,
            BatchSize = 2,
            MaxParallelBatches = 2,
            OnBatchSaved = (c, _) => { checkpoints.Add(c.NextRow); return Task.CompletedTask; },
        };

        var run = qb.Records.UpsertAsync("t", Rows(6), options, TestContext.Current.CancellationToken);

        await handler.WaitForRequestsAsync(2);

        // Fail batch 1 while batch 2 is in flight so batch 3 never starts.
        handler.Fail(0, HttpStatusCode.BadRequest);
        await Task.Delay(50, TestContext.Current.CancellationToken);
        handler.Complete(1, Created(2, 3));
        var ex = await Assert.ThrowsAsync<UpsertException>(() => run);

        Assert.Equal(0, ex.FailedRowIndex);
        Assert.Equal(2, ex.FailedRowCount);
        Assert.Equal([3L, 4L], ex.Completed.CreatedRecordIds);
        Assert.Empty(checkpoints);
        Assert.Equal(2, handler.Started);
    }

    [Fact]
    public async Task A_failing_checkpoint_stops_the_run()
    {
        var handler = new FakeHandler().RespondJson(Created(2, 1));
        var qb = TestClient.Create(handler);
        var options = new UpsertOptions { BatchSize = 2, OnBatchSaved = (_, _) => throw new IOException("Disk full") };

        await Assert.ThrowsAsync<IOException>(() => qb.Records.UpsertAsync("t", Rows(5), options, TestContext.Current.CancellationToken));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Typed_objects_stream_too()
    {
        var handler = new FakeHandler().RespondJson(Created(2, 1));
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync("t", Projects(), cancellationToken: TestContext.Current.CancellationToken);

        Assert.Contains("\"Bridge\"", handler.Requests[0].Body, StringComparison.Ordinal);
    }

    private static async IAsyncEnumerable<RecordData> Rows(int count)
    {
        for (var i = 1; i <= count; i++)
        {
            await Task.Yield();
            yield return new RecordData { [6] = $"Row {i}" };
        }
    }

    private static async IAsyncEnumerable<Mapping.Project> Projects()
    {
        await Task.Yield();
        yield return new Mapping.Project { Name = "Bridge" };
        yield return new Mapping.Project { Name = "Depot" };
    }

    private static string Created(int count, long firstId, string extra = "") =>
        $$$"""{"data":[],"metadata":{"createdRecordIds":[{{{string.Join(",", Enumerable.Range(0, count).Select(i => firstId + i))}}}],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":{{{count}}}{{{extra}}}}}""";

    private static QuickbaseClient Client(HttpMessageHandler handler) =>
        new(new HttpClient(handler), new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc", MaxRequestsPerTenSeconds = 0 });

    // Holds each request until the test answers it.
    private sealed class GatedHandler : HttpMessageHandler
    {
        private readonly ConcurrentDictionary<int, TaskCompletionSource<HttpResponseMessage>> _pending = new();
        private int _started;
        private int _running;
        private int _maxConcurrent;

        public int Started => Volatile.Read(ref _started);

        public int MaxConcurrent => Volatile.Read(ref _maxConcurrent);

        public void Complete(int request, string body) =>
            Gate(request).SetResult(new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(body, Encoding.UTF8, "application/json") });

        public void Fail(int request, HttpStatusCode status) =>
            Gate(request).SetResult(new HttpResponseMessage(status) { Content = new StringContent("{}", Encoding.UTF8, "application/json") });

        public async Task WaitForRequestsAsync(int count)
        {
            for (var i = 0; i < 200 && Started < count; i++)
            {
                await Task.Delay(10);
            }

            Assert.Equal(count, Started);
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            var index = Interlocked.Increment(ref _started) - 1;
            var running = Interlocked.Increment(ref _running);
            InterlockedMax(ref _maxConcurrent, running);
            try
            {
                return await Gate(index).Task.WaitAsync(cancellationToken);
            }
            finally
            {
                Interlocked.Decrement(ref _running);
            }
        }

        private static void InterlockedMax(ref int target, int value)
        {
            int current;
            while ((current = Volatile.Read(ref target)) < value && Interlocked.CompareExchange(ref target, value, current) != current)
            {
            }
        }

        private TaskCompletionSource<HttpResponseMessage> Gate(int request) =>
            _pending.GetOrAdd(request, _ => new TaskCompletionSource<HttpResponseMessage>(TaskCreationOptions.RunContinuationsAsynchronously));
    }
}

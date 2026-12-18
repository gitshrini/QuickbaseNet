using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Time.Testing;

namespace QuickbaseNet.Tests;

public sealed class UpsertFailureTests
{
    private const string Created1And2 = """{"data":[],"metadata":{"createdRecordIds":[1,2],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":2}}""";
    private const string Ok = """{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""";

    private static readonly RecordData[] s_fiveNewRows = [.. Enumerable.Range(1, 5).Select(i => new RecordData { [6] = $"Row {i}" })];

    [Fact]
    public async Task Rejected_batch_keeps_earlier_results_and_the_resume_point()
    {
        var handler = new FakeHandler()
            .RespondJson(Created1And2)
            .Respond(HttpStatusCode.BadRequest, """{"message":"Bad Request","description":"Field 6 is required."}""", r => r.Headers.Add("QB-API-RAY", "ray-2"));
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, new UpsertOptions { BatchSize = 2 }, TestContext.Current.CancellationToken));

        Assert.Equal([1L, 2L], ex.Completed.CreatedRecordIds);
        Assert.Equal(2, ex.FailedRowIndex);
        Assert.Equal(2, ex.FailedRowCount);
        Assert.False(ex.OutcomeUnknown);
        Assert.Equal(HttpStatusCode.BadRequest, ex.StatusCode);
        Assert.Equal("Field 6 is required.", ex.Description);
        Assert.Equal("ray-2", ex.RequestId);
        Assert.IsType<QuickbaseException>(ex.InnerException);
        Assert.Contains("rows 3 to 4", ex.Message, StringComparison.Ordinal);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Existing_catch_blocks_for_quickbase_exception_still_work()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.Unauthorized, """{"message":"Unauthorized"}""");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAnyAsync<QuickbaseException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, cancellationToken: TestContext.Current.CancellationToken));

        var upsert = Assert.IsType<UpsertException>(ex);
        Assert.Equal(0, upsert.FailedRowIndex);
        Assert.Equal(5, upsert.FailedRowCount);
        Assert.Empty(upsert.Completed.CreatedRecordIds);
    }

    [Fact]
    public async Task Connection_failure_marks_the_outcome_unknown()
    {
        var handler = new FakeHandler()
            .RespondJson(Created1And2)
            .Throw(new HttpRequestException("Connection reset by peer"));
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, new UpsertOptions { BatchSize = 2 }, TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Null(ex.StatusCode);
        Assert.Equal([1L, 2L], ex.Completed.CreatedRecordIds);
        Assert.IsType<HttpRequestException>(ex.InnerException);
    }

    [Fact]
    public async Task Gateway_error_marks_the_outcome_unknown()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.GatewayTimeout, "<html>504</html>");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, cancellationToken: TestContext.Current.CancellationToken));

        Assert.True(ex.OutcomeUnknown);
        Assert.Equal(HttpStatusCode.GatewayTimeout, ex.StatusCode);
    }

    [Fact]
    public async Task Line_errors_of_saved_batches_keep_input_row_numbers()
    {
        var handler = new FakeHandler()
            .RespondJson("""{"data":[],"metadata":{"createdRecordIds":[1],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":2,"lineErrors":{"2":["Bad value"]}}}""")
            .Respond(HttpStatusCode.BadRequest, "{}");
        var qb = TestClient.Create(handler);

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, new UpsertOptions { BatchSize = 2 }, TestContext.Current.CancellationToken));

        Assert.Equal(["Bad value"], ex.Completed.LineErrors[2]);
    }

    [Fact]
    public async Task Creates_without_a_merge_field_are_not_retried_after_a_gateway_error()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond(HttpStatusCode.BadGateway, "<html/>"));

        var ex = await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Records.UpsertAsync("t", s_fiveNewRows, cancellationToken: TestContext.Current.CancellationToken));

        Assert.Single(handler.Requests);
        Assert.True(ex.OutcomeUnknown);
    }

    [Fact]
    public async Task Creates_without_a_merge_field_are_retried_after_429()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond((HttpStatusCode)429, "", ZeroRetryAfter).RespondJson(Ok));

        await qb.Records.UpsertAsync("t", s_fiveNewRows, cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Upserts_with_a_merge_field_are_retried_after_a_gateway_error()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond(HttpStatusCode.BadGateway, "<html/>", ZeroRetryAfter).RespondJson(Ok));

        await qb.Records.UpsertAsync("t", s_fiveNewRows, new UpsertOptions { MergeFieldId = 6 }, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Updates_by_record_id_are_retried_after_a_gateway_error()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond(HttpStatusCode.ServiceUnavailable, "", ZeroRetryAfter).RespondJson(Ok));

        await qb.Records.UpsertAsync("t", [new RecordData { [3] = 12, [6] = "Renamed" }], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task File_writes_are_not_retried_after_a_gateway_error()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond(HttpStatusCode.GatewayTimeout, "", ZeroRetryAfter));

        await Assert.ThrowsAsync<UpsertException>(() =>
            qb.Files.UploadAsync("t", 12, 8, "a.txt", [1, 2, 3], TestContext.Current.CancellationToken));

        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Queries_are_still_retried_after_a_gateway_error()
    {
        var (qb, handler) = CreateRetryingClient(r => r.Respond(HttpStatusCode.BadGateway, "", ZeroRetryAfter).RespondJson(Responses.Page(1, 1, 1, 0)));

        await qb.Records.QueryAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);

        Assert.Equal(2, handler.Requests.Count);
    }

    private static void ZeroRetryAfter(HttpResponseMessage response) =>
        response.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero);

    private static (QuickbaseClient Client, FakeHandler Handler) CreateRetryingClient(Action<FakeHandler> responses)
    {
        var handler = new FakeHandler();
        responses(handler);
        var retry = new RetryHandler(new RetryOptions { MaxRetries = 3 }, new FakeTimeProvider()) { InnerHandler = handler };
        var client = new QuickbaseClient(new HttpClient(retry), new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc", MaxRequestsPerTenSeconds = 0 });
        return (client, handler);
    }
}

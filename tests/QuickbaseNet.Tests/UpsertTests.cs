using System.Text.Json;

namespace QuickbaseNet.Tests;

public sealed class UpsertTests
{
    private const string Ok = """{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":0}}""";

    [Fact]
    public async Task Writes_values_in_quickbase_shape()
    {
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync(
            "bqx7xre7m",
            [
                new RecordData
                {
                    [6] = "Acme",
                    [7] = 1200.50m,
                    [8] = FieldValue.Date(new DateTime(2025, 6, 1)),
                    [9] = new DateTime(2025, 6, 1, 14, 30, 0, DateTimeKind.Utc),
                    [10] = true,
                    [11] = new[] { "Red", "Blue" },
                },
            ],
            new UpsertOptions { MergeFieldId = 6, FieldsToReturn = [3, 6] },
            TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal(HttpMethod.Post, request.Method);
        Assert.Equal("https://api.quickbase.com/v1/records", request.Uri.ToString());
        Assert.Equal(
            """{"to":"bqx7xre7m","data":[{"6":{"value":"Acme"},"7":{"value":1200.50},"8":{"value":"2025-06-01"},"9":{"value":"2025-06-01T14:30:00.000Z"},"10":{"value":true},"11":{"value":["Red","Blue"]}}],"mergeFieldId":6,"fieldsToReturn":[3,6]}""",
            request.Body);
    }

    [Fact]
    public async Task Skips_nulls_and_builtin_read_only_fields()
    {
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync(
            "t",
            [new RecordData { [1] = DateTime.UtcNow, [2] = DateTime.UtcNow, [4] = "owner", [5] = "editor", [6] = "kept", [7] = FieldValue.Null }],
            cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("""[{"6":{"value":"kept"}}]""", Data(handler.Requests[0]));
    }

    [Fact]
    public async Task Writes_nulls_when_asked()
    {
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync(
            "t",
            [new RecordData { [6] = (string?)null }],
            new UpsertOptions { WriteNulls = true },
            TestContext.Current.CancellationToken);

        Assert.Equal("""[{"6":{"value":null}}]""", Data(handler.Requests[0]));
    }

    [Theory]
    [InlineData(null, true)]
    [InlineData(3, true)]
    [InlineData(6, false)]
    public async Task Record_id_is_sent_only_when_it_is_the_merge_field(int? mergeFieldId, bool sent)
    {
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync(
            "t",
            [new RecordData { [3] = 42, [6] = "x" }],
            new UpsertOptions { MergeFieldId = mergeFieldId },
            TestContext.Current.CancellationToken);

        Assert.Equal(sent, Data(handler.Requests[0]).Contains("\"3\"", StringComparison.Ordinal));
    }

    [Fact]
    public async Task Splits_into_batches_and_renumbers_line_errors()
    {
        var handler = new FakeHandler()
            .RespondJson("""{"data":[],"metadata":{"createdRecordIds":[1,2],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":3,"lineErrors":{"2":["Incompatible value for field with ID \"7\"."]}}}""")
            .RespondJson("""{"data":[],"metadata":{"createdRecordIds":[3],"updatedRecordIds":[9],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":3,"lineErrors":{"1":["Missing required field 6."]}}}""")
            .RespondJson("""{"data":[],"metadata":{"createdRecordIds":[],"updatedRecordIds":[],"unchangedRecordIds":[10],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);
        var rows = Enumerable.Range(1, 7).Select(i => new RecordData { [6] = "Row " + i });

        var result = await qb.Records.UpsertAsync("t", rows, new UpsertOptions { BatchSize = 3 }, TestContext.Current.CancellationToken);

        Assert.Equal(3, handler.Requests.Count);
        Assert.Equal([3, 3, 1], handler.Requests.Select(r => JsonDocument.Parse(r.Body!).RootElement.GetProperty("data").GetArrayLength()));
        Assert.Equal([1L, 2, 3], result.CreatedRecordIds);
        Assert.Equal([9L], result.UpdatedRecordIds);
        Assert.Equal([10L], result.UnchangedRecordIds);
        Assert.Equal(7, result.TotalProcessed);
        Assert.True(result.HasErrors);
        Assert.Equal([2, 4], result.LineErrors.Keys.Order());
        Assert.Equal("Missing required field 6.", Assert.Single(result.LineErrors[4]));
    }

    [Fact]
    public async Task Returns_requested_fields()
    {
        var handler = new FakeHandler().RespondJson(
            """{"data":[{"3":{"value":77},"6":{"value":"Acme"}}],"metadata":{"createdRecordIds":[77],"updatedRecordIds":[],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":1}}""");
        var qb = TestClient.Create(handler);

        var result = await qb.Records.UpsertAsync("t", [new RecordData { [6] = "Acme" }], new UpsertOptions { FieldsToReturn = [3, 6] }, TestContext.Current.CancellationToken);

        Assert.Equal(77, Assert.Single(result.Records).Rid);
    }

    [Fact]
    public async Task Empty_input_sends_nothing()
    {
        var handler = new FakeHandler();
        var qb = TestClient.Create(handler);

        var result = await qb.Records.UpsertAsync("t", [], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Empty(handler.Requests);
        Assert.Equal(0, result.TotalProcessed);
    }

    [Fact]
    public async Task Writes_numbers_and_dates_with_invariant_culture()
    {
        using var _ = new CultureScope("de-DE");
        var handler = new FakeHandler().RespondJson(Ok);
        var qb = TestClient.Create(handler);

        await qb.Records.UpsertAsync("t", [new RecordData { [7] = 1234.5, [8] = FieldValue.Date(new DateTime(2025, 12, 24)) }], cancellationToken: TestContext.Current.CancellationToken);

        Assert.Equal("""[{"7":{"value":1234.5},"8":{"value":"2025-12-24"}}]""", Data(handler.Requests[0]));
    }

    private static string Data(CapturedRequest request) =>
        JsonDocument.Parse(request.Body!).RootElement.GetProperty("data").GetRawText();
}

using System.Text.Json;

namespace QuickbaseNet.AI.Tests;

public sealed class WriteToolTests
{
    private const string Upserted = """{"data":[],"metadata":{"createdRecordIds":[21],"updatedRecordIds":[4],"unchangedRecordIds":[],"totalNumberOfRecordsProcessed":3,"lineErrors":{"3":["Missing required field 6."]}}}""";

    [Fact]
    public async Task Upsert_sends_records_keyed_by_fid_and_reports_line_errors()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Upserted);
        var upsert = Realm.Tools(handler, o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; })
            .Function("quickbase_upsert_records");

        var result = await upsert.CallAsync(new
        {
            table_id = Realm.Projects,
            records = new object[]
            {
                new Dictionary<string, object> { ["6"] = "Depot roof", ["9"] = 125000 },
                new Dictionary<string, object> { ["3"] = 4, ["7"] = "Closed" },
                new Dictionary<string, object> { ["7"] = "Open" },
            },
            merge_field_id = 3,
        });

        Assert.Equal(21, result.GetProperty("created")[0].GetInt64());
        Assert.Equal(4, result.GetProperty("updated")[0].GetInt64());
        Assert.Equal("Missing required field 6.", result.GetProperty("errors_by_row").GetProperty("3")[0].GetString());

        using var body = JsonDocument.Parse(handler.Requests[1].Body!);
        var data = body.RootElement.GetProperty("data");
        Assert.Equal("Depot roof", data[0].GetProperty("6").GetProperty("value").GetString());
        Assert.Equal(3, body.RootElement.GetProperty("mergeFieldId").GetInt32());
    }

    [Fact]
    public async Task Upsert_refuses_keys_that_are_not_field_ids()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables);
        var upsert = Realm.Tools(handler, o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; })
            .Function("quickbase_upsert_records");

        var result = await upsert.CallAsync(new
        {
            table_id = Realm.Projects,
            records = new[] { new Dictionary<string, object> { ["Name"] = "Depot roof" } },
        });

        Assert.Contains("\"Name\" is not one", result.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Upsert_refuses_more_records_than_the_limit()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables);
        var upsert = Realm.Tools(handler, o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; o.MaxRecords = 2; })
            .Function("quickbase_upsert_records");

        var result = await upsert.CallAsync(new
        {
            table_id = Realm.Projects,
            records = Enumerable.Range(0, 3).Select(i => new Dictionary<string, object> { ["6"] = $"Row {i}" }).ToArray(),
        });

        Assert.StartsWith("At most 2 records", result.GetProperty("error").GetString(), StringComparison.Ordinal);
    }

    [Fact]
    public async Task Delete_requires_a_where_clause()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables);
        var delete = Realm.Tools(handler, o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; })
            .Function("quickbase_delete_records");

        var result = await delete.CallAsync(new { table_id = Realm.Projects, where = " " });

        Assert.Equal("where is required.", result.GetProperty("error").GetString());
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Delete_returns_the_count()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson("""{"numberDeleted":2}""");
        var delete = Realm.Tools(handler, o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; })
            .Function("quickbase_delete_records");

        var result = await delete.CallAsync(new { table_id = Realm.Projects, where = "{7.EX.'Cancelled'}" });

        Assert.Equal(2, result.GetProperty("deleted").GetInt32());
    }
}

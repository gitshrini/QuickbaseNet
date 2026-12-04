using System.Net;
using System.Text.Json;

namespace QuickbaseNet.AI.Tests;

public sealed class ReadToolTests
{
    [Fact]
    public async Task Query_returns_records_keyed_by_label_with_the_next_page()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Realm.Page);
        var query = Realm.Tools(handler).Function("quickbase_query_records");

        var result = await query.CallAsync(new
        {
            table_id = Realm.Projects,
            where = "{7.EX.'Open'}",
            select = new[] { 3, 6, 7, 9, 11 },
            sort = new[] { new { field_id = 6, order = "desc" } },
            top = 2,
        });

        Assert.Equal(RecordShaper.DataNotice, result.GetProperty("notice").GetString());
        Assert.Equal(5, result.GetProperty("total_records").GetInt32());
        Assert.Equal(2, result.GetProperty("next_skip").GetInt32());
        var first = result.GetProperty("records")[0];
        Assert.Equal("Bridge retrofit", first.GetProperty("Name").GetString());
        Assert.Equal(125000, first.GetProperty("Budget").GetInt32());
        Assert.False(first.TryGetProperty("Notes", out _));
        Assert.False(result.GetProperty("records")[1].TryGetProperty("Budget", out _));

        using var body = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal("{7.EX.'Open'}", body.RootElement.GetProperty("where").GetString());
        Assert.Equal(2, body.RootElement.GetProperty("options").GetProperty("top").GetInt32());
        Assert.Equal("DESC", body.RootElement.GetProperty("sortBy")[0].GetProperty("order").GetString());
    }

    [Fact]
    public async Task Top_is_capped_by_max_records()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Realm.Page);
        var query = Realm.Tools(handler, o => o.MaxRecords = 10).Function("quickbase_query_records");

        await query.CallAsync(new { table_id = Realm.Projects, top = 5000 });

        using var body = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal(10, body.RootElement.GetProperty("options").GetProperty("top").GetInt32());
    }

    [Fact]
    public async Task Table_outside_the_allowed_apps_is_refused_before_any_record_call()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables);
        var query = Realm.Tools(handler).Function("quickbase_query_records");

        var result = await query.CallAsync(new { table_id = "bqother99" });

        Assert.Contains("not in an allowed app", result.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task App_outside_the_allowlist_is_refused_without_a_request()
    {
        var handler = new FakeHandler();
        var getApp = Realm.Tools(handler).Function("quickbase_get_app");

        var result = await getApp.CallAsync(new { app_id = "bqother99" });

        Assert.StartsWith("App bqother99 is not allowed", result.GetProperty("error").GetString(), StringComparison.Ordinal);
        Assert.Empty(handler.Requests);
    }

    [Fact]
    public async Task Tables_are_fetched_once_per_app()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Realm.Page).RespondJson(Realm.Page);
        var query = Realm.Tools(handler).Function("quickbase_query_records");

        await query.CallAsync(new { table_id = Realm.Projects });
        await query.CallAsync(new { table_id = Realm.Projects });

        Assert.Equal(3, handler.Requests.Count);
    }

    [Fact]
    public async Task Describe_lists_fields_with_choices_and_flags()
    {
        var handler = new FakeHandler()
            .RespondJson(Realm.Tables)
            .RespondJson("""
                [
                  {"id":3,"label":"Record ID#","fieldType":"recordid","mode":"","unique":true},
                  {"id":7,"label":"Status","fieldType":"text-multiple-choice","mode":"","required":true,"properties":{"choices":["Open","Planned","Closed"]}},
                  {"id":12,"label":"Spent","fieldType":"currency","mode":"summary"}
                ]
                """);
        var describe = Realm.Tools(handler).Function("quickbase_describe_table");

        var result = await describe.CallAsync(new { table_id = Realm.Projects });

        var fields = result.GetProperty("fields");
        Assert.Equal("Projects", result.GetProperty("name").GetString());
        Assert.True(fields[1].GetProperty("required").GetBoolean());
        Assert.Equal(3, fields[1].GetProperty("choices").GetArrayLength());
        Assert.True(fields[2].GetProperty("read_only").GetBoolean());
        Assert.False(fields[1].TryGetProperty("read_only", out _));
    }

    [Fact]
    public async Task Long_text_is_cut_and_reported()
    {
        var page = Realm.Page.Replace("Bridge retrofit", new string('x', 50), StringComparison.Ordinal);
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(page);
        var query = Realm.Tools(handler, o => o.MaxTextLength = 10).Function("quickbase_query_records");

        var result = await query.CallAsync(new { table_id = Realm.Projects });

        var first = result.GetProperty("records")[0];
        Assert.Equal(10, first.GetProperty("Name").GetString()!.Length);
        Assert.Equal("Name", first.GetProperty("_truncated")[0].GetString());
    }

    [Fact]
    public async Task Quickbase_errors_come_back_to_the_model()
    {
        var handler = new FakeHandler()
            .RespondJson(Realm.Tables)
            .Respond(HttpStatusCode.BadRequest, """{"message":"Bad request","description":"Invalid query: unknown field 99"}""");
        var query = Realm.Tools(handler).Function("quickbase_query_records");

        var result = await query.CallAsync(new { table_id = Realm.Projects, where = "{99.EX.'x'}" });

        Assert.Equal("Quickbase returned 400. Bad request: Invalid query: unknown field 99", result.GetProperty("error").GetString());
    }

    [Fact]
    public async Task Accepts_arrays_sent_as_json_strings()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Realm.Page);
        var query = Realm.Tools(handler).Function("quickbase_query_records");

        await query.CallAsync(new { table_id = Realm.Projects, select = "[3, 6]", top = "2" });

        using var body = JsonDocument.Parse(handler.Requests[1].Body!);
        Assert.Equal("[3,6]", body.RootElement.GetProperty("select").GetRawText());
    }
}

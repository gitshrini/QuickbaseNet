namespace QuickbaseNet.Tests;

public sealed class MetadataTests
{
    [Fact]
    public async Task Parses_app_and_keeps_unknown_properties()
    {
        var handler = new FakeHandler().RespondJson(
            """{"id":"bqx7xre7m","name":"Projects","created":"2024-02-01T10:00:00Z","dateFormat":"MM-DD-YYYY","securityProperties":{"allowClone":false}}""");
        var qb = TestClient.Create(handler);

        var app = await qb.Apps.GetAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("Projects", app.Name);
        Assert.Equal(new DateTimeOffset(2024, 2, 1, 10, 0, 0, TimeSpan.Zero), app.Created);
        Assert.False(app.ExtensionData!["securityProperties"].GetProperty("allowClone").GetBoolean());
    }

    [Fact]
    public async Task Lists_tables()
    {
        var handler = new FakeHandler().RespondJson(
            """[{"id":"bqx7xre7m","name":"Projects","keyFieldId":3,"nextRecordId":120,"singleRecordName":"Project"},{"id":"bqx7xre7n","name":"Tasks"}]""");
        var qb = TestClient.Create(handler);

        var tables = await qb.Tables.ListAsync("bqx7xre7k", TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/tables?appId=bqx7xre7k", handler.Requests[0].Uri.ToString());
        Assert.Equal(2, tables.Count);
        Assert.Equal(3, tables[0].KeyFieldId);
        Assert.Equal(120, tables[0].NextRecordId);
    }

    [Fact]
    public async Task Gets_table()
    {
        var handler = new FakeHandler().RespondJson("""{"id":"bqx7xre7m","name":"Projects","alias":"_DBID_PROJECTS"}""");
        var qb = TestClient.Create(handler);

        var table = await qb.Tables.GetAsync("bqx7xre7k", "bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/tables/bqx7xre7m?appId=bqx7xre7k", handler.Requests[0].Uri.ToString());
        Assert.Equal("_DBID_PROJECTS", table.Alias);
    }

    [Fact]
    public async Task Lists_fields_and_flags_read_only_ones()
    {
        var handler = new FakeHandler().RespondJson(
            """
            [
              {"id":3,"label":"Record ID#","fieldType":"recordid","mode":"","unique":true},
              {"id":6,"label":"Name","fieldType":"text","mode":"","required":true,"properties":{"maxLength":0}},
              {"id":9,"label":"Total","fieldType":"currency","mode":"formula","properties":{"formula":"[Qty]*[Price]"}},
              {"id":2,"label":"Date Modified","fieldType":"timestamp","mode":""}
            ]
            """);
        var qb = TestClient.Create(handler);

        var fields = await qb.Fields.ListAsync("bqx7xre7m", TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/fields?tableId=bqx7xre7m", handler.Requests[0].Uri.ToString());
        Assert.Equal([false, false, true, true], fields.Select(f => f.IsReadOnly));
        Assert.True(fields[1].Required);
        Assert.Equal("[Qty]*[Price]", fields[2].Properties!.Value.GetProperty("formula").GetString());
    }

    [Fact]
    public async Task Gets_field()
    {
        var handler = new FakeHandler().RespondJson(
            """{"id":6,"label":"Name","fieldType":"text","required":true}""");
        var qb = TestClient.Create(handler);

        var field = await qb.Fields.GetAsync("bqx7xre7m", 6, TestContext.Current.CancellationToken);

        Assert.Equal("https://api.quickbase.com/v1/fields/6?tableId=bqx7xre7m", handler.Requests[0].Uri.ToString());
        Assert.Equal(6, field.Id);
        Assert.Equal("Name", field.Label);
    }
}

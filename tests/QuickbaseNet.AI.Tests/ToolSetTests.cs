using Microsoft.Extensions.AI;

namespace QuickbaseNet.AI.Tests;

public sealed class ToolSetTests
{
    [Fact]
    public void Refuses_options_without_an_app()
    {
        var client = Realm.Client(new FakeHandler());

        var ex = Assert.Throws<ArgumentException>(() => client.AsAITools(new QuickbaseToolOptions()));

        Assert.Contains("Apps", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Reads_only_by_default()
    {
        var tools = Realm.Tools(new FakeHandler());

        Assert.Equal(
            ["quickbase_get_app", "quickbase_list_tables", "quickbase_describe_table", "quickbase_query_records", "quickbase_run_report"],
            tools.Select(t => t.Name));
    }

    [Fact]
    public void Write_tools_need_approval_unless_turned_off()
    {
        var guarded = Realm.Tools(new FakeHandler(), o => o.AllowWrites = true);
        var open = Realm.Tools(new FakeHandler(), o => { o.AllowWrites = true; o.RequireApprovalForWrites = false; });

        Assert.All(guarded.Skip(5), t => Assert.IsType<ApprovalRequiredAIFunction>(t));
        Assert.Equal(["quickbase_upsert_records", "quickbase_delete_records"], guarded.Skip(5).Select(t => t.Name));
        Assert.All(open.Skip(5), t => Assert.IsNotType<ApprovalRequiredAIFunction>(t));
    }

    [Fact]
    public void Prefix_renames_every_tool()
    {
        var tools = Realm.Tools(new FakeHandler(), o => o.NamePrefix = "east_");

        Assert.All(tools, t => Assert.StartsWith("east_", t.Name, StringComparison.Ordinal));
    }

    [Fact]
    public void Schemas_are_objects_that_name_their_required_arguments()
    {
        var tools = Realm.Tools(new FakeHandler(), o => { o.AllowWrites = true; o.MaxRecords = 40; });

        foreach (var function in tools.OfType<AIFunction>())
        {
            Assert.Equal("object", function.JsonSchema.GetProperty("type").GetString());
        }

        var query = tools.Function("quickbase_query_records").JsonSchema;
        Assert.Equal(40, query.GetProperty("properties").GetProperty("top").GetProperty("maximum").GetInt32());
        Assert.Equal("table_id", query.GetProperty("required")[0].GetString());
    }
}

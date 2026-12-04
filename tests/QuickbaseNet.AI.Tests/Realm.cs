using System.Text.Json;
using Microsoft.Extensions.AI;

namespace QuickbaseNet.AI.Tests;

/// <summary>A fake realm with one allowed app that holds a Projects table.</summary>
internal static class Realm
{
    public const string App = "bqapp0001";
    public const string Projects = "bqproj001";

    public const string Tables = """[{"id":"bqproj001","name":"Projects","keyFieldId":3,"description":"Capital projects"}]""";

    public const string Page = """
        {
          "data": [
            {"3":{"value":1},"6":{"value":"Bridge retrofit"},"7":{"value":"Open"},"9":{"value":125000},"11":{"value":""}},
            {"3":{"value":2},"6":{"value":"Depot roof"},"7":{"value":"Planned"},"9":{"value":null}}
          ],
          "fields": [
            {"id":3,"label":"Record ID#","type":"recordid"},
            {"id":6,"label":"Name","type":"text"},
            {"id":7,"label":"Status","type":"text-multiple-choice"},
            {"id":9,"label":"Budget","type":"currency"},
            {"id":11,"label":"Notes","type":"text-multi-line"}
          ],
          "metadata": {"totalRecords":5,"numRecords":2,"numFields":5,"skip":0}
        }
        """;

    public static QuickbaseClient Client(FakeHandler handler) =>
        new(new HttpClient(handler), new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc" });

    public static IList<AITool> Tools(FakeHandler handler, Action<QuickbaseToolOptions>? configure = null)
    {
        var options = new QuickbaseToolOptions { Apps = { App } };
        configure?.Invoke(options);
        return Client(handler).AsAITools(options);
    }

    public static AIFunction Function(this IList<AITool> tools, string name) =>
        tools.OfType<AIFunction>().Single(t => t.Name == name);

    public static async Task<JsonElement> CallAsync(this AIFunction function, object arguments)
    {
        var json = JsonSerializer.SerializeToElement(arguments, JsonSerializerOptions.Web);
        var args = new AIFunctionArguments(json.EnumerateObject().ToDictionary(p => p.Name, p => (object?)p.Value.Clone()));
        var result = await function.InvokeAsync(args, TestContext.Current.CancellationToken);
        return Assert.IsType<JsonElement>(result);
    }
}

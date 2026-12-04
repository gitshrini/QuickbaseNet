using System.Text.Json;
using Microsoft.Extensions.AI;

namespace QuickbaseNet.AI.Tests;

public sealed class ChatClientTests
{
    [Fact]
    public async Task Function_invoking_client_runs_a_tool_call_and_returns_the_result_to_the_model()
    {
        var handler = new FakeHandler().RespondJson(Realm.Tables).RespondJson(Realm.Page);
        var model = new ScriptedModel();
        using var chat = new ChatClientBuilder(model).UseFunctionInvocation().Build();

        var response = await chat.GetResponseAsync(
            "Which projects are open?",
            new ChatOptions { Tools = Realm.Tools(handler) },
            TestContext.Current.CancellationToken);

        Assert.Equal("Bridge retrofit is open.", response.Text);
        var result = model.ToolResults.Single();
        Assert.Equal("Bridge retrofit", ((JsonElement)result.Result!).GetProperty("records")[0].GetProperty("Name").GetString());
    }

    /// <summary>Asks for one query, then answers from whatever the tool returned.</summary>
    private sealed class ScriptedModel : IChatClient
    {
        public List<FunctionResultContent> ToolResults { get; } = [];

        public Task<ChatResponse> GetResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default)
        {
            var results = messages.SelectMany(m => m.Contents).OfType<FunctionResultContent>().ToList();
            if (results.Count == 0)
            {
                var call = new FunctionCallContent("call_1", "quickbase_query_records", new Dictionary<string, object?>
                {
                    ["table_id"] = JsonSerializer.SerializeToElement(Realm.Projects),
                    ["where"] = JsonSerializer.SerializeToElement("{7.EX.'Open'}"),
                });
                return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, [call])));
            }

            ToolResults.AddRange(results);
            return Task.FromResult(new ChatResponse(new ChatMessage(ChatRole.Assistant, "Bridge retrofit is open.")));
        }

        public IAsyncEnumerable<ChatResponseUpdate> GetStreamingResponseAsync(IEnumerable<ChatMessage> messages, ChatOptions? options = null, CancellationToken cancellationToken = default) =>
            throw new NotSupportedException();

        public object? GetService(Type serviceType, object? serviceKey = null) => null;

        public void Dispose()
        {
        }
    }
}

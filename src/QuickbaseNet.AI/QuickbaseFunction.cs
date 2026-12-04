using System.Net;
using System.Text.Json;
using System.Text.Json.Nodes;
using Microsoft.Extensions.AI;

namespace QuickbaseNet.AI;

/// <summary>
/// An <see cref="AIFunction"/> with a hand-written JSON schema. Nothing is reflected over, so the tools work under trimming and Native AOT.
/// </summary>
/// <remarks>
/// Argument problems and Quickbase errors come back as <c>{"error": "..."}</c> instead of throwing. Most chat loops hide
/// exception text from the model. The model can only fix a bad field ID or filter if it sees what went wrong.
/// </remarks>
internal sealed class QuickbaseFunction(string name, string description, string schema, Func<ToolArguments, CancellationToken, Task<JsonObject>> run)
    : AIFunction
{
    private readonly JsonElement _schema = Parse(schema);

    public override string Name => name;

    public override string Description => description;

    public override JsonElement JsonSchema => _schema;

    protected override async ValueTask<object?> InvokeCoreAsync(AIFunctionArguments arguments, CancellationToken cancellationToken)
    {
        JsonObject result;
        try
        {
            result = await run(new ToolArguments(arguments), cancellationToken).ConfigureAwait(false);
        }
        catch (ToolException ex)
        {
            result = Error(ex.Message);
        }
        catch (QuickbaseException ex) when (ex.StatusCode is not null)
        {
            result = Error(Describe(ex));
        }

        return JsonSerializer.SerializeToElement(result, ToolJsonContext.Default.JsonObject);
    }

    internal static JsonObject Error(string message) => new() { ["error"] = message };

    private static string Describe(QuickbaseException ex)
    {
        var message = ex.StatusCode switch
        {
            HttpStatusCode.Unauthorized => "Quickbase rejected the token.",
            HttpStatusCode.Forbidden => "The token has no access to this app or table.",
            HttpStatusCode.NotFound => "Quickbase could not find that app, table or report.",
            (HttpStatusCode)429 => "Quickbase is rate limiting this token. Try again shortly.",
            _ => $"Quickbase returned {(int)ex.StatusCode!.Value}.",
        };

        var detail = string.Join(": ", new[] { ex.QuickbaseMessage, ex.Description }.Where(s => !string.IsNullOrWhiteSpace(s)));
        return detail.Length == 0 ? message : $"{message} {detail}";
    }

    private static JsonElement Parse(string json)
    {
        using var document = JsonDocument.Parse(json);
        return document.RootElement.Clone();
    }
}

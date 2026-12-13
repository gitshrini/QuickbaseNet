using System.Net;
using System.Text;
using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// An in-process stand-in for the Quickbase query endpoint, used where the free plan cannot
/// reproduce a behavior at scale. It follows the documented contract: a page holds at most
/// <c>top</c> records and is also cut short when the response would exceed a size budget
/// ("intelligent pagination based on the approximate size of each record", Quickbase API docs).
/// Optionally it enforces a request-rate limit with HTTP 429 and Retry-After.
/// </summary>
internal sealed class SimulatedQuickbase : HttpMessageHandler
{
    private readonly int _records;
    private readonly int _fields;
    private readonly int _textLength;
    private readonly int _byteBudget;
    private readonly int _rateLimit;
    private readonly TimeSpan _window;
    private readonly Queue<DateTimeOffset> _recent = new();
    private readonly Lock _gate = new();

    public SimulatedQuickbase(int records, int fields, int textLength, int byteBudget, int rateLimit = int.MaxValue, TimeSpan? window = null)
    {
        _records = records;
        _fields = fields;
        _textLength = textLength;
        _byteBudget = byteBudget;
        _rateLimit = rateLimit;
        _window = window ?? TimeSpan.FromSeconds(10);
    }

    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        lock (_gate)
        {
            // Sliding window: at most _rateLimit requests in any _window, like 100 per 10 seconds per token.
            var now = DateTimeOffset.UtcNow;
            while (_recent.Count > 0 && now - _recent.Peek() >= _window)
            {
                _recent.Dequeue();
            }

            if (_recent.Count >= _rateLimit)
            {
                var wait = _window - (now - _recent.Peek());
                var throttled = new HttpResponseMessage((HttpStatusCode)429) { Content = new StringContent("{\"message\":\"Too Many Requests\"}", Encoding.UTF8, "application/json") };
                throttled.Headers.RetryAfter = new System.Net.Http.Headers.RetryConditionHeaderValue(TimeSpan.FromSeconds(Math.Ceiling(wait.TotalSeconds)));
                return throttled;
            }

            _recent.Enqueue(now);
        }

        var body = JsonNode.Parse(await request.Content!.ReadAsStringAsync(cancellationToken))!;
        var skip = body["options"]?["skip"]?.GetValue<int>() ?? 0;
        var top = body["options"]?["top"]?.GetValue<int>() ?? int.MaxValue;

        var data = new JsonArray();
        var bytes = 0;
        for (var rid = skip + 1; rid <= _records && data.Count < top; rid++)
        {
            var row = Row(rid);
            var size = Encoding.UTF8.GetByteCount(row.ToJsonString());

            // Always return at least one record, then stop before the page outgrows the budget.
            if (data.Count > 0 && bytes + size > _byteBudget)
            {
                break;
            }

            data.Add(row);
            bytes += size;
        }

        var response = new JsonObject
        {
            ["data"] = data,
            ["fields"] = new JsonArray(),
            ["metadata"] = new JsonObject
            {
                ["totalRecords"] = _records,
                ["numRecords"] = data.Count,
                ["numFields"] = _fields + 1,
                ["skip"] = skip,
                ["top"] = top == int.MaxValue ? null : top,
            },
        };
        return new HttpResponseMessage(HttpStatusCode.OK) { Content = new StringContent(response.ToJsonString(), Encoding.UTF8, "application/json") };
    }

    private JsonObject Row(int rid)
    {
        var row = new JsonObject { ["3"] = new JsonObject { ["value"] = rid } };
        var text = new string('x', _textLength);
        for (var f = 0; f < _fields; f++)
        {
            row[(10 + f).ToString()] = new JsonObject { ["value"] = text };
        }

        return row;
    }
}

using System.Diagnostics;
using System.Net;
using System.Net.Http.Json;
using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Calls the Quickbase REST API directly, the way a hand-written integration would.
/// Experiments use it for the naive variants and for endpoints QuickbaseNet does not wrap.
/// </summary>
internal sealed class RawApi : IDisposable
{
    private readonly HttpClient _http;

    public RawApi(HttpMessageHandler? handler = null)
    {
        _http = new HttpClient(handler ?? new RetryHandler { InnerHandler = new SocketsHttpHandler() })
        {
            BaseAddress = new Uri("https://api.quickbase.com/v1/"),
            Timeout = TimeSpan.FromMinutes(5),
        };
        _http.DefaultRequestHeaders.Add("QB-Realm-Hostname", Env.Realm);
        _http.DefaultRequestHeaders.TryAddWithoutValidation("Authorization", "QB-USER-TOKEN " + Env.Token);
        _http.DefaultRequestHeaders.UserAgent.ParseAdd("QuickbaseNet.Experiments/1.0");
    }

    public async Task<JsonNode> PostAsync(string path, JsonNode body, CancellationToken ct = default)
    {
        using var response = await _http.PostAsJsonAsync(path, body, ct);
        return await ReadAsync(response, ct);
    }

    public async Task<(HttpStatusCode Status, TimeSpan? RetryAfter, TimeSpan Elapsed)> PostStatusAsync(string path, JsonNode body, CancellationToken ct = default)
    {
        var watch = Stopwatch.StartNew();
        using var response = await _http.PostAsJsonAsync(path, body, ct);
        await response.Content.ReadAsByteArrayAsync(ct);
        return (response.StatusCode, response.Headers.RetryAfter?.Delta, watch.Elapsed);
    }

    private static async Task<JsonNode> ReadAsync(HttpResponseMessage response, CancellationToken ct)
    {
        var text = await response.Content.ReadAsStringAsync(ct);
        if (!response.IsSuccessStatusCode)
        {
            throw new HttpRequestException($"{(int)response.StatusCode} {response.ReasonPhrase}: {text}", null, response.StatusCode);
        }

        return JsonNode.Parse(text)!;
    }

    public void Dispose() => _http.Dispose();
}

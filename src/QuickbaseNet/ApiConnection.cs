using System.Diagnostics;
using System.Net.Http.Headers;
using System.Text.Json;
using System.Text.Json.Serialization.Metadata;
using Microsoft.Extensions.Logging;

namespace QuickbaseNet;

internal sealed class ApiConnection
{
    private static readonly MediaTypeHeaderValue s_json = new("application/json") { CharSet = "utf-8" };

    private readonly HttpClient _http;
    private readonly Uri _baseAddress;
    private readonly string _userAgent;
    private readonly string? _staticAuthorization;
    private readonly Func<CancellationToken, ValueTask<QuickbaseToken>>? _tokenSource;
    private readonly TimeProvider _time;
    private readonly int _requestsPerTenSeconds;

    public ApiConnection(HttpClient http, QuickbaseOptions options, ILogger logger, TimeProvider time)
    {
        _http = http;
        _time = time;
        _requestsPerTenSeconds = options.MaxRequestsPerTenSeconds;
        Logger = logger;
        Realm = options.Realm.Contains('.') ? options.Realm : options.Realm + ".quickbase.com";

        var root = options.BaseAddress.AbsoluteUri;
        _baseAddress = new Uri(root.EndsWith('/') ? root : root + "/");

        var libraryAgent = "QuickbaseNet/" + QuickbaseTelemetry.Version;
        _userAgent = string.IsNullOrWhiteSpace(options.UserAgent) ? libraryAgent : options.UserAgent + " " + libraryAgent;

        _tokenSource = options.TokenSource;
        if (_tokenSource is null)
        {
            _staticAuthorization = options.TempToken is { Length: > 0 } temp
                ? QuickbaseToken.Temporary(temp).AuthorizationHeader
                : QuickbaseToken.User(options.UserToken!).AuthorizationHeader;
        }
    }

    public string Realm { get; }

    public ILogger Logger { get; }

    public static HttpContent Json<T>(T value, JsonTypeInfo<T> typeInfo)
    {
        var content = new ByteArrayContent(JsonSerializer.SerializeToUtf8Bytes(value, typeInfo));
        content.Headers.ContentType = s_json;
        return content;
    }

    public Task<T> SendAsync<T>(
        string operation,
        string? tableId,
        HttpMethod method,
        string path,
        HttpContent? content,
        JsonTypeInfo<T> responseType,
        CancellationToken cancellationToken,
        bool replaySafe = true)
        => SendAsync(
            operation,
            tableId,
            method,
            path,
            content,
            async (response, ct) =>
            {
#if NET
                var stream = await response.Content.ReadAsStreamAsync(ct).ConfigureAwait(false);
#else
                var stream = await response.Content.ReadAsStreamAsync().ConfigureAwait(false);
#endif
                using (stream)
                {
                    return await JsonSerializer.DeserializeAsync(stream, responseType, ct).ConfigureAwait(false)
                        ?? throw new QuickbaseException($"Quickbase returned an empty body for {operation}.");
                }
            },
            cancellationToken,
            replaySafe);

    // Sends a request with auth, telemetry and error mapping, then hands a successful response to readBody.
    // The response stays open until readBody completes, so it can stream the body.
    public async Task<T> SendAsync<T>(
        string operation,
        string? tableId,
        HttpMethod method,
        string path,
        HttpContent? content,
        Func<HttpResponseMessage, CancellationToken, Task<T>> readBody,
        CancellationToken cancellationToken,
        bool replaySafe = true)
    {
        using var activity = QuickbaseTelemetry.Source.StartActivity("Quickbase " + operation, ActivityKind.Client);
        activity?.SetTag("quickbase.realm", Realm);
        activity?.SetTag("quickbase.operation", operation);
        if (tableId is not null)
        {
            activity?.SetTag("quickbase.table.id", tableId);
        }

        using var request = new HttpRequestMessage(method, new Uri(_baseAddress, path)) { Content = content };
        if (!replaySafe)
        {
            RetryHandler.MarkNotReplaySafe(request);
        }

        request.Headers.TryAddWithoutValidation("QB-Realm-Hostname", Realm);
        request.Headers.TryAddWithoutValidation("User-Agent", _userAgent);
        var authorization = await GetAuthorizationAsync(cancellationToken).ConfigureAwait(false);
        request.Headers.TryAddWithoutValidation("Authorization", authorization);

        if (_requestsPerTenSeconds > 0)
        {
            await RequestPacer.For(Realm, authorization, _requestsPerTenSeconds, _time).WaitAsync(cancellationToken).ConfigureAwait(false);
        }

        var started = _time.GetTimestamp();
        HttpResponseMessage response;
        try
        {
            response = await _http.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, cancellationToken).ConfigureAwait(false);
        }
        catch (Exception ex) when (ex is HttpRequestException or TaskCanceledException)
        {
            RecordDuration(operation, started, statusCode: null, ex.GetType().Name);
            activity?.SetStatus(ActivityStatusCode.Error, ex.Message);
            throw;
        }

        using (response)
        {
            var status = (int)response.StatusCode;
            activity?.SetTag("http.response.status_code", status);
            var elapsed = RecordDuration(operation, started, status, response.IsSuccessStatusCode ? null : status.ToString(System.Globalization.CultureInfo.InvariantCulture));

            if (!response.IsSuccessStatusCode)
            {
                var error = await QuickbaseException.FromResponseAsync(response, cancellationToken).ConfigureAwait(false);
                Log.RequestFailed(Logger, operation, error.StatusCode, error.QuickbaseMessage, error.RequestId);
                activity?.SetStatus(ActivityStatusCode.Error, error.QuickbaseMessage);
                throw error;
            }

            Log.RequestCompleted(Logger, operation, status, elapsed.TotalMilliseconds);
            return await readBody(response, cancellationToken).ConfigureAwait(false);
        }
    }

    public RecordPage<Record> ToPage(Json.QueryResponse response)
    {
        QuickbaseTelemetry.RecordsReturned.Add(response.Data.Count, new KeyValuePair<string, object?>("quickbase.realm", Realm));
        return new RecordPage<Record>(response.Data, response.Fields, response.Metadata.TotalRecords, response.Metadata.Skip);
    }

    private async ValueTask<string> GetAuthorizationAsync(CancellationToken cancellationToken)
    {
        if (_staticAuthorization is not null)
        {
            return _staticAuthorization;
        }

        var token = await _tokenSource!(cancellationToken).ConfigureAwait(false)
            ?? throw new InvalidOperationException("QuickbaseOptions.TokenSource returned null.");
        return token.AuthorizationHeader;
    }

    private TimeSpan RecordDuration(string operation, long started, int? statusCode, string? errorType)
    {
        var elapsed = _time.GetElapsedTime(started);
        var tags = new TagList
        {
            { "quickbase.operation", operation },
            { "quickbase.realm", Realm },
        };
        if (statusCode is not null)
        {
            tags.Add("http.response.status_code", statusCode);
        }

        if (errorType is not null)
        {
            tags.Add("error.type", errorType);
        }

        QuickbaseTelemetry.RequestDuration.Record(elapsed.TotalSeconds, tags);
        return elapsed;
    }
}

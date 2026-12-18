namespace QuickbaseNet;

/// <summary>Connection settings for a <see cref="QuickbaseClient"/>.</summary>
public sealed class QuickbaseOptions
{
    /// <summary>Realm name such as <c>acme</c> or the full hostname <c>acme.quickbase.com</c>.</summary>
    public string Realm { get; set; } = "";

    /// <summary>User token sent as <c>QB-USER-TOKEN</c>.</summary>
    public string? UserToken { get; set; }

    /// <summary>Temporary token sent as <c>QB-TEMP-TOKEN</c>.</summary>
    public string? TempToken { get; set; }

    /// <summary>Callback that supplies a token per request, for secrets kept in a vault and rotated outside the app.</summary>
    /// <remarks>Called before every request, so cache inside the callback if the source is slow.</remarks>
    public Func<CancellationToken, ValueTask<QuickbaseToken>>? TokenSource { get; set; }

    /// <summary>Root of the REST API.</summary>
    /// <remarks>Change it only to point at a proxy or a test server.</remarks>
    public Uri BaseAddress { get; set; } = new("https://api.quickbase.com/v1/");

    /// <summary>Product token for your app, sent in front of the library's own User-Agent value.</summary>
    public string? UserAgent { get; set; }

    /// <summary>Request timeout used when the client creates its own <see cref="HttpClient"/>.</summary>
    public TimeSpan Timeout { get; set; } = TimeSpan.FromSeconds(100);

    /// <summary>Most requests to start in any ten seconds for one realm and token, across every client in the process.</summary>
    /// <remarks>
    /// Quickbase allows 100 requests per 10 seconds per user token and answers 429 past that. Pacing on the client keeps
    /// parallel work under the limit instead of leaning on retries. Lower it when other processes share the token.
    /// Zero turns pacing off.
    /// </remarks>
    public int MaxRequestsPerTenSeconds { get; set; } = 100;

    /// <summary>Retry settings used when the client creates its own <see cref="HttpClient"/>.</summary>
    public RetryOptions Retry { get; set; } = new();
}

using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace QuickbaseNet;

/// <summary>Entry point for the Quickbase REST API, with operations grouped by resource.</summary>
public sealed class QuickbaseClient
{
    // One pooled handler for every client the library creates itself, so short-lived
    // QuickbaseClient instances never exhaust sockets.
    private static readonly Lazy<HttpMessageHandler> s_sharedHandler = new(static () =>
#if NET
        new SocketsHttpHandler
        {
            PooledConnectionLifetime = TimeSpan.FromMinutes(5),
            AutomaticDecompression = System.Net.DecompressionMethods.All,
        });
#else
        new HttpClientHandler
        {
            AutomaticDecompression = System.Net.DecompressionMethods.GZip | System.Net.DecompressionMethods.Deflate,
        });
#endif

    /// <summary>Creates a client that manages its own <see cref="HttpClient"/> with retries enabled.</summary>
    public QuickbaseClient(QuickbaseOptions options, ILoggerFactory? loggerFactory = null, TimeProvider? timeProvider = null)
        : this(CreateHttpClient(options, loggerFactory, timeProvider), options, loggerFactory, timeProvider)
    {
    }

    /// <summary>Creates a client on top of an existing <see cref="HttpClient"/>, which is used as is and never modified.</summary>
    /// <remarks>Retries are up to the caller's handler pipeline. Add a <see cref="RetryHandler"/> or a resilience handler there.</remarks>
    public QuickbaseClient(HttpClient httpClient, QuickbaseOptions options, ILoggerFactory? loggerFactory = null, TimeProvider? timeProvider = null)
    {
        ArgumentNullException.ThrowIfNull(httpClient);
        Validate(options);

        var logger = (loggerFactory ?? NullLoggerFactory.Instance).CreateLogger("QuickbaseNet");
        var api = new ApiConnection(httpClient, options, logger, timeProvider ?? TimeProvider.System);

        Records = new RecordsClient(api);
        Reports = new ReportsClient(api);
        Apps = new AppsClient(api);
        Tables = new TablesClient(api);
        Fields = new FieldsClient(api);
        Files = new FilesClient(api, Records);
    }

    /// <summary>Record operations.</summary>
    public RecordsClient Records { get; }

    /// <summary>Report operations.</summary>
    public ReportsClient Reports { get; }

    /// <summary>App operations.</summary>
    public AppsClient Apps { get; }

    /// <summary>Table operations.</summary>
    public TablesClient Tables { get; }

    /// <summary>Field operations.</summary>
    public FieldsClient Fields { get; }

    /// <summary>File attachment operations.</summary>
    public FilesClient Files { get; }

    private static void Validate(QuickbaseOptions options)
    {
        ArgumentNullException.ThrowIfNull(options);
        if (string.IsNullOrWhiteSpace(options.Realm))
        {
            throw new ArgumentException("QuickbaseOptions.Realm is required.", nameof(options));
        }

        var tokens = (string.IsNullOrWhiteSpace(options.UserToken) ? 0 : 1)
            + (string.IsNullOrWhiteSpace(options.TempToken) ? 0 : 1)
            + (options.TokenSource is null ? 0 : 1);
        if (tokens != 1)
        {
            throw new ArgumentException("Set exactly one of QuickbaseOptions.UserToken, TempToken or TokenSource.", nameof(options));
        }

        if (options.MaxRequestsPerTenSeconds < 0)
        {
            throw new ArgumentException("QuickbaseOptions.MaxRequestsPerTenSeconds cannot be negative. Use 0 to turn pacing off.", nameof(options));
        }

        if (!options.BaseAddress.IsAbsoluteUri)
        {
            throw new ArgumentException("QuickbaseOptions.BaseAddress must be an absolute URI.", nameof(options));
        }
    }

    private static HttpClient CreateHttpClient(QuickbaseOptions options, ILoggerFactory? loggerFactory, TimeProvider? timeProvider)
    {
        ArgumentNullException.ThrowIfNull(options);
        var retry = new RetryHandler(options.Retry, timeProvider, loggerFactory?.CreateLogger<RetryHandler>())
        {
            InnerHandler = s_sharedHandler.Value,
        };

        // disposeHandler: false keeps the shared pool alive when this HttpClient goes away.
        return new HttpClient(retry, disposeHandler: false) { Timeout = options.Timeout };
    }
}

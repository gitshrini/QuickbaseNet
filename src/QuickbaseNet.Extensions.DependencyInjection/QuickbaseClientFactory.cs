using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace QuickbaseNet;

/// <summary>Creates <see cref="QuickbaseClient"/> instances for names registered with <c>AddQuickbase</c>.</summary>
public sealed class QuickbaseClientFactory
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptionsMonitor<QuickbaseOptions> _options;
    private readonly ILoggerFactory? _loggerFactory;
    private readonly TimeProvider? _timeProvider;

    /// <summary>Creates a factory.</summary>
    /// <remarks>Normally resolved from the container.</remarks>
    public QuickbaseClientFactory(IHttpClientFactory httpClientFactory, IOptionsMonitor<QuickbaseOptions> options, ILoggerFactory? loggerFactory = null, TimeProvider? timeProvider = null)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
        _loggerFactory = loggerFactory;
        _timeProvider = timeProvider;
    }

    /// <summary>Creates a client for a registered name.</summary>
    /// <remarks>Clients are cheap; the HTTP handlers behind them are pooled.</remarks>
    public QuickbaseClient Create(string name)
    {
        ArgumentNullException.ThrowIfNull(name);
        return new QuickbaseClient(_httpClientFactory.CreateClient(HttpClientName(name)), _options.Get(name), _loggerFactory, _timeProvider);
    }

    internal static string HttpClientName(string name) => name.Length == 0 ? "QuickbaseNet" : "QuickbaseNet:" + name;
}

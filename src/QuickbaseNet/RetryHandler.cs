using System.Diagnostics;
using System.Net;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;

namespace QuickbaseNet;

/// <summary>Retries throttled and gateway failures, honoring Retry-After and falling back to exponential backoff with jitter.</summary>
/// <remarks>
/// Retries 429, 502, 503 and 504. Requests the client marks as unsafe to repeat, such as upserts that create records
/// without a merge field, are retried on 429 only, because a gateway error does not prove Quickbase did not save them.
/// Add it to any <see cref="HttpClient"/> pipeline that talks to Quickbase.
/// </remarks>
public sealed class RetryHandler : DelegatingHandler
{
#if !NET
    private static readonly Random s_random = new();
#endif

    private readonly RetryOptions _options;
    private readonly TimeProvider _time;
    private readonly ILogger _logger;

    /// <summary>Creates a handler with default settings.</summary>
    public RetryHandler()
        : this(null)
    {
    }

    /// <summary>Creates a handler.</summary>
    /// <param name="options">Retry limits. Defaults to <see cref="RetryOptions"/> defaults.</param>
    /// <param name="timeProvider">Clock used for waits, replaceable in tests.</param>
    /// <param name="logger">Receives one entry per scheduled retry.</param>
    public RetryHandler(RetryOptions? options, TimeProvider? timeProvider = null, ILogger<RetryHandler>? logger = null)
    {
        _options = options ?? new RetryOptions();
        _time = timeProvider ?? TimeProvider.System;
        _logger = logger ?? (ILogger)NullLogger.Instance;
    }

    internal Func<double> Jitter { get; set; } = NextDouble;

    /// <inheritdoc />
    protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (request.Content is not null && _options.MaxRetries > 0)
        {
            // The first send consumes stream-backed content. Buffering makes every retry send the same bytes.
#if NET
            await request.Content.LoadIntoBufferAsync(cancellationToken).ConfigureAwait(false);
#else
            await request.Content.LoadIntoBufferAsync().ConfigureAwait(false);
#endif
        }

        var replaySafe = IsReplaySafe(request);
        for (var attempt = 1; ; attempt++)
        {
            HttpResponseMessage response;
            try
            {
                response = await base.SendAsync(request, cancellationToken).ConfigureAwait(false);
            }
            catch (HttpRequestException ex) when (replaySafe && attempt <= _options.MaxRetries && !cancellationToken.IsCancellationRequested)
            {
                // A reset connection or failed DNS lookup gives no hint whether the request arrived, so only requests
                // that are safe to repeat are sent again.
                var backoff = GetDelay(null, attempt);
                Log.ConnectionRetryScheduled(_logger, ex.Message, attempt, _options.MaxRetries, backoff);
                QuickbaseTelemetry.Retries.Add(1, new KeyValuePair<string, object?>("error.type", ex.GetType().Name));
#if NET
                await Task.Delay(backoff, _time, cancellationToken).ConfigureAwait(false);
#else
                await _time.Delay(backoff, cancellationToken).ConfigureAwait(false);
#endif
                continue;
            }

            if (attempt > _options.MaxRetries || !ShouldRetry(response.StatusCode, replaySafe))
            {
                return response;
            }

            var delay = GetDelay(response, attempt);
            var status = (int)response.StatusCode;
            response.Dispose();

            Log.RetryScheduled(_logger, status, attempt, _options.MaxRetries, delay);
            QuickbaseTelemetry.Retries.Add(1, new KeyValuePair<string, object?>("http.response.status_code", status));
            Activity.Current?.AddEvent(new ActivityEvent("retry", tags: new ActivityTagsCollection { ["attempt"] = attempt, ["delay_ms"] = delay.TotalMilliseconds }));

#if NET
            await Task.Delay(delay, _time, cancellationToken).ConfigureAwait(false);
#else
            await _time.Delay(delay, cancellationToken).ConfigureAwait(false);
#endif
        }
    }

    internal TimeSpan GetDelay(HttpResponseMessage? response, int attempt)
    {
        var retryAfter = response?.Headers.RetryAfter;
        var requested = retryAfter?.Delta ?? (retryAfter?.Date - _time.GetUtcNow());
        if (requested is { } wait)
        {
            return wait < TimeSpan.Zero ? TimeSpan.Zero : Min(wait, _options.MaxDelay);
        }

        // Exponential growth capped at MaxDelay, then a random point in the upper half of that window.
        // Keeping half the delay fixed stops a burst of clients from retrying at nearly zero wait.
        var ceiling = Math.Min(_options.BaseDelay.Ticks * Math.Pow(2, attempt - 1), _options.MaxDelay.Ticks);
        return TimeSpan.FromTicks((long)((ceiling / 2) + (ceiling / 2 * Jitter())));
    }

#if NET
    private static readonly HttpRequestOptionsKey<bool> s_replaySafeKey = new(ReplaySafeKey);
#endif

    internal const string ReplaySafeKey = "QuickbaseNet.ReplaySafe";

    // Marks a request whose repeat could save data twice. Only 429 proves Quickbase turned it away unprocessed.
    internal static void MarkNotReplaySafe(HttpRequestMessage request)
    {
#if NET
        request.Options.Set(s_replaySafeKey, false);
#else
        request.Properties[ReplaySafeKey] = false;
#endif
    }

    internal static bool IsReplaySafe(HttpRequestMessage request)
    {
#if NET
        return !request.Options.TryGetValue(s_replaySafeKey, out var safe) || safe;
#else
        return !request.Properties.TryGetValue(ReplaySafeKey, out var safe) || safe is not false;
#endif
    }

    private static bool ShouldRetry(HttpStatusCode status, bool replaySafe) =>
        replaySafe ? (int)status is 429 or 502 or 503 or 504 : (int)status == 429;

    private static TimeSpan Min(TimeSpan a, TimeSpan b) => a < b ? a : b;

    private static double NextDouble()
    {
#if NET
        return Random.Shared.NextDouble();
#else
        lock (s_random)
        {
            return s_random.NextDouble();
        }
#endif
    }
}

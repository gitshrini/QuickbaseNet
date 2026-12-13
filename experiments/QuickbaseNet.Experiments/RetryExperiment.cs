using System.Collections.Concurrent;
using System.Diagnostics;
using System.Text.Json.Nodes;

namespace QuickbaseNet.Experiments;

/// <summary>
/// Lesson 2. Runs 1, 2, 4 and 8 parallel jobs against one user token, first with a fixed
/// one-second retry delay, then with QuickbaseNet's RetryHandler (Retry-After, else jittered backoff).
/// The free plan allows 1,000 API calls a month, too few to reach the real limit of 100 requests
/// per 10 seconds, so this runs against <see cref="SimulatedQuickbase"/> enforcing that limit.
/// </summary>
internal static class RetryExperiment
{
    public sealed record Run(string Policy, int Jobs, int RequestsPerJob, int Attempts, int Throttled, int Failed, double Seconds, List<double> RetryAfterSeconds);

    public static async Task RunAsync(int requestsPerJob, CancellationToken ct)
    {
        const string tableId = "bsimulated";
        var runs = new List<Run>();

        foreach (var jobs in new[] { 1, 2, 4, 8 })
        {
            foreach (var policy in new[] { "fixed-1s", "quickbasenet" })
            {
                // A fresh simulated server per run, so runs do not share a rate-limit window.
                var counter = new CountingHandler { InnerHandler = new SimulatedQuickbase(records: 100, fields: 1, textLength: 10, byteBudget: int.MaxValue, rateLimit: 100) };
                HttpMessageHandler handler = policy == "fixed-1s"
                    ? new FixedDelayRetryHandler(TimeSpan.FromSeconds(1), 10) { InnerHandler = counter }
                    : new RetryHandler(new RetryOptions { MaxRetries = 10, MaxDelay = TimeSpan.FromSeconds(30) }) { InnerHandler = counter };
                using var raw = new RawApi(handler);

                var failed = 0;
                var watch = Stopwatch.StartNew();
                await Task.WhenAll(Enumerable.Range(0, jobs).Select(async _ =>
                {
                    for (var i = 0; i < requestsPerJob; i++)
                    {
                        var body = new JsonObject
                        {
                            ["from"] = tableId,
                            ["select"] = new JsonArray(3),
                            ["options"] = new JsonObject { ["top"] = 1 },
                        };
                        var (status, _, _) = await raw.PostStatusAsync("records/query", body, ct);
                        if ((int)status >= 400)
                        {
                            Interlocked.Increment(ref failed);
                        }
                    }
                }));
                watch.Stop();

                var run = new Run(policy, jobs, requestsPerJob, counter.Attempts, counter.Throttled, failed, Math.Round(watch.Elapsed.TotalSeconds, 1), counter.RetryAfter.Order().ToList());
                runs.Add(run);
                Console.WriteLine($"{policy,-12} jobs={jobs}: {run.Attempts} attempts, {run.Throttled} throttled, {run.Failed} failed, {run.Seconds}s");
            }
        }

        Env.Save("retry", runs);
    }

    /// <summary>Counts every attempt that reaches the network and every 429.</summary>
    private sealed class CountingHandler : DelegatingHandler
    {
        private int _attempts;
        private int _throttled;

        public int Attempts => _attempts;

        public int Throttled => _throttled;

        public ConcurrentBag<double> RetryAfter { get; } = [];

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _attempts);
            var response = await base.SendAsync(request, cancellationToken);
            if ((int)response.StatusCode == 429)
            {
                Interlocked.Increment(ref _throttled);
                if (response.Headers.RetryAfter?.Delta is { } delta)
                {
                    RetryAfter.Add(delta.TotalSeconds);
                }
            }

            return response;
        }
    }

    /// <summary>The common hand-written policy: retry 429 and 5xx after the same fixed delay.</summary>
    private sealed class FixedDelayRetryHandler(TimeSpan delay, int maxRetries) : DelegatingHandler
    {
        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            if (request.Content is not null)
            {
                await request.Content.LoadIntoBufferAsync(cancellationToken);
            }

            for (var attempt = 0; ; attempt++)
            {
                var response = await base.SendAsync(request, cancellationToken);
                if (attempt >= maxRetries || (int)response.StatusCode is not (429 or 502 or 503 or 504))
                {
                    return response;
                }

                response.Dispose();
                await Task.Delay(delay, cancellationToken);
            }
        }
    }
}

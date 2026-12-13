namespace QuickbaseNet.Experiments;

/// <summary>
/// Counts every request that reaches Quickbase. The free Builder plan allows 1,000 API calls a
/// month, so each command prints what it used and refuses to start past a per-command budget.
/// </summary>
internal sealed class CallCounter : DelegatingHandler
{
    private static int s_calls;

    public static int Calls => s_calls;

    public static int Budget { get; set; } = int.MaxValue;

    protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
    {
        if (Interlocked.Increment(ref s_calls) > Budget)
        {
            throw new InvalidOperationException($"Stopped at the call budget of {Budget}. Raise it with --budget if you have calls to spare this month.");
        }

        return base.SendAsync(request, cancellationToken);
    }
}

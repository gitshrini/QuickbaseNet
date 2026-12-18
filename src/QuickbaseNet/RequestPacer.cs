using System.Collections.Concurrent;
using System.Runtime.CompilerServices;

namespace QuickbaseNet;

// Sliding-window limit on request starts. Quickbase counts requests per user token, so every client in the process
// that uses the same realm and token shares one pacer. Pacers are kept per TimeProvider so tests with a fake clock
// never share state with real clients.
[System.Diagnostics.CodeAnalysis.SuppressMessage("Design", "CA1001", Justification = "Pacers live for the process; the semaphore never allocates a wait handle.")]
internal sealed class RequestPacer
{
    private static readonly TimeSpan s_window = TimeSpan.FromSeconds(10);
    private static readonly ConditionalWeakTable<TimeProvider, ConcurrentDictionary<string, RequestPacer>> s_pacers = new();

    private readonly int _limit;
    private readonly TimeProvider _time;
    private readonly Queue<long> _starts = new();
    private readonly SemaphoreSlim _gate = new(1, 1);

    private RequestPacer(int limit, TimeProvider time)
    {
        _limit = limit;
        _time = time;
    }

    public static RequestPacer For(string realm, string authorization, int limit, TimeProvider time) =>
        s_pacers.GetValue(time, static _ => new ConcurrentDictionary<string, RequestPacer>())
            .GetOrAdd(realm + "\n" + authorization + "\n" + limit.ToString(System.Globalization.CultureInfo.InvariantCulture), _ => new RequestPacer(limit, time));

    public async ValueTask WaitAsync(CancellationToken cancellationToken)
    {
        await _gate.WaitAsync(cancellationToken).ConfigureAwait(false);
        try
        {
            while (true)
            {
                var now = _time.GetTimestamp();
                while (_starts.Count > 0 && _time.GetElapsedTime(_starts.Peek(), now) >= s_window)
                {
                    _starts.Dequeue();
                }

                if (_starts.Count < _limit)
                {
                    _starts.Enqueue(now);
                    return;
                }

                var wait = s_window - _time.GetElapsedTime(_starts.Peek(), now);
#if NET
                await Task.Delay(wait, _time, cancellationToken).ConfigureAwait(false);
#else
                await _time.Delay(wait, cancellationToken).ConfigureAwait(false);
#endif
            }
        }
        finally
        {
            _gate.Release();
        }
    }
}

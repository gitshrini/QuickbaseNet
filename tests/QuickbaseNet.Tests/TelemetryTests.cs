using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Net;
using System.Net.Http.Headers;

namespace QuickbaseNet.Tests;

// Listeners are process-wide, so filter by a realm no other test uses.
public sealed class TelemetryTests
{
    private const string Realm = "telemetry-test";

    [Fact]
    public async Task Emits_a_client_span_per_call()
    {
        var spans = new List<Activity>();
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == QuickbaseTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a =>
            {
                if (a.GetTagItem("quickbase.realm") as string == Realm + ".quickbase.com")
                {
                    lock (spans)
                    {
                        spans.Add(a);
                    }
                }
            },
        };
        ActivitySource.AddActivityListener(listener);

        var handler = new FakeHandler().RespondJson(Responses.Page(1, 2, 2, 0));
        var qb = TestClient.Create(handler, o => o.Realm = Realm);
        await qb.Records.QueryAsync(new RecordQuery { From = "bqx7xre7m" }, TestContext.Current.CancellationToken);

        var span = Assert.Single(spans);
        Assert.Equal("Quickbase records.query", span.DisplayName);
        Assert.Equal(ActivityKind.Client, span.Kind);
        Assert.Equal("records.query", span.GetTagItem("quickbase.operation"));
        Assert.Equal("bqx7xre7m", span.GetTagItem("quickbase.table.id"));
        Assert.Equal(200, span.GetTagItem("http.response.status_code"));
    }

    [Fact]
    public async Task Failed_calls_mark_the_span_as_error()
    {
        Activity? span = null;
        using var listener = new ActivityListener
        {
            ShouldListenTo = s => s.Name == QuickbaseTelemetry.ActivitySourceName,
            Sample = (ref ActivityCreationOptions<ActivityContext> _) => ActivitySamplingResult.AllDataAndRecorded,
            ActivityStopped = a => span = a.GetTagItem("quickbase.realm") as string == Realm + "-err.quickbase.com" ? a : span,
        };
        ActivitySource.AddActivityListener(listener);

        var handler = new FakeHandler().Respond(HttpStatusCode.Forbidden, """{"message":"Access denied"}""");
        var qb = TestClient.Create(handler, o => o.Realm = Realm + "-err");
        await Assert.ThrowsAsync<QuickbaseException>(() => qb.Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.NotNull(span);
        Assert.Equal(ActivityStatusCode.Error, span.Status);
    }

    [Fact]
    public async Task Records_duration_and_records_returned()
    {
        var durations = new List<double>();
        var records = new List<long>();
        using var meters = Listen(
            (instrument, value, tags) =>
            {
                if (!HasRealm(tags, Realm + "-metrics.quickbase.com"))
                {
                    return;
                }

                if (instrument == "quickbase.client.request.duration")
                {
                    durations.Add(value);
                }
                else if (instrument == "quickbase.client.records.returned")
                {
                    records.Add((long)value);
                }
            });

        var handler = new FakeHandler().RespondJson(Responses.Page(1, 3, 3, 0));
        var qb = TestClient.Create(handler, o => o.Realm = Realm + "-metrics");
        await qb.Records.QueryAsync(new RecordQuery { From = "t" }, TestContext.Current.CancellationToken);

        Assert.Single(durations);
        Assert.Equal([3L], records);
    }

    [Fact]
    public async Task Counts_retries()
    {
        long retries = 0;
        using var meters = Listen((instrument, value, tags) =>
        {
            if (instrument == "quickbase.client.retries" && tags.ToArray().Any(t => t.Key == "http.response.status_code" && (int)t.Value! == 503))
            {
                Interlocked.Add(ref retries, (long)value);
            }
        });

        using var inner = new FakeHandler()
            .Respond(HttpStatusCode.ServiceUnavailable, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero))
            .RespondJson("{}");
        using var http = new HttpClient(new RetryHandler(null) { InnerHandler = inner });
        using var _ = await http.GetAsync("https://api.quickbase.com/v1/apps/a", TestContext.Current.CancellationToken);

        Assert.True(Interlocked.Read(ref retries) >= 1);
    }

    private static bool HasRealm(ReadOnlySpan<KeyValuePair<string, object?>> tags, string realm)
    {
        foreach (var tag in tags)
        {
            if (tag.Key == "quickbase.realm" && tag.Value as string == realm)
            {
                return true;
            }
        }

        return false;
    }

    private delegate void Measured(string instrument, double value, ReadOnlySpan<KeyValuePair<string, object?>> tags);

    private static MeterListener Listen(Measured onMeasure)
    {
        var listener = new MeterListener
        {
            InstrumentPublished = (instrument, l) =>
            {
                if (instrument.Meter.Name == QuickbaseTelemetry.MeterName)
                {
                    l.EnableMeasurementEvents(instrument);
                }
            },
        };
        listener.SetMeasurementEventCallback<double>((i, v, t, _) => onMeasure(i.Name, v, t));
        listener.SetMeasurementEventCallback<long>((i, v, t, _) => onMeasure(i.Name, v, t));
        listener.Start();
        return listener;
    }
}

using System.Diagnostics;
using System.Diagnostics.Metrics;
using System.Reflection;

namespace QuickbaseNet;

/// <summary>Names to pass to OpenTelemetry's <c>AddSource</c> and <c>AddMeter</c>.</summary>
public static class QuickbaseTelemetry
{
    /// <summary>Name of the <see cref="ActivitySource"/> that emits one span per API call.</summary>
    public const string ActivitySourceName = "QuickbaseNet";

    /// <summary>Name of the <see cref="System.Diagnostics.Metrics.Meter"/> that publishes request, retry and record counts.</summary>
    public const string MeterName = "QuickbaseNet";

    internal static readonly string Version = typeof(QuickbaseTelemetry).Assembly
        .GetCustomAttribute<AssemblyInformationalVersionAttribute>()?.InformationalVersion.Split('+')[0] ?? "0.0.0";

    internal static readonly ActivitySource Source = new(ActivitySourceName, Version);

    internal static readonly Meter Meter = new(MeterName, Version);

    internal static readonly Histogram<double> RequestDuration = Meter.CreateHistogram<double>(
        "quickbase.client.request.duration", unit: "s", description: "Duration of Quickbase API calls.");

    internal static readonly Counter<long> Retries = Meter.CreateCounter<long>(
        "quickbase.client.retries", unit: "{retry}", description: "Requests sent again after a throttled or failed response.");

    internal static readonly Counter<long> RecordsReturned = Meter.CreateCounter<long>(
        "quickbase.client.records.returned", unit: "{record}", description: "Records read from queries and reports.");
}

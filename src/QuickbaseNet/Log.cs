using System.Net;
using Microsoft.Extensions.Logging;

namespace QuickbaseNet;

internal static partial class Log
{
    [LoggerMessage(1, LogLevel.Debug, "Quickbase {Operation} returned {StatusCode} in {ElapsedMs:0} ms")]
    public static partial void RequestCompleted(ILogger logger, string operation, int statusCode, double elapsedMs);

    [LoggerMessage(2, LogLevel.Warning, "Quickbase {Operation} failed with {StatusCode}: {Message} (ray {RequestId})")]
    public static partial void RequestFailed(ILogger logger, string operation, HttpStatusCode? statusCode, string? message, string? requestId);

    [LoggerMessage(3, LogLevel.Information, "Quickbase answered {StatusCode}, retry {Attempt} of {MaxRetries} in {Delay}")]
    public static partial void RetryScheduled(ILogger logger, int statusCode, int attempt, int maxRetries, TimeSpan delay);

    [LoggerMessage(4, LogLevel.Debug, "Fetched {Count} of {Total} records at skip {Skip}")]
    public static partial void PageFetched(ILogger logger, int count, int total, int skip);

    [LoggerMessage(6, LogLevel.Information, "Quickbase connection failed ({Reason}), retry {Attempt} of {MaxRetries} in {Delay}")]
    public static partial void ConnectionRetryScheduled(ILogger logger, string reason, int attempt, int maxRetries, TimeSpan delay);

    [LoggerMessage(5, LogLevel.Information, "Upsert batch at row {Offset}: {Created} created, {Updated} updated, {Unchanged} unchanged, {Errors} line errors")]
    public static partial void BatchUpserted(ILogger logger, int offset, int created, int updated, int unchanged, int errors);
}

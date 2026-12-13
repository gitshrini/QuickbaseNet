using Microsoft.Azure.Functions.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.Logging;
using QuickbaseNet;

namespace FunctionsSync;

/// <summary>Copies Quickbase projects changed since the last run into Azure SQL every 15 minutes.</summary>
public sealed partial class SyncProjects(QuickbaseClient qb, ProjectStore store, IConfiguration config, ILogger<SyncProjects> logger)
{
    private const int BatchSize = 500;

    [Function(nameof(SyncProjects))]
    public async Task Run([TimerTrigger("0 */15 * * * *")] TimerInfo timer, CancellationToken cancellationToken)
    {
        var tableId = config["Quickbase:TableId"]!;
        var since = await store.GetWatermarkAsync(tableId, cancellationToken);

        // Page by key, not by offset. The sort is on Date Modified, which users change while we read:
        // an edit to a record we already read moves it to the end and shifts every later record back
        // one place, so skip-based paging would jump over one of them. The watermark then moves past
        // the skipped record and no later run asks for it again. Asking for "after the last record
        // received" instead is immune to records moving behind the cursor.
        //
        // Quickbase stores Date Modified to the millisecond but returns it rounded down to the second,
        // so a cursor taken from a returned row cannot tell apart the rows that share a second. The
        // loop therefore reads one whole second at a time, keyed on Record ID# inside it, and then
        // jumps to the next second that holds any change. Rows read twice are harmless because the
        // MERGE is idempotent.
        var second = TruncateToSecond(since);
        var cursorRid = 0L;
        var inSecond = true;
        var total = 0;

        while (true)
        {
            var query = inSecond
                ? new RecordQuery
                {
                    From = tableId,
                    Where = InSecond(second, cursorRid),
                    SortBy = [Sort.Asc(3)],
                    Options = new QueryOptions { Top = BatchSize },
                }
                : new RecordQuery
                {
                    From = tableId,
                    Where = Filter.Fid(2).OnOrAfter(second.AddSeconds(1)),
                    SortBy = [Sort.Asc(2), Sort.Asc(3)],
                    Options = new QueryOptions { Top = BatchSize },
                };

            // Quickbase can return fewer than Top records when it caps the response size, so a short
            // page does not mean the end. Only an empty page does.
            var page = await qb.Records.QueryAsync<Project>(query, cancellationToken);
            if (page.Records.Count == 0)
            {
                if (!inSecond)
                {
                    break;
                }

                inSecond = false;
                continue;
            }

            var last = page.Records[^1];
            if (inSecond)
            {
                cursorRid = last.Rid;
            }
            else
            {
                // Every second before the last row's is complete in this page. The last row's second
                // may be cut off, so read it again whole, by Record ID#.
                second = TruncateToSecond(last.Modified);
                cursorRid = 0;
                inSecond = true;
            }

            // Rows and watermark commit together, so a crash never skips records on the next run.
            await store.SaveAsync(tableId, page.Records, second, cancellationToken);
            total += page.Records.Count;
        }

        LogSynced(total, since, second);
    }

    /// <summary>Records modified within the second that starts at <paramref name="second"/>, after Record ID# <paramref name="rid"/>.</summary>
    internal static Filter InSecond(DateTimeOffset second, long rid) =>
        Filter.All(
            Filter.Fid(2).OnOrAfter(second),
            Filter.Fid(2).Before(second.AddSeconds(1)),
            Filter.Fid(3).Over(rid));

    internal static DateTimeOffset TruncateToSecond(DateTimeOffset value) =>
        new(value.UtcTicks - (value.UtcTicks % TimeSpan.TicksPerSecond), TimeSpan.Zero);

    [LoggerMessage(LogLevel.Information, "Synced {Count} projects changed since {Since:O}. Next run starts at {Watermark:O}")]
    private partial void LogSynced(int count, DateTimeOffset since, DateTimeOffset watermark);
}

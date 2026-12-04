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
        // The first page starts at the watermark itself (OnOrAfter, rid > 0): two edits in the same
        // millisecond as the watermark would otherwise be lost. Re-reading the boundary record is
        // harmless because the MERGE is idempotent.
        var cursorModified = since;
        var cursorRid = 0L;
        var total = 0;

        while (true)
        {
            var query = new RecordQuery
            {
                From = tableId,
                Where = After(cursorModified, cursorRid),
                SortBy = [Sort.Asc(2), Sort.Asc(3)],
                Options = new QueryOptions { Top = BatchSize },
            };

            // Quickbase can return fewer than Top records when it caps the response size, so a short
            // page does not mean the end. Only an empty page does.
            var page = await qb.Records.QueryAsync<Project>(query, cancellationToken);
            if (page.Records.Count == 0)
            {
                break;
            }

            var last = page.Records[^1];
            cursorModified = last.Modified;
            cursorRid = last.Rid;

            // Rows and watermark commit together, so a crash never skips records on the next run.
            await store.SaveAsync(tableId, page.Records, cursorModified, cancellationToken);
            total += page.Records.Count;
        }

        LogSynced(total, since, cursorModified);
    }

    /// <summary>Records that sort after (modified, rid) in Date Modified, Record ID# order.</summary>
    /// <remarks>
    /// Written as "modified on or after the cursor, and either modified later or a higher rid" so the
    /// query only compares timestamps with OAF and AF, never with an exact match.
    /// </remarks>
    internal static Filter After(DateTimeOffset modified, long rid) =>
        Filter.Fid(2).OnOrAfter(modified).And(Filter.Any(Filter.Fid(2).After(modified), Filter.Fid(3).Over(rid)));

    [LoggerMessage(LogLevel.Information, "Synced {Count} projects changed since {Since:O}. Next run starts at {Watermark:O}")]
    private partial void LogSynced(int count, DateTimeOffset since, DateTimeOffset watermark);
}

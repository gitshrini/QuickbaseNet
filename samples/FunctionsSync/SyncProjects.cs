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

        // OnOrAfter rather than After: two edits in the same millisecond as the watermark would
        // otherwise be lost. Re-reading the boundary record is harmless because the MERGE is idempotent.
        // A record edited while we page moves to the end of the sort order and is picked up next run.
        var query = new RecordQuery
        {
            From = tableId,
            Where = Filter.Fid(2).OnOrAfter(since),
            SortBy = [Sort.Asc(2), Sort.Asc(3)],
            Options = new QueryOptions { Top = BatchSize },
        };

        var batch = new List<Project>(BatchSize);
        var watermark = since;
        var total = 0;

        await foreach (var project in qb.Records.QueryAllAsync<Project>(query, cancellationToken))
        {
            batch.Add(project);
            watermark = project.Modified > watermark ? project.Modified : watermark;

            if (batch.Count == BatchSize)
            {
                await store.SaveAsync(tableId, batch, watermark, cancellationToken);
                total += batch.Count;
                batch.Clear();
            }
        }

        if (batch.Count > 0)
        {
            await store.SaveAsync(tableId, batch, watermark, cancellationToken);
            total += batch.Count;
        }

        LogSynced(total, since, watermark);
    }

    [LoggerMessage(LogLevel.Information, "Synced {Count} projects changed since {Since:O}. Next run starts at {Watermark:O}")]
    private partial void LogSynced(int count, DateTimeOffset since, DateTimeOffset watermark);
}

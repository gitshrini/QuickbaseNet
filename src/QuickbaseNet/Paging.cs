using System.Runtime.CompilerServices;
using Microsoft.Extensions.Logging;

namespace QuickbaseNet;

internal static class Paging
{
    public static async IAsyncEnumerable<Record> ReadAllAsync(
        Func<int, CancellationToken, Task<RecordPage<Record>>> fetch,
        int skip,
        ILogger logger,
        [EnumeratorCancellation] CancellationToken cancellationToken)
    {
        while (true)
        {
            var page = await fetch(skip, cancellationToken).ConfigureAwait(false);
            Log.PageFetched(logger, page.Records.Count, page.TotalRecords, skip);

            foreach (var record in page.Records)
            {
                yield return record;
            }

            // Quickbase caps a response by payload size as well as by top, so a page can come back
            // short while more records remain. Move by what arrived, never by the page size asked for.
            skip += page.Records.Count;
            if (page.Records.Count == 0 || skip >= page.TotalRecords)
            {
                yield break;
            }
        }
    }
}

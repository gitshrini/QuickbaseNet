namespace QuickbaseNet;

/// <summary>Options for <see cref="RecordsClient.UpsertAsync(string, IEnumerable{RecordData}, UpsertOptions?, CancellationToken)"/>.</summary>
public sealed record UpsertOptions
{
    internal static readonly UpsertOptions Default = new();

    /// <summary>Unique field used to match existing records.</summary>
    /// <remarks>Quickbase uses the table's key field when this is null.</remarks>
    public int? MergeFieldId { get; init; }

    /// <summary>Fids to return for every created or updated record.</summary>
    public IReadOnlyList<int>? FieldsToReturn { get; init; }

    /// <summary>Most records sent per request.</summary>
    /// <remarks>A batch is sent early when the next row would push it over <see cref="MaxRequestBytes"/>.</remarks>
    public int BatchSize { get; init; } = 1000;

    /// <summary>Largest request body to send, in bytes.</summary>
    /// <remarks>
    /// Quickbase rejects upserts over 25 MB. The default leaves headroom for headers and for the difference between
    /// decimal and binary megabytes. Wide rows and file attachments make batches split before <see cref="BatchSize"/>.
    /// </remarks>
    public int MaxRequestBytes { get; init; } = DefaultMaxRequestBytes;

    internal const int DefaultMaxRequestBytes = 24_000_000;

    /// <summary>Most batches to have in flight at once.</summary>
    /// <remarks>
    /// Values above 1 require <see cref="MergeFieldId"/>, because batches finish out of order and a failure can leave
    /// saved rows after the resume point. Requests stay under <see cref="QuickbaseOptions.MaxRequestsPerTenSeconds"/>
    /// whatever this is set to. Between 2 and 4 is usually enough to saturate a token.
    /// </remarks>
    public int MaxParallelBatches { get; init; } = 1;

    /// <summary>Zero-based index of the first input row to send. Rows before it are read and skipped.</summary>
    /// <remarks>Set it to the last <see cref="UpsertCheckpoint.NextRow"/> you saved to resume a run that stopped.</remarks>
    public int StartAtRow { get; init; }

    /// <summary>Called after each batch is saved, in input order, with a checkpoint to persist.</summary>
    /// <remarks>
    /// Calls never overlap. A batch that finishes while an earlier one is still running is reported once the earlier one
    /// is saved. An exception from the callback stops the upsert.
    /// </remarks>
    public Func<UpsertCheckpoint, CancellationToken, Task>? OnBatchSaved { get; init; }

    /// <summary>Send null values, which clears those fields.</summary>
    /// <remarks>Off by default so partial objects never wipe data.</remarks>
    public bool WriteNulls { get; init; }
}

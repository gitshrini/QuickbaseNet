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
    public int BatchSize { get; init; } = 1000;

    /// <summary>Largest request body in bytes. Quickbase rejects upserts over 25 MB.</summary>
    public int MaxRequestBytes { get; init; } = DefaultMaxRequestBytes;

    internal const int DefaultMaxRequestBytes = 24_000_000;

    /// <summary>Most batches in flight at once. Values above 1 require <see cref="MergeFieldId"/>.</summary>
    public int MaxParallelBatches { get; init; } = 1;

    /// <summary>Zero-based index of the first row to send. Pass a saved <see cref="UpsertCheckpoint.NextRow"/> to resume.</summary>
    public int StartAtRow { get; init; }

    /// <summary>Called after each batch is saved, in input order and never concurrently. Throwing stops the upsert.</summary>
    public Func<UpsertCheckpoint, CancellationToken, Task>? OnBatchSaved { get; init; }

    /// <summary>Send null values, which clears those fields.</summary>
    /// <remarks>Off by default so partial objects never wipe data.</remarks>
    public bool WriteNulls { get; init; }
}

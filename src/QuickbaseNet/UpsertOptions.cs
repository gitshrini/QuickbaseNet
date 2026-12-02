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

    /// <summary>Records sent per request.</summary>
    public int BatchSize { get; init; } = 1000;

    /// <summary>Send null values, which clears those fields.</summary>
    /// <remarks>Off by default so partial objects never wipe data.</remarks>
    public bool WriteNulls { get; init; }
}

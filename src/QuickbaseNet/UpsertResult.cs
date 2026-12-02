namespace QuickbaseNet;

/// <summary>Outcome of an upsert across all batches.</summary>
public sealed class UpsertResult
{
    /// <summary>Creates a result.</summary>
    public UpsertResult(
        IReadOnlyList<long> createdRecordIds,
        IReadOnlyList<long> updatedRecordIds,
        IReadOnlyList<long> unchangedRecordIds,
        int totalProcessed,
        IReadOnlyDictionary<int, IReadOnlyList<string>> lineErrors,
        IReadOnlyList<Record> records)
    {
        CreatedRecordIds = createdRecordIds;
        UpdatedRecordIds = updatedRecordIds;
        UnchangedRecordIds = unchangedRecordIds;
        TotalProcessed = totalProcessed;
        LineErrors = lineErrors;
        Records = records;
    }

    /// <summary>Record IDs of new records.</summary>
    public IReadOnlyList<long> CreatedRecordIds { get; }

    /// <summary>Record IDs of records that changed.</summary>
    public IReadOnlyList<long> UpdatedRecordIds { get; }

    /// <summary>Record IDs of records that matched but already held the same values.</summary>
    public IReadOnlyList<long> UnchangedRecordIds { get; }

    /// <summary>Records Quickbase processed, including ones with errors.</summary>
    public int TotalProcessed { get; }

    /// <summary>Errors by 1-based row number in the input you passed in, across all batches.</summary>
    public IReadOnlyDictionary<int, IReadOnlyList<string>> LineErrors { get; }

    /// <summary>Values of <see cref="UpsertOptions.FieldsToReturn"/> for each processed record.</summary>
    public IReadOnlyList<Record> Records { get; }

    /// <summary>Whether any row was rejected.</summary>
    public bool HasErrors => LineErrors.Count > 0;
}

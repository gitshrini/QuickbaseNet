namespace QuickbaseNet.Json;

internal sealed class UpsertRequest
{
    public required string To { get; init; }

    public required List<RecordData> Data { get; init; }

    public int? MergeFieldId { get; init; }

    public IReadOnlyList<int>? FieldsToReturn { get; init; }
}

internal sealed class UpsertResponse
{
    public List<Record> Data { get; init; } = [];

    public UpsertMetadata Metadata { get; init; } = new();
}

internal sealed class UpsertMetadata
{
    public List<long> CreatedRecordIds { get; init; } = [];

    public List<long> UpdatedRecordIds { get; init; } = [];

    public List<long> UnchangedRecordIds { get; init; } = [];

    public int TotalNumberOfRecordsProcessed { get; init; }

    public Dictionary<int, List<string>>? LineErrors { get; init; }
}

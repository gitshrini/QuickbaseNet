namespace QuickbaseNet.Json;

internal sealed class QueryResponse
{
    public List<Record> Data { get; init; } = [];

    public List<ResultField> Fields { get; init; } = [];

    public QueryMetadata Metadata { get; init; } = new();
}

internal sealed class QueryMetadata
{
    public int TotalRecords { get; init; }

    public int NumRecords { get; init; }

    public int Skip { get; init; }
}

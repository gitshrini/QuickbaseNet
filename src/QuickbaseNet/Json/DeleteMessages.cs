namespace QuickbaseNet.Json;

internal sealed class DeleteRequest
{
    public required string From { get; init; }

    public required string Where { get; init; }
}

internal sealed class DeleteResponse
{
    public int NumberDeleted { get; init; }
}

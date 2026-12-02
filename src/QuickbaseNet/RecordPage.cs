namespace QuickbaseNet;

/// <summary>One page of query or report results.</summary>
/// <typeparam name="T"><see cref="Record"/> or a mapped type.</typeparam>
/// <param name="Records">Records in this page.</param>
/// <param name="Fields">Fields present in the records.</param>
/// <param name="TotalRecords">Records matching the query across all pages.</param>
/// <param name="Skip">Records skipped before this page.</param>
public sealed record RecordPage<T>(IReadOnlyList<T> Records, IReadOnlyList<ResultField> Fields, int TotalRecords, int Skip)
{
    /// <summary>Whether more records exist after this page.</summary>
    public bool HasMore => Records.Count > 0 && Skip + Records.Count < TotalRecords;
}

/// <summary>Field description included with query results.</summary>
/// <param name="Id">Fid.</param>
/// <param name="Label">Field label.</param>
/// <param name="Type">Quickbase field type such as <c>text</c>, <c>numeric</c> or <c>date</c>.</param>
public sealed record ResultField(int Id, string Label, string Type);

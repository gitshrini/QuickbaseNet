using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>Body of <c>POST /records/query</c>.</summary>
public sealed record RecordQuery
{
    /// <summary>Table dbid to query.</summary>
    public required string From { get; init; }

    /// <summary>Fids to return.</summary>
    /// <remarks>Quickbase returns the table's default columns when this is null.</remarks>
    public IReadOnlyList<int>? Select { get; init; }

    /// <summary>Filter in Quickbase query syntax. Build one with <see cref="Filter"/>.</summary>
    public string? Where { get; init; }

    /// <summary>Sort order.</summary>
    /// <remarks>Quickbase uses the table's default sort when this is null.</remarks>
    public IReadOnlyList<Sort>? SortBy { get; init; }

    /// <summary>Grouping applied before sorting.</summary>
    public IReadOnlyList<GroupBy>? GroupBy { get; init; }

    /// <summary>Paging and comparison options.</summary>
    public QueryOptions? Options { get; init; }
}

/// <summary>Options for a record query.</summary>
public sealed record QueryOptions
{
    /// <summary>Records to skip before the first one returned.</summary>
    public int? Skip { get; init; }

    /// <summary>Most records to return.</summary>
    /// <remarks>Quickbase can still return fewer.</remarks>
    public int? Top { get; init; }

    /// <summary>Compare date/time values in the app's time zone instead of UTC.</summary>
    public bool? CompareWithAppLocalTime { get; init; }
}

/// <summary>One sort key.</summary>
/// <param name="FieldId">Fid to sort on.</param>
/// <param name="Order">Direction.</param>
public sealed record Sort(int FieldId, SortOrder Order)
{
    /// <summary>Sorts ascending on a field.</summary>
    public static Sort Asc(int fid) => new(fid, SortOrder.Ascending);

    /// <summary>Sorts descending on a field.</summary>
    public static Sort Desc(int fid) => new(fid, SortOrder.Descending);
}

/// <summary>Sort direction.</summary>
[JsonConverter(typeof(JsonStringEnumConverter<SortOrder>))]
public enum SortOrder
{
    /// <summary>Smallest first.</summary>
    [JsonStringEnumMemberName("ASC")]
    Ascending,

    /// <summary>Largest first.</summary>
    [JsonStringEnumMemberName("DESC")]
    Descending,
}

/// <summary>One grouping key.</summary>
/// <param name="FieldId">Fid to group on.</param>
/// <param name="Grouping">Quickbase grouping name such as <c>equal-values</c>, <c>first-word</c> or <c>month</c>.</param>
public sealed record GroupBy(int FieldId, string Grouping = "equal-values");

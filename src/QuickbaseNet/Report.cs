namespace QuickbaseNet;

/// <summary>Report metadata returned by <c>GET /reports</c>.</summary>
public sealed class Report
{
    /// <summary>Report ID, unique within the table.</summary>
    public string Id { get; init; } = "";

    /// <summary>Report name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Report type.</summary>
    public string Type { get; init; } = "";

    /// <summary>Report description.</summary>
    public string? Description { get; init; }
}

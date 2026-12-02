using System.Text.Json;

namespace QuickbaseNet.Tests.Mapping;

public sealed partial class Project
{
    [Fid(3)]
    public long Rid { get; set; }

    [Fid(6)]
    public string? Name { get; set; }

    [Fid(7)]
    public decimal Budget { get; set; }

    [Fid(8)]
    public DateOnly? Due { get; set; }

    [Fid(9)]
    public bool Active { get; set; }

    [Fid(10)]
    public int? Priority { get; set; }

    [Fid(11)]
    public double Score { get; set; }

    [Fid(12)]
    public DateTimeOffset? Kickoff { get; set; }

    [Fid(13)]
    public DateTime Reviewed { get; set; }

    [Fid(14)]
    public string[]? Tags { get; set; }

    [Fid(15)]
    public JsonElement Owner { get; set; }

    [Fid(2, ReadOnly = true)]
    public DateTimeOffset? Modified { get; set; }

    [Fid(20, ReadOnly = true)]
    public decimal? Total { get; set; }

    public string? NotMapped { get; set; }
}

public sealed partial record Milestone
{
    [Fid(3)]
    public long Rid { get; init; }

    [Fid(6)]
    public string Title { get; init; } = "";
}

public partial struct Hours
{
    [Fid(3)]
    public long Rid { get; set; }

    [Fid(7)]
    public decimal? Logged { get; set; }
}

public static partial class Outer
{
    public partial class Nested
    {
        [Fid(6)]
        public string? Name { get; set; }
    }
}

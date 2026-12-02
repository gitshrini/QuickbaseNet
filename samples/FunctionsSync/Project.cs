using QuickbaseNet;

namespace FunctionsSync;

// Fids match a typical Projects table. Change them to match yours.
public sealed partial class Project
{
    [Fid(3)]
    public long Rid { get; set; }

    [Fid(2, ReadOnly = true)]
    public DateTimeOffset Modified { get; set; }

    [Fid(6)]
    public string? Name { get; set; }

    [Fid(7)]
    public string? Status { get; set; }

    [Fid(8)]
    public decimal? Budget { get; set; }

    [Fid(9)]
    public DateOnly? Due { get; set; }
}

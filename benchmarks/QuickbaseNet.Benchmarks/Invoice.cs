namespace QuickbaseNet.Benchmarks;

public sealed partial class Invoice
{
    [Fid(3)]
    public long Rid { get; set; }

    [Fid(6)]
    public string? Number { get; set; }

    [Fid(7)]
    public string? Customer { get; set; }

    [Fid(8)]
    public decimal Amount { get; set; }

    [Fid(9)]
    public DateOnly? Issued { get; set; }

    [Fid(10)]
    public DateTimeOffset? Paid { get; set; }

    [Fid(11)]
    public bool Disputed { get; set; }

    [Fid(12)]
    public int? Terms { get; set; }
}

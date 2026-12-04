namespace QuickbaseNet.AI;

/// <summary>Controls which Quickbase tools are created and what they may touch.</summary>
public sealed class QuickbaseToolOptions
{
    /// <summary>Records a query returns when the model does not ask for a number.</summary>
    public const int DefaultTop = 25;

    /// <summary>
    /// App IDs the tools may read. Required. Tables outside these apps are refused before any record call is made.
    /// </summary>
    public IList<string> Apps { get; } = [];

    /// <summary>Adds the upsert and delete tools. Off by default, so the model can only read.</summary>
    public bool AllowWrites { get; set; }

    /// <summary>
    /// Wraps the write tools in <c>ApprovalRequiredAIFunction</c> so the host has to approve each call. On by default.
    /// </summary>
    public bool RequireApprovalForWrites { get; set; } = true;

    /// <summary>Most records one call can read or write. Defaults to 100.</summary>
    public int MaxRecords { get; set; } = 100;

    /// <summary>Text values longer than this are cut before they reach the model. Defaults to 1,000 characters.</summary>
    public int MaxTextLength { get; set; } = 1000;

    /// <summary>
    /// Prefix for every tool name. Defaults to <c>quickbase_</c>. Change it when one chat uses tools for two realms.
    /// </summary>
    public string NamePrefix { get; set; } = "quickbase_";
}

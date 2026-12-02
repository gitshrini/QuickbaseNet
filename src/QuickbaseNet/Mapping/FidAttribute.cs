namespace QuickbaseNet;

/// <summary>Maps a property to a Quickbase field ID.</summary>
/// <param name="id">The field ID (fid).</param>
/// <example><code>[Fid(6)] public string? Name { get; set; }</code></example>
[AttributeUsage(AttributeTargets.Property, AllowMultiple = false, Inherited = true)]
public sealed class FidAttribute(int id) : Attribute
{
    /// <summary>The field ID.</summary>
    public int Id { get; } = id;

    /// <summary>Read the field but never write it, for lookups, formulas and summaries.</summary>
    public bool ReadOnly { get; set; }
}

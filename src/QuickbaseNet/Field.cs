using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>Field definition returned by <c>GET /fields</c>.</summary>
public sealed class Field
{
    /// <summary>Fid.</summary>
    public int Id { get; init; }

    /// <summary>Field label.</summary>
    public string Label { get; init; } = "";

    /// <summary>Quickbase field type such as <c>text</c>, <c>numeric</c> or <c>timestamp</c>.</summary>
    public string FieldType { get; init; } = "";

    /// <summary><c>lookup</c>, <c>formula</c>, <c>summary</c> or empty for a regular field.</summary>
    public string? Mode { get; init; }

    /// <summary>Whether a value is required.</summary>
    public bool Required { get; init; }

    /// <summary>Whether values must be unique.</summary>
    public bool Unique { get; init; }

    /// <summary>Whether the field shows on new reports by default.</summary>
    public bool AppearsByDefault { get; init; }

    /// <summary>Whether the field is searchable.</summary>
    public bool FindEnabled { get; init; }

    /// <summary>Whether changes are written to the audit log.</summary>
    public bool Audited { get; init; }

    /// <summary>Help text shown to users.</summary>
    public string? FieldHelp { get; init; }

    /// <summary>Type-specific settings such as formula text or choices.</summary>
    public JsonElement? Properties { get; init; }

    /// <summary>Whether Quickbase computes the value, so writes to it are rejected.</summary>
    [JsonIgnore]
    public bool IsReadOnly => Mode is "lookup" or "formula" or "summary" || Id is 1 or 2 or 4 or 5;

    /// <summary>Properties this version of the library does not model yet.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? ExtensionData { get; set; }
}

using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>Table properties returned by the tables endpoints.</summary>
public sealed class Table
{
    /// <summary>Table dbid.</summary>
    public string Id { get; init; } = "";

    /// <summary>Table name.</summary>
    public string Name { get; init; } = "";

    /// <summary>Table alias such as <c>_DBID_PROJECTS</c>.</summary>
    public string? Alias { get; init; }

    /// <summary>Table description.</summary>
    public string? Description { get; init; }

    /// <summary>When the table was created.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>When the table was last changed.</summary>
    public DateTimeOffset? Updated { get; init; }

    /// <summary>Record ID# the next new record will get.</summary>
    public long? NextRecordId { get; init; }

    /// <summary>Fid the next new field will get.</summary>
    public int? NextFieldId { get; init; }

    /// <summary>Fid used for the default sort.</summary>
    public int? DefaultSortFieldId { get; init; }

    /// <summary>Direction of the default sort, <c>ASC</c> or <c>DESC</c>.</summary>
    public string? DefaultSortOrder { get; init; }

    /// <summary>Fid of the key field.</summary>
    /// <remarks>Upserts merge on it when no merge field is given.</remarks>
    public int? KeyFieldId { get; init; }

    /// <summary>Singular record name such as <c>Project</c>.</summary>
    public string? SingleRecordName { get; init; }

    /// <summary>Plural record name such as <c>Projects</c>.</summary>
    public string? PluralRecordName { get; init; }

    /// <summary>Size limit as text, such as <c>500 MB</c>.</summary>
    public string? SizeLimit { get; init; }

    /// <summary>Space used as text.</summary>
    public string? SpaceUsed { get; init; }

    /// <summary>Space remaining as text.</summary>
    public string? SpaceRemaining { get; init; }

    /// <summary>Properties this version of the library does not model yet.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? ExtensionData { get; set; }
}

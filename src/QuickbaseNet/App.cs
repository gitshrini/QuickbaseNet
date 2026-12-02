using System.Text.Json;
using System.Text.Json.Serialization;

namespace QuickbaseNet;

/// <summary>App properties returned by <c>GET /apps/{appId}</c>.</summary>
public sealed class App
{
    /// <summary>App dbid.</summary>
    public string Id { get; init; } = "";

    /// <summary>App name.</summary>
    public string Name { get; init; } = "";

    /// <summary>App description.</summary>
    public string? Description { get; init; }

    /// <summary>When the app was created.</summary>
    public DateTimeOffset? Created { get; init; }

    /// <summary>When the app was last changed.</summary>
    public DateTimeOffset? Updated { get; init; }

    /// <summary>Date format set for the app, such as <c>MM-DD-YYYY</c>.</summary>
    public string? DateFormat { get; init; }

    /// <summary>Time zone set for the app.</summary>
    public string? TimeZone { get; init; }

    /// <summary>Whether everyone on the internet can open the app.</summary>
    public bool? HasEveryoneOnTheInternet { get; init; }

    /// <summary>Properties this version of the library does not model yet.</summary>
    [JsonExtensionData]
    public IDictionary<string, JsonElement>? ExtensionData { get; set; }
}

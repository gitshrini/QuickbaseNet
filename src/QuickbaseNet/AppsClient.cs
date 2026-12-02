using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Operations on apps.</summary>
public sealed class AppsClient
{
    private readonly ApiConnection _api;

    internal AppsClient(ApiConnection api) => _api = api;

    /// <summary>Gets an app's properties.</summary>
    public Task<App> GetAsync(string appId, CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(appId);
        return _api.SendAsync("apps.get", null, HttpMethod.Get, "apps/" + Uri.EscapeDataString(appId), null, QuickbaseJsonContext.Default.App, cancellationToken);
    }
}

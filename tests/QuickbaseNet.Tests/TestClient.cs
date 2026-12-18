namespace QuickbaseNet.Tests;

internal static class TestClient
{
    public static QuickbaseClient Create(FakeHandler handler, Action<QuickbaseOptions>? configure = null)
    {
        // Pacing is process-wide per token; the suite would throttle itself.
        var options = new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc", MaxRequestsPerTenSeconds = 0 };
        configure?.Invoke(options);
        return new QuickbaseClient(new HttpClient(handler), options);
    }
}

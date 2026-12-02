namespace QuickbaseNet.Tests;

internal static class TestClient
{
    public static QuickbaseClient Create(FakeHandler handler, Action<QuickbaseOptions>? configure = null)
    {
        var options = new QuickbaseOptions { Realm = "acme", UserToken = "b1234_abc" };
        configure?.Invoke(options);
        return new QuickbaseClient(new HttpClient(handler), options);
    }
}

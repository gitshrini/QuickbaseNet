namespace QuickbaseNet.Experiments;

internal static class Clients
{
    // Retries sit above the counter, so a retried request counts as two calls, as Quickbase counts it.
    public static HttpMessageHandler Pipeline() =>
        new RetryHandler { InnerHandler = new CallCounter { InnerHandler = new SocketsHttpHandler() } };

    public static QuickbaseClient Library()
    {
        var http = new HttpClient(Pipeline()) { BaseAddress = new Uri("https://api.quickbase.com/v1/"), Timeout = TimeSpan.FromMinutes(5) };
        return new QuickbaseClient(http, new QuickbaseOptions
        {
            Realm = Env.Realm,
            UserToken = Env.Token,
            UserAgent = "QuickbaseNet.Experiments/1.0",
        });
    }
}

namespace QuickbaseNet.Experiments;

internal static class Clients
{
    public static QuickbaseClient Library() => new(new QuickbaseOptions
    {
        Realm = Env.Realm,
        UserToken = Env.Token,
        UserAgent = "QuickbaseNet.Experiments/1.0",
    });
}

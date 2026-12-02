namespace QuickbaseNet.IntegrationTests;

// Integration tests talk to a real realm and skip unless these are set:
//   QB_REALM     realm name, such as "acme"
//   QB_TOKEN     user token with access to the table
//   QB_TABLE_ID  dbid of a table the token can read
// QB_ALLOW_WRITES=1 also runs the test that creates and deletes a record.
internal static class LiveRealm
{
    public static string? Realm => Environment.GetEnvironmentVariable("QB_REALM");

    public static string? Token => Environment.GetEnvironmentVariable("QB_TOKEN");

    public static string TableId => Environment.GetEnvironmentVariable("QB_TABLE_ID")!;

    public static bool AllowWrites => Environment.GetEnvironmentVariable("QB_ALLOW_WRITES") == "1";

    public static QuickbaseClient Connect()
    {
        Assert.SkipWhen(
            string.IsNullOrEmpty(Realm) || string.IsNullOrEmpty(Token) || string.IsNullOrEmpty(TableId),
            "Set QB_REALM, QB_TOKEN and QB_TABLE_ID to run integration tests.");

        return new QuickbaseClient(new QuickbaseOptions { Realm = Realm!, UserToken = Token, UserAgent = "QuickbaseNet.IntegrationTests" });
    }
}

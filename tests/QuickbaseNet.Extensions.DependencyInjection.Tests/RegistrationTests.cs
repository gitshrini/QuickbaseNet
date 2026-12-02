using System.Net;
using System.Net.Http.Headers;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Options;
using QuickbaseNet.Tests;

namespace QuickbaseNet.Extensions.DependencyInjection.Tests;

public sealed class RegistrationTests
{
    private const string AppJson = """{"id":"a","name":"App"}""";

    [Fact]
    public async Task Binds_configuration_and_sends_through_the_factory_client()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var services = new ServiceCollection();
        services.AddQuickbase(Config(("Quickbase:Realm", "acme"), ("Quickbase:UserToken", "b1234")).GetSection("Quickbase"))
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var qb = provider.GetRequiredService<QuickbaseClient>();
        await qb.Apps.GetAsync("a", TestContext.Current.CancellationToken);

        var request = Assert.Single(handler.Requests);
        Assert.Equal("acme.quickbase.com", request.Headers["QB-Realm-Hostname"]);
        Assert.Equal("QB-USER-TOKEN b1234", request.Headers["Authorization"]);
    }

    [Fact]
    public void Binds_every_setting()
    {
        var services = new ServiceCollection();
        services.AddQuickbase(Config(
            ("Quickbase:Realm", "acme"),
            ("Quickbase:TempToken", "temp"),
            ("Quickbase:UserAgent", "Sync/1.0"),
            ("Quickbase:BaseAddress", "https://proxy.example.com/qb/v1/"),
            ("Quickbase:Timeout", "00:00:45"),
            ("Quickbase:Retry:MaxRetries", "5"),
            ("Quickbase:Retry:BaseDelay", "00:00:02"),
            ("Quickbase:Retry:MaxDelay", "00:01:00")).GetSection("Quickbase"));

        using var provider = services.BuildServiceProvider();
        var options = provider.GetRequiredService<IOptions<QuickbaseOptions>>().Value;

        Assert.Equal("temp", options.TempToken);
        Assert.Equal("Sync/1.0", options.UserAgent);
        Assert.Equal(new Uri("https://proxy.example.com/qb/v1/"), options.BaseAddress);
        Assert.Equal(TimeSpan.FromSeconds(45), options.Timeout);
        Assert.Equal(5, options.Retry.MaxRetries);
        Assert.Equal(TimeSpan.FromSeconds(2), options.Retry.BaseDelay);
        Assert.Equal(TimeSpan.FromMinutes(1), options.Retry.MaxDelay);
    }

    [Fact]
    public void Bad_values_name_the_setting()
    {
        var services = new ServiceCollection();
        services.AddQuickbase(Config(("Quickbase:Realm", "acme"), ("Quickbase:UserToken", "t"), ("Quickbase:Retry:MaxRetries", "lots")).GetSection("Quickbase"));

        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<InvalidOperationException>(() => provider.GetRequiredService<IOptions<QuickbaseOptions>>().Value);
        Assert.Contains("Quickbase:Retry:MaxRetries", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_runs_at_startup()
    {
        var services = new ServiceCollection();
        services.AddQuickbase(o => o.UserToken = "t");

        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("Realm is required", ex.Message, StringComparison.Ordinal);
    }

    [Theory]
    [InlineData(null, null)]
    [InlineData("user", "temp")]
    public void Validation_requires_exactly_one_token(string? user, string? temp)
    {
        var services = new ServiceCollection();
        services.AddQuickbase(o => (o.Realm, o.UserToken, o.TempToken) = ("acme", user, temp));

        using var provider = services.BuildServiceProvider();

        var ex = Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
        Assert.Contains("exactly one of UserToken, TempToken or TokenSource", ex.Message, StringComparison.Ordinal);
    }

    [Fact]
    public void Validation_checks_retry_limits()
    {
        var services = new ServiceCollection();
        services.AddQuickbase(o =>
        {
            (o.Realm, o.UserToken) = ("acme", "t");
            o.Retry.MaxDelay = TimeSpan.FromMilliseconds(10);
        });

        using var provider = services.BuildServiceProvider();

        Assert.Throws<OptionsValidationException>(() => provider.GetRequiredService<IStartupValidator>().Validate());
    }

    [Fact]
    public async Task Named_clients_resolve_by_key_and_through_the_factory()
    {
        var east = new FakeHandler().RespondJson(AppJson).RespondJson(AppJson);
        var west = new FakeHandler().RespondJson(AppJson);
        var services = new ServiceCollection();
        services.AddQuickbase("east", o => (o.Realm, o.UserToken) = ("acme-east", "e")).ConfigurePrimaryHttpMessageHandler(() => east);
        services.AddQuickbase("west", o => (o.Realm, o.UserToken) = ("acme-west", "w")).ConfigurePrimaryHttpMessageHandler(() => west);

        await using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();

        await provider.GetRequiredKeyedService<QuickbaseClient>("east").Apps.GetAsync("a", TestContext.Current.CancellationToken);
        await provider.GetRequiredKeyedService<QuickbaseClient>("west").Apps.GetAsync("a", TestContext.Current.CancellationToken);
        await provider.GetRequiredService<QuickbaseClientFactory>().Create("east").Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.All(east.Requests, r => Assert.Equal("acme-east.quickbase.com", r.Headers["QB-Realm-Hostname"]));
        Assert.Equal("acme-west.quickbase.com", Assert.Single(west.Requests).Headers["QB-Realm-Hostname"]);
        Assert.Equal(2, east.Requests.Count);
        Assert.Null(provider.GetService<QuickbaseClient>());
    }

    [Fact]
    public async Task Retry_handler_is_attached_by_default()
    {
        var handler = new FakeHandler()
            .Respond(HttpStatusCode.TooManyRequests, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero))
            .RespondJson(AppJson);
        var services = new ServiceCollection();
        services.AddQuickbase(o => (o.Realm, o.UserToken) = ("acme", "t")).ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var app = await provider.GetRequiredService<QuickbaseClient>().Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal("App", app.Name);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Retry_handler_can_be_removed()
    {
        var handler = new FakeHandler().Respond(HttpStatusCode.TooManyRequests, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero));
        var services = new ServiceCollection();
        services.AddQuickbase(o => (o.Realm, o.UserToken) = ("acme", "t"))
            .RemoveRetryHandler()
            .ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var ex = await Assert.ThrowsAsync<QuickbaseException>(() => provider.GetRequiredService<QuickbaseClient>().Apps.GetAsync("a", TestContext.Current.CancellationToken));

        Assert.Equal(HttpStatusCode.TooManyRequests, ex.StatusCode);
        Assert.Single(handler.Requests);
    }

    [Fact]
    public async Task Standard_resilience_handler_can_take_over()
    {
        var handler = new FakeHandler()
            .Respond(HttpStatusCode.ServiceUnavailable, "", r => r.Headers.RetryAfter = new RetryConditionHeaderValue(TimeSpan.Zero))
            .RespondJson(AppJson);
        var services = new ServiceCollection();
        services.AddQuickbase(o => (o.Realm, o.UserToken) = ("acme", "t"))
            .RemoveRetryHandler()
            .AddStandardResilienceHandler(o => o.Retry.Delay = TimeSpan.Zero);
        services.AddHttpClient("QuickbaseNet").ConfigurePrimaryHttpMessageHandler(() => handler);

        await using var provider = services.BuildServiceProvider();
        var app = await provider.GetRequiredService<QuickbaseClient>().Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal("App", app.Name);
        Assert.Equal(2, handler.Requests.Count);
    }

    [Fact]
    public async Task Token_source_can_use_other_services()
    {
        var handler = new FakeHandler().RespondJson(AppJson);
        var services = new ServiceCollection();
        services.AddSingleton(new SecretStore("from-vault"));
        services.AddQuickbase(o => o.Realm = "acme").ConfigurePrimaryHttpMessageHandler(() => handler);
        services.AddOptions<QuickbaseOptions>().Configure<SecretStore>((o, store) => o.TokenSource = _ => new ValueTask<QuickbaseToken>(QuickbaseToken.User(store.Token)));

        await using var provider = services.BuildServiceProvider();
        provider.GetRequiredService<IStartupValidator>().Validate();
        await provider.GetRequiredService<QuickbaseClient>().Apps.GetAsync("a", TestContext.Current.CancellationToken);

        Assert.Equal("QB-USER-TOKEN from-vault", handler.Requests[0].Headers["Authorization"]);
    }

    private static IConfiguration Config(params (string Key, string Value)[] values) =>
        new ConfigurationBuilder().AddInMemoryCollection(values.Select(v => new KeyValuePair<string, string?>(v.Key, v.Value))).Build();

    private sealed record SecretStore(string Token);
}

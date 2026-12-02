using Azure.Identity;
using Azure.Security.KeyVault.Secrets;
using FunctionsSync;
using Microsoft.Azure.Functions.Worker.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using QuickbaseNet;

var builder = FunctionsApplication.CreateBuilder(args);
var config = builder.Configuration;

// DefaultAzureCredential resolves to the Function App's managed identity in Azure
// and to your az / Visual Studio sign-in when running locally.
builder.Services.AddSingleton(new SecretClient(new Uri(config["KeyVaultUri"]!), new DefaultAzureCredential()));
builder.Services.AddSingleton(TimeProvider.System);
builder.Services.AddSingleton(sp => new VaultToken(
    sp.GetRequiredService<SecretClient>(),
    config["Quickbase:TokenSecretName"]!,
    sp.GetRequiredService<TimeProvider>()));

builder.Services.AddQuickbase(config.GetSection("Quickbase"));
builder.Services.AddOptions<QuickbaseOptions>().Configure<VaultToken>((options, vault) => options.TokenSource = vault.GetAsync);

builder.Services.AddSingleton(new ProjectStore(config["SqlConnectionString"]!));

builder.Build().Run();

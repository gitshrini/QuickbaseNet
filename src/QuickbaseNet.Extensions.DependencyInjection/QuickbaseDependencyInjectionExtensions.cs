using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection.Extensions;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using QuickbaseNet;

namespace Microsoft.Extensions.DependencyInjection;

/// <summary>Registers <see cref="QuickbaseClient"/> with dependency injection.</summary>
public static class QuickbaseDependencyInjectionExtensions
{
    /// <summary>Registers a <see cref="QuickbaseClient"/> bound to a configuration section such as <c>Quickbase</c>.</summary>
    /// <returns>The builder for the underlying HTTP client, for adding handlers or swapping the retry policy.</returns>
    public static IHttpClientBuilder AddQuickbase(this IServiceCollection services, IConfiguration configuration) =>
        services.AddQuickbase(Options.Options.DefaultName, configuration);

    /// <summary>Registers a <see cref="QuickbaseClient"/> configured in code.</summary>
    /// <returns>The builder for the underlying HTTP client, for adding handlers or swapping the retry policy.</returns>
    public static IHttpClientBuilder AddQuickbase(this IServiceCollection services, Action<QuickbaseOptions> configure) =>
        services.AddQuickbase(Options.Options.DefaultName, configure);

    /// <summary>Registers a named <see cref="QuickbaseClient"/> bound to a configuration section, for apps that use more than one realm.</summary>
    /// <remarks>Resolve it with <c>[FromKeyedServices(name)]</c> or <see cref="QuickbaseClientFactory.Create(string)"/>.</remarks>
    /// <returns>The builder for the underlying HTTP client, for adding handlers or swapping the retry policy.</returns>
    public static IHttpClientBuilder AddQuickbase(this IServiceCollection services, string name, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);
        services.AddSingleton<IOptionsChangeTokenSource<QuickbaseOptions>>(new ConfigurationChangeTokenSource<QuickbaseOptions>(name, configuration));
        return services.AddQuickbase(name, options => OptionsBinder.Bind(configuration, options));
    }

    /// <summary>Registers a named <see cref="QuickbaseClient"/> configured in code, for apps that use more than one realm.</summary>
    /// <remarks>Resolve it with <c>[FromKeyedServices(name)]</c> or <see cref="QuickbaseClientFactory.Create(string)"/>.</remarks>
    /// <returns>The builder for the underlying HTTP client, for adding handlers or swapping the retry policy.</returns>
    public static IHttpClientBuilder AddQuickbase(this IServiceCollection services, string name, Action<QuickbaseOptions> configure)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(name);
        ArgumentNullException.ThrowIfNull(configure);

        services.AddOptions<QuickbaseOptions>(name).Configure(configure).ValidateOnStart();
        services.AddSingleton<IValidateOptions<QuickbaseOptions>>(new QuickbaseOptionsValidator(name));
        services.TryAddSingleton<QuickbaseClientFactory>();

        if (name == Options.Options.DefaultName)
        {
            services.TryAddTransient(sp => sp.GetRequiredService<QuickbaseClientFactory>().Create(Options.Options.DefaultName));
        }

        services.TryAddKeyedTransient<QuickbaseClient>(name, static (sp, key) => sp.GetRequiredService<QuickbaseClientFactory>().Create((string)key!));

        return services.AddHttpClient(QuickbaseClientFactory.HttpClientName(name))
            .ConfigureHttpClient((sp, http) => http.Timeout = sp.GetRequiredService<IOptionsMonitor<QuickbaseOptions>>().Get(name).Timeout)
            .AddHttpMessageHandler(sp => new RetryHandler(
                sp.GetRequiredService<IOptionsMonitor<QuickbaseOptions>>().Get(name).Retry,
                sp.GetService<TimeProvider>(),
                sp.GetService<ILogger<RetryHandler>>()));
    }

    /// <summary>Takes <see cref="RetryHandler"/> out of the pipeline, for when a resilience handler takes over retries.</summary>
    /// <example><code>services.AddQuickbase(config.GetSection("Quickbase")).RemoveRetryHandler().AddStandardResilienceHandler();</code></example>
    public static IHttpClientBuilder RemoveRetryHandler(this IHttpClientBuilder builder)
    {
        ArgumentNullException.ThrowIfNull(builder);
        return builder.ConfigureAdditionalHttpMessageHandlers(static (handlers, _) =>
        {
            for (var i = handlers.Count - 1; i >= 0; i--)
            {
                if (handlers[i] is RetryHandler)
                {
                    handlers.RemoveAt(i);
                }
            }
        });
    }
}

using System.Globalization;
using Microsoft.Extensions.Configuration;

namespace QuickbaseNet;

// The configuration binder reflects over the options type, which trimming and Native AOT cannot follow.
// QuickbaseOptions is small enough to bind by hand.
internal static class OptionsBinder
{
    public static void Bind(IConfiguration section, QuickbaseOptions options)
    {
        options.Realm = section["Realm"] ?? options.Realm;
        options.UserToken = section["UserToken"] ?? options.UserToken;
        options.TempToken = section["TempToken"] ?? options.TempToken;
        options.UserAgent = section["UserAgent"] ?? options.UserAgent;

        if (section["BaseAddress"] is { } baseAddress)
        {
            options.BaseAddress = Uri.TryCreate(baseAddress, UriKind.Absolute, out var uri) ? uri : throw Invalid(section, "BaseAddress", baseAddress);
        }

        options.Timeout = ReadTimeSpan(section, "Timeout") ?? options.Timeout;

        if (section["MaxRequestsPerTenSeconds"] is { } pace)
        {
            options.MaxRequestsPerTenSeconds = int.TryParse(pace, NumberStyles.Integer, CultureInfo.InvariantCulture, out var limit) ? limit : throw Invalid(section, "MaxRequestsPerTenSeconds", pace);
        }

        var retry = section.GetSection("Retry");
        if (retry["MaxRetries"] is { } maxRetries)
        {
            options.Retry.MaxRetries = int.TryParse(maxRetries, NumberStyles.Integer, CultureInfo.InvariantCulture, out var count) ? count : throw Invalid(retry, "MaxRetries", maxRetries);
        }

        options.Retry.BaseDelay = ReadTimeSpan(retry, "BaseDelay") ?? options.Retry.BaseDelay;
        options.Retry.MaxDelay = ReadTimeSpan(retry, "MaxDelay") ?? options.Retry.MaxDelay;
    }

    private static TimeSpan? ReadTimeSpan(IConfiguration section, string key) => section[key] switch
    {
        null => null,
        var text when TimeSpan.TryParse(text, CultureInfo.InvariantCulture, out var value) => value,
        var text => throw Invalid(section, key, text),
    };

    private static InvalidOperationException Invalid(IConfiguration section, string key, string value)
    {
        var path = section is IConfigurationSection s ? s.Path + ":" + key : key;
        return new InvalidOperationException($"Configuration value '{value}' at '{path}' is not valid.");
    }
}

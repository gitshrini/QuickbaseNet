using Microsoft.Extensions.Options;

namespace QuickbaseNet;

internal sealed class QuickbaseOptionsValidator(string registeredName) : IValidateOptions<QuickbaseOptions>
{
    // One validator is registered per AddQuickbase call, so each one only checks its own name.
    public ValidateOptionsResult Validate(string? name, QuickbaseOptions options)
    {
        if (name != registeredName)
        {
            return ValidateOptionsResult.Skip;
        }

        var label = name.Length == 0 ? "Quickbase" : $"Quickbase '{name}'";
        var errors = new List<string>();

        if (string.IsNullOrWhiteSpace(options.Realm))
        {
            errors.Add($"{label}: Realm is required, for example \"acme\" for acme.quickbase.com.");
        }

        var tokens = (string.IsNullOrWhiteSpace(options.UserToken) ? 0 : 1)
            + (string.IsNullOrWhiteSpace(options.TempToken) ? 0 : 1)
            + (options.TokenSource is null ? 0 : 1);
        if (tokens != 1)
        {
            errors.Add($"{label}: set exactly one of UserToken, TempToken or TokenSource.");
        }

        if (options.BaseAddress is not { IsAbsoluteUri: true })
        {
            errors.Add($"{label}: BaseAddress must be an absolute URI.");
        }

        if (options.Timeout <= TimeSpan.Zero && options.Timeout != Timeout.InfiniteTimeSpan)
        {
            errors.Add($"{label}: Timeout must be positive.");
        }

        if (options.MaxRequestsPerTenSeconds < 0)
        {
            errors.Add($"{label}: MaxRequestsPerTenSeconds cannot be negative. Use 0 to turn pacing off.");
        }

        if (options.Retry.MaxRetries < 0 || options.Retry.BaseDelay < TimeSpan.Zero || options.Retry.MaxDelay < options.Retry.BaseDelay)
        {
            errors.Add($"{label}: Retry needs MaxRetries >= 0 and 0 <= BaseDelay <= MaxDelay.");
        }

        return errors.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(errors);
    }
}

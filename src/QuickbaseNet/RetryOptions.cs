namespace QuickbaseNet;

/// <summary>Settings for <see cref="RetryHandler"/>.</summary>
public sealed class RetryOptions
{
    /// <summary>Retries after the first attempt.</summary>
    /// <remarks>Zero turns retries off.</remarks>
    public int MaxRetries { get; set; } = 3;

    /// <summary>Delay before the first retry when the response has no Retry-After header.</summary>
    /// <remarks>Doubles on each attempt.</remarks>
    public TimeSpan BaseDelay { get; set; } = TimeSpan.FromSeconds(1);

    /// <summary>Upper bound for any single wait, including one requested by Retry-After.</summary>
    public TimeSpan MaxDelay { get; set; } = TimeSpan.FromSeconds(30);
}

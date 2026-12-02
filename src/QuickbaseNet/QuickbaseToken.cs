namespace QuickbaseNet;

/// <summary>A user or temporary token together with the Authorization scheme it needs.</summary>
public sealed class QuickbaseToken
{
    private QuickbaseToken(QuickbaseTokenType type, string value)
    {
        Type = type;
        Value = value;
    }

    /// <summary>Kind of token.</summary>
    public QuickbaseTokenType Type { get; }

    /// <summary>Raw token text.</summary>
    public string Value { get; }

    /// <summary>Creates a user token.</summary>
    public static QuickbaseToken User(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new(QuickbaseTokenType.User, value);
    }

    /// <summary>Creates a temporary token.</summary>
    public static QuickbaseToken Temporary(string value)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(value);
        return new(QuickbaseTokenType.Temporary, value);
    }

    internal string AuthorizationHeader => Type switch
    {
        QuickbaseTokenType.Temporary => "QB-TEMP-TOKEN " + Value,
        _ => "QB-USER-TOKEN " + Value,
    };

    /// <summary>Returns the token type only, so tokens never end up in logs.</summary>
    public override string ToString() => Type + " token";
}

/// <summary>Token kinds Quickbase accepts in the Authorization header.</summary>
public enum QuickbaseTokenType
{
    /// <summary>Long-lived user token.</summary>
    User,

    /// <summary>Short-lived token scoped to one app or table.</summary>
    Temporary,
}

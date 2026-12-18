using System.Net;
using System.Text.Json;
using QuickbaseNet.Json;

namespace QuickbaseNet;

/// <summary>Thrown when Quickbase answers with an error status code.</summary>
public class QuickbaseException : Exception
{
    /// <summary>Creates an exception with a default message.</summary>
    public QuickbaseException()
    {
    }

    /// <summary>Creates an exception with a message.</summary>
    public QuickbaseException(string message)
        : base(message)
    {
    }

    /// <summary>Creates an exception with a message and the error that caused it.</summary>
    public QuickbaseException(string message, Exception innerException)
        : base(message, innerException)
    {
    }

    /// <summary>Creates an exception from the parts of an error response.</summary>
    public QuickbaseException(HttpStatusCode statusCode, string? quickbaseMessage, string? description, string? responseBody, string? requestId)
        : base(FormatMessage(statusCode, quickbaseMessage, description))
    {
        StatusCode = statusCode;
        QuickbaseMessage = quickbaseMessage;
        Description = description;
        ResponseBody = responseBody;
        RequestId = requestId;
    }

    // Lets a derived exception carry the response details of the failure it wraps.
    private protected QuickbaseException(string message, Exception innerException, QuickbaseException? response)
        : base(message, innerException)
    {
        StatusCode = response?.StatusCode;
        QuickbaseMessage = response?.QuickbaseMessage;
        Description = response?.Description;
        ResponseBody = response?.ResponseBody;
        RequestId = response?.RequestId;
    }

    /// <summary>HTTP status code of the response.</summary>
    /// <remarks>Null when no response was received.</remarks>
    public HttpStatusCode? StatusCode { get; }

    /// <summary>The <c>message</c> field from the error body.</summary>
    public string? QuickbaseMessage { get; }

    /// <summary>The <c>description</c> field from the error body.</summary>
    public string? Description { get; }

    /// <summary>Response body exactly as received.</summary>
    public string? ResponseBody { get; }

    /// <summary>Value of the <c>QB-API-RAY</c> header. Quickbase support asks for it when you report a problem.</summary>
    public string? RequestId { get; }

    internal static async Task<QuickbaseException> FromResponseAsync(HttpResponseMessage response, CancellationToken cancellationToken)
    {
#if NET
        var body = await response.Content.ReadAsStringAsync(cancellationToken).ConfigureAwait(false);
#else
        cancellationToken.ThrowIfCancellationRequested();
        var body = await response.Content.ReadAsStringAsync().ConfigureAwait(false);
#endif
        var requestId = response.Headers.TryGetValues("QB-API-RAY", out var values) ? values.FirstOrDefault() : null;

        ErrorBody? error = null;
        if (!string.IsNullOrWhiteSpace(body))
        {
            try
            {
                error = JsonSerializer.Deserialize(body, QuickbaseJsonContext.Default.ErrorBody);
            }
            catch (JsonException)
            {
                // Gateways in front of Quickbase answer 502 and 504 with HTML. Keep the raw body instead.
            }
        }

        return new QuickbaseException(
            response.StatusCode,
            error?.Message ?? response.ReasonPhrase,
            error?.Description,
            body,
            requestId);
    }

    private static string FormatMessage(HttpStatusCode statusCode, string? message, string? description)
    {
        var text = $"Quickbase returned {(int)statusCode}";
        if (!string.IsNullOrEmpty(message))
        {
            text += ": " + message;
        }

        return string.IsNullOrEmpty(description) ? text + "." : $"{text}. {description}";
    }
}

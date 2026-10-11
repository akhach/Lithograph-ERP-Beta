namespace Lithograph.Application.Errors;

/// <summary>Expected request failure with a stable code. Modules share this type instead of a module-specific exception.</summary>
public sealed class RequestException(
    string code,
    string message,
    int statusCode,
    IReadOnlyDictionary<string, string[]>? errors = null) : Exception(message)
{
    public string Code { get; } = code;

    public int StatusCode { get; } = statusCode;

    public IReadOnlyDictionary<string, string[]>? Errors { get; } = errors;

    public static RequestException Validation(string field, string message) =>
        new(
            ErrorCodes.ValidationFailed,
            "One or more fields are invalid.",
            400,
            new Dictionary<string, string[]> { [field] = [message] });
}

namespace Lithograph.Api.Errors;

/// <summary>The single error body shape returned by every endpoint: <c>{ code, message, errors }</c>.</summary>
public sealed record ApiError(string Code, string Message, IReadOnlyDictionary<string, string[]>? Errors = null);

namespace Lithograph.Application.Errors;

/// <summary>Stable machine-readable codes returned in the <c>code</c> field of every API error.</summary>
public static class ErrorCodes
{
    public const string ValidationFailed = "VALIDATION_FAILED";
    public const string BadRequest = "BAD_REQUEST";
    public const string Unauthenticated = "UNAUTHENTICATED";
    public const string Forbidden = "FORBIDDEN";
    public const string NotFound = "NOT_FOUND";
    public const string MethodNotAllowed = "METHOD_NOT_ALLOWED";
    public const string UnsupportedMediaType = "UNSUPPORTED_MEDIA_TYPE";
    public const string HttpError = "HTTP_ERROR";
    public const string InternalError = "INTERNAL_ERROR";
    public const string SetupAlreadyCompleted = "SETUP_ALREADY_COMPLETED";
    public const string InvalidCredentials = "INVALID_CREDENTIALS";
    public const string SessionExpired = "SESSION_EXPIRED";
    public const string SessionRevoked = "SESSION_REVOKED";
    public const string CsrfValidationFailed = "CSRF_VALIDATION_FAILED";
    public const string LoginRateLimited = "LOGIN_RATE_LIMITED";
    public const string ConflictRetry = "CONFLICT_RETRY";
    public const string ConcurrencyConflict = "CONCURRENCY_CONFLICT";
    public const string IdempotencyKeyReused = "IDEMPOTENCY_KEY_REUSED";
    public const string IdempotencyInProgress = "IDEMPOTENCY_IN_PROGRESS";
    public const string UsernameTaken = "USERNAME_TAKEN";
    public const string RoleNameTaken = "ROLE_NAME_TAKEN";
    public const string LastDirector = "LAST_DIRECTOR";
    public const string RoleProtected = "ROLE_PROTECTED";
    public const string RoleInUse = "ROLE_IN_USE";
    public const string PrivilegeEscalation = "PRIVILEGE_ESCALATION";
    public const string UserAlreadyLinked = "USER_ALREADY_LINKED";
    public const string UnsupportedOwner = "UNSUPPORTED_OWNER";
    public const string FileReferenced = "FILE_REFERENCED";
    public const string DuplicateConfirmationRequired = "DUPLICATE_CONFIRMATION_REQUIRED";
}

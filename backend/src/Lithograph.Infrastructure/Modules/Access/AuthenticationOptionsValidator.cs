using Lithograph.Application.Modules.Access;
using Microsoft.Extensions.Options;

namespace Lithograph.Infrastructure.Modules.Access;

public sealed class AuthenticationOptionsValidator : IValidateOptions<AuthenticationOptions>
{
    public ValidateOptionsResult Validate(string? name, AuthenticationOptions options)
    {
        var failures = new List<string>();
        if (options.SessionLifetimeHours is < 1 or > 720)
        {
            failures.Add("Authentication:SessionLifetimeHours must be between 1 and 720.");
        }

        if (options.SessionIdleHours is < 1 or > 720)
        {
            failures.Add("Authentication:SessionIdleHours must be between 1 and 720.");
        }

        if (options.ActivityTouchMinutes is < 1 or > 120)
        {
            failures.Add("Authentication:ActivityTouchMinutes must be between 1 and 120.");
        }

        if (options.LoginPermitLimit is < 1 or > 100)
        {
            failures.Add("Authentication:LoginPermitLimit must be between 1 and 100.");
        }

        if (options.LoginWindowSeconds is < 1 or > 3600)
        {
            failures.Add("Authentication:LoginWindowSeconds must be between 1 and 3600.");
        }

        if (options.LockTimeoutSeconds is < 1 or > 30)
        {
            failures.Add("Authentication:LockTimeoutSeconds must be between 1 and 30.");
        }

        return failures.Count == 0 ? ValidateOptionsResult.Success : ValidateOptionsResult.Fail(failures);
    }
}

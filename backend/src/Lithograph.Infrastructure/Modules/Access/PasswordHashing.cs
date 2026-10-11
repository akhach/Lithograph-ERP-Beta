using Lithograph.Domain.Modules.Access;
using Microsoft.AspNetCore.Identity;

namespace Lithograph.Infrastructure.Modules.Access;

/// <summary>PBKDF2 via the ASP.NET Core Identity hasher. The dummy hash is not a login and is not stored.</summary>
public sealed class PasswordHashing
{
    private readonly PasswordHasher<UserAccount> _hasher = new();
    private readonly string _dummyHash;

    public PasswordHashing()
    {
        _dummyHash = _hasher.HashPassword(new UserAccount(), "timing-equalization-only");
    }

    public string Hash(UserAccount user, string password) => _hasher.HashPassword(user, password);

    public bool Verify(string passwordHash, string password) =>
        _hasher.VerifyHashedPassword(new UserAccount(), passwordHash, password) != PasswordVerificationResult.Failed;

    public void VerifyDummy(string password) =>
        _hasher.VerifyHashedPassword(new UserAccount(), _dummyHash, password);
}

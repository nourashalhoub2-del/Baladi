using Microsoft.AspNetCore.Identity;
using Microsoft.Extensions.Localization;

namespace Baladi.SharedContracts.Localization;

public sealed class LocalizedIdentityErrors : IdentityErrorDescriber
{
    private readonly IStringLocalizer<SharedResource> _text;

    public LocalizedIdentityErrors(IStringLocalizer<SharedResource> text) => _text = text;

    public override IdentityError PasswordTooShort(int length) =>
        new() { Code = nameof(PasswordTooShort), Description = _text["Password must be at least {0} characters.", length] };

    public override IdentityError PasswordRequiresDigit() =>
        new() { Code = nameof(PasswordRequiresDigit), Description = _text["Password must include a digit."] };

    public override IdentityError PasswordRequiresLower() =>
        new() { Code = nameof(PasswordRequiresLower), Description = _text["Password must include a lowercase letter."] };

    public override IdentityError PasswordRequiresUpper() =>
        new() { Code = nameof(PasswordRequiresUpper), Description = _text["Password must include an uppercase letter."] };

    public override IdentityError PasswordRequiresNonAlphanumeric() =>
        new() { Code = nameof(PasswordRequiresNonAlphanumeric), Description = _text["Password must include a symbol."] };

    public override IdentityError DuplicateEmail(string? email) =>
        new() { Code = nameof(DuplicateEmail), Description = _text["An account with this email already exists."] };

    public override IdentityError DuplicateUserName(string userName) =>
        new() { Code = nameof(DuplicateUserName), Description = _text["An account with this email already exists."] };

    public override IdentityError InvalidEmail(string? email) =>
        new() { Code = nameof(InvalidEmail), Description = _text["Please enter a valid email address."] };

    public override IdentityError PasswordMismatch() =>
        new() { Code = nameof(PasswordMismatch), Description = _text["Passwords do not match."] };
}

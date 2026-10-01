using GuessWho.SharedKernel;

namespace GuessWho.Identity.Application;

public static class IdentityErrors
{
    public static readonly Error UsernameInvalid = Error.Validation(
        "identity.username_invalid",
        $"Usernames are {CredentialRules.UsernameMinLength}–{CredentialRules.UsernameMaxLength} characters: letters, digits, '.', '_' or '-'.");

    public static readonly Error UsernameTaken = Error.Conflict(
        "identity.username_taken", "That username is already taken.");

    public static readonly Error PasswordInvalid = Error.Validation(
        "identity.password_invalid",
        $"Passwords are {CredentialRules.PasswordMinLength}–{CredentialRules.PasswordMaxLength} characters long.");

    public static readonly Error InvalidCredentials = Error.Unauthorized(
        "identity.invalid_credentials", "Wrong username or password.");

    public static readonly Error LockedOut = Error.TooManyRequests(
        "identity.locked_out", "Too many failed attempts. Try again in a few minutes.");

    public static readonly Error CurrentPasswordWrong = Error.Validation(
        "identity.current_password_wrong", "The current password is wrong.");

    public static readonly Error AlreadySignedIn = Error.Conflict(
        "identity.already_signed_in", "You are already signed in. Log out to create another account.");

    public static Error Rejected(string description) => Error.Validation("identity.rejected", description);
}

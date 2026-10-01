using GuessWho.Identity.Application;

namespace GuessWho.Identity.UnitTests.Application;

public class CredentialRulesTests
{
    [Theory]
    [InlineData("jane_doe", "jane_doe")]
    [InlineData("  Jane.Doe-7  ", "Jane.Doe-7")]
    [InlineData("abc", "abc")]
    [InlineData("a234567890123456789z", "a234567890123456789z")]
    public void ValidUsernames_AreTrimmed(string input, string expected)
    {
        CredentialRules.ValidateUsername(input).Value.ShouldBe(expected);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("ab")]
    [InlineData("a2345678901234567890z")]
    [InlineData("jane doe")]
    [InlineData("jane@doe")]
    [InlineData("žofie")]
    [InlineData("<script>")]
    public void InvalidUsernames_AreRejected(string? input)
    {
        CredentialRules.ValidateUsername(input).Error.ShouldBe(IdentityErrors.UsernameInvalid);
    }

    [Theory]
    [InlineData("12345678")]
    [InlineData("  spaces count  ")]
    [InlineData("correct horse battery staple")]
    public void Passwords_NeedOnlyLength(string password)
    {
        CredentialRules.ValidatePassword(password).Value.ShouldBe(password);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("1234567")]
    public void ShortPasswords_AreRejected(string? password)
    {
        CredentialRules.ValidatePassword(password).Error.ShouldBe(IdentityErrors.PasswordInvalid);
    }

    [Fact]
    public void VeryLongPasswords_AreRejected()
    {
        CredentialRules.ValidatePassword(new string('x', CredentialRules.PasswordMaxLength + 1))
            .Error.ShouldBe(IdentityErrors.PasswordInvalid);
    }
}

namespace GuessWho.SharedKernel.Infrastructure;

public static class Roles
{
    public const string Admin = "Admin";
    public const string User = "User";
}

public static class Policies
{
    /// <summary>Catalog management and other administration endpoints.</summary>
    public const string Admin = "Admin";
}

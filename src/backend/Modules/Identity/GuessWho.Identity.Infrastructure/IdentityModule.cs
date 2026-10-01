using GuessWho.Identity.Application;
using GuessWho.Identity.Contracts;
using GuessWho.Identity.Infrastructure.Endpoints;
using GuessWho.Identity.Infrastructure.Persistence;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Routing;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;

namespace GuessWho.Identity.Infrastructure;

/// <summary>Composition entry point of the Identity module: accounts, roles and the sign-in cookie.</summary>
public static class IdentityModule
{
    /// <summary>Database schema owned by this module.</summary>
    public const string Schema = "identity";

    /// <summary>Name of the shared application database connection string.</summary>
    public const string ConnectionName = "guesswho";

    /// <summary>Name of the authentication cookie.</summary>
    public const string AuthCookieName = "gw_auth";

    public static IServiceCollection AddIdentityModule(this IServiceCollection services, IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(configuration);

        services.AddDbContext<UsersDbContext>((provider, options) => ConfigureDbContext(
            options,
            provider.GetRequiredService<IConfiguration>().GetConnectionString(ConnectionName)
                ?? throw new InvalidOperationException($"Connection string '{ConnectionName}' is not configured.")));
        services.AddHealthChecks().AddDbContextCheck<UsersDbContext>("identity-db");

        services
            .AddIdentityCore<User>(options =>
            {
                options.User.RequireUniqueEmail = false;
                options.User.AllowedUserNameCharacters = CredentialRules.UsernameCharacters;

                // Length is the rule that matters (NIST SP 800-63B); composition rules only annoy players.
                options.Password.RequiredLength = CredentialRules.PasswordMinLength;
                options.Password.RequireDigit = false;
                options.Password.RequireLowercase = false;
                options.Password.RequireUppercase = false;
                options.Password.RequireNonAlphanumeric = false;
                options.Password.RequiredUniqueChars = 1;

                options.Lockout.AllowedForNewUsers = true;
                options.Lockout.MaxFailedAccessAttempts = 5;
                options.Lockout.DefaultLockoutTimeSpan = TimeSpan.FromMinutes(5);
            })
            .AddRoles<IdentityRole<Guid>>()
            .AddEntityFrameworkStores<UsersDbContext>()
            .AddSignInManager();

        services
            .AddAuthentication(IdentityConstants.ApplicationScheme)
            .AddIdentityCookies();
        services.ConfigureApplicationCookie(options =>
        {
            options.Cookie.Name = AuthCookieName;
            options.Cookie.HttpOnly = true;
            options.Cookie.SameSite = SameSiteMode.Lax;
            options.Cookie.SecurePolicy = CookieSecurePolicy.SameAsRequest;
            options.ExpireTimeSpan = TimeSpan.FromDays(30);
            options.SlidingExpiration = true;

            // This is an API: answer with status codes instead of redirecting to login pages.
            options.Events.OnRedirectToLogin = context =>
            {
                context.Response.StatusCode = StatusCodes.Status401Unauthorized;
                return Task.CompletedTask;
            };
            options.Events.OnRedirectToAccessDenied = context =>
            {
                context.Response.StatusCode = StatusCodes.Status403Forbidden;
                return Task.CompletedTask;
            };
        });

        services.AddOptions<AdminAccountOptions>().BindConfiguration(AdminAccountOptions.SectionName);
        services.AddScoped<IUserDirectory, UserDirectory>();
        services.AddHostedService<IdentityInitializer>();

        return services;
    }

    public static IEndpointRouteBuilder MapIdentityEndpoints(this IEndpointRouteBuilder endpoints)
    {
        AuthEndpoints.Map(endpoints);

        return endpoints;
    }

    internal static void ConfigureDbContext(DbContextOptionsBuilder options, string connectionString) =>
        options
            .UseNpgsql(connectionString, npgsql => npgsql.MigrationsHistoryTable(UsersDbContext.MigrationsHistoryTable, Schema))
            .UseSnakeCaseNamingConvention();
}

/// <summary>The administrator account created on startup (<c>Identity:Admin</c>); skipped without a password.</summary>
public sealed class AdminAccountOptions
{
    public const string SectionName = "Identity:Admin";

    public string Username { get; set; } = "admin";

    public string? Password { get; set; }
}

using GuessWho.Identity.Infrastructure.Persistence;
using GuessWho.SharedKernel.Infrastructure;
using Microsoft.AspNetCore.Identity;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;

namespace GuessWho.Identity.Infrastructure;

/// <summary>Applies the Identity migrations, creates the roles and the configured administrator.</summary>
internal sealed partial class IdentityInitializer(
    IServiceProvider services,
    IConfiguration configuration,
    IOptions<AdminAccountOptions> admin,
    TimeProvider time,
    ILogger<IdentityInitializer> logger) : IHostedService
{
    public async Task StartAsync(CancellationToken cancellationToken)
    {
        await using var scope = services.CreateAsyncScope();

        if (configuration.GetValue("Database:MigrateOnStartup", defaultValue: true))
        {
            await scope.ServiceProvider.GetRequiredService<UsersDbContext>().Database.MigrateAsync(cancellationToken);
        }

        var roles = scope.ServiceProvider.GetRequiredService<RoleManager<IdentityRole<Guid>>>();
        foreach (var role in new[] { Roles.Admin, Roles.User })
        {
            if (!await roles.RoleExistsAsync(role))
            {
                ThrowOnFailure(await roles.CreateAsync(new IdentityRole<Guid>(role) { Id = Guid.CreateVersion7() }));
            }
        }

        await EnsureAdminAsync(scope.ServiceProvider.GetRequiredService<UserManager<User>>());
    }

    public Task StopAsync(CancellationToken cancellationToken) => Task.CompletedTask;

    private async Task EnsureAdminAsync(UserManager<User> users)
    {
        var options = admin.Value;
        if (string.IsNullOrEmpty(options.Password))
        {
            LogNoAdmin();
            return;
        }

        var user = await users.FindByNameAsync(options.Username);
        if (user is null)
        {
            user = new User { Id = Guid.CreateVersion7(), UserName = options.Username, CreatedAt = time.GetUtcNow() };
            ThrowOnFailure(await users.CreateAsync(user, options.Password));
            LogAdminCreated(options.Username);
        }

        foreach (var role in new[] { Roles.Admin, Roles.User })
        {
            if (!await users.IsInRoleAsync(user, role))
            {
                ThrowOnFailure(await users.AddToRoleAsync(user, role));
            }
        }
    }

    private static void ThrowOnFailure(IdentityResult result)
    {
        if (!result.Succeeded)
        {
            throw new InvalidOperationException(
                "Identity setup failed: " + string.Join(" ", result.Errors.Select(e => e.Description)));
        }
    }

    [LoggerMessage(Level = LogLevel.Information, Message = "No administrator password configured (Identity:Admin:Password); skipping the admin account")]
    private partial void LogNoAdmin();

    [LoggerMessage(Level = LogLevel.Information, Message = "Created administrator account {Username}")]
    private partial void LogAdminCreated(string username);
}

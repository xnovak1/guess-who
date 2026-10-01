using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Design;

namespace GuessWho.Catalog.Infrastructure.Persistence;

/// <summary>Lets <c>dotnet ef</c> create migrations without starting the application.</summary>
internal sealed class CatalogDbContextFactory : IDesignTimeDbContextFactory<CatalogDbContext>
{
    public CatalogDbContext CreateDbContext(string[] args)
    {
        var options = new DbContextOptionsBuilder<CatalogDbContext>();
        CatalogModule.ConfigureDbContext(options, "Host=localhost;Database=guesswho");
        return new CatalogDbContext(options.Options);
    }
}

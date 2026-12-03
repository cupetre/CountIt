using Microsoft.EntityFrameworkCore;

namespace Pantry.Api.Data;

public class PantryDbContext(DbContextOptions<PantryDbContext> options) : DbContext(options)
{
    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<Enum>().HaveConversion<string>();
        builder.Properties<decimal>().HavePrecision(10, 1);
    }
}

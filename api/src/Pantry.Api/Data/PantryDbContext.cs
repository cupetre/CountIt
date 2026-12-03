using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Auth;
using Pantry.Api.Products;

namespace Pantry.Api.Data;

public class PantryDbContext(DbContextOptions<PantryDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductAlias> ProductAliases => Set<ProductAlias>();

    protected override void ConfigureConventions(ModelConfigurationBuilder builder)
    {
        builder.Properties<Enum>().HaveConversion<string>();
        builder.Properties<decimal>().HavePrecision(10, 1);
    }

    protected override void OnModelCreating(ModelBuilder builder)
    {
        base.OnModelCreating(builder);

        builder.Entity<Product>(e =>
        {
            e.ComplexProperty(p => p.Per100, n =>
            {
                n.Property(x => x.Kcal).HasPrecision(8, 2);
                n.Property(x => x.ProteinG).HasPrecision(8, 2);
                n.Property(x => x.CarbsG).HasPrecision(8, 2);
                n.Property(x => x.FatG).HasPrecision(8, 2);
                n.Property(x => x.FiberG).HasPrecision(8, 2);
                n.Property(x => x.SugarG).HasPrecision(8, 2);
                n.Property(x => x.SaltG).HasPrecision(8, 2);
            });
            e.HasIndex(p => new { p.Source, p.ExternalId }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
        });
        builder.Entity<ProductAlias>(e =>
        {
            e.HasIndex(a => new { a.UserId, a.Store, a.RawFolded }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(a => a.UserId);
            e.HasOne<Product>().WithMany().HasForeignKey(a => a.ProductId);
        });
    }
}

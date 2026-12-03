using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Auth;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;

namespace Pantry.Api.Data;

public class PantryDbContext(DbContextOptions<PantryDbContext> options)
    : IdentityDbContext<AppUser, IdentityRole<Guid>, Guid>(options)
{
    public DbSet<Product> Products => Set<Product>();
    public DbSet<ProductAlias> ProductAliases => Set<ProductAlias>();
    public DbSet<Receipt> Receipts => Set<Receipt>();
    public DbSet<ReceiptLine> ReceiptLines => Set<ReceiptLine>();
    public DbSet<InventoryItem> InventoryItems => Set<InventoryItem>();
    public DbSet<ConsumptionEvent> ConsumptionEvents => Set<ConsumptionEvent>();
    public DbSet<ProductRating> ProductRatings => Set<ProductRating>();
    public DbSet<Recipe> Recipes => Set<Recipe>();

    // The database folds accents the way TextNormalizer does, because TextNormalizer makes the list.
    private const string Accents = "čćšžđáàâäãåéèêëíìîïóòôöõőúùûüűůñńňçýřťďěąęśźżѓќйѐѝ";

    private static readonly string SearchTextSql =
        $"""' ' || translate(lower("Name" || ' ' || coalesce("Brand", '') || ' ' || coalesce("LocalName", '')), '{Accents}', '{TextNormalizer.Fold(Accents).ToLowerInvariant()}')""";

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
                n.IsRequired(false);
                n.Property(x => x.Kcal).HasPrecision(8, 2);
                n.Property(x => x.ProteinG).HasPrecision(8, 2);
                n.Property(x => x.CarbsG).HasPrecision(8, 2);
                n.Property(x => x.FatG).HasPrecision(8, 2);
                n.Property(x => x.FiberG).HasPrecision(8, 2);
                n.Property(x => x.SugarG).HasPrecision(8, 2);
                n.Property(x => x.SaltG).HasPrecision(8, 2);
            });
            e.Property(p => p.SearchText).HasComputedColumnSql(SearchTextSql, stored: true);
            e.HasIndex(p => new { p.Source, p.ExternalId }).IsUnique();
            e.HasIndex(p => p.Barcode);
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
        });
        builder.Entity<ProductAlias>(e =>
        {
            e.HasIndex(a => new { a.UserId, a.Store, a.RawFolded }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(a => a.UserId);
            e.HasOne<Product>().WithMany().HasForeignKey(a => a.ProductId);
        });
        builder.Entity<Receipt>(e =>
        {
            e.Property(r => r.Total).HasPrecision(10, 2);
            e.HasIndex(r => new { r.UserId, r.ContentHash }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId);
            e.HasMany(r => r.Lines).WithOne().HasForeignKey(l => l.ReceiptId);
        });
        builder.Entity<InventoryItem>(e =>
        {
            e.Property(i => i.Price).HasPrecision(10, 2);
            e.Property(i => i.Version).IsRowVersion();
            e.HasIndex(i => new { i.UserId, i.Status, i.ExpiresOn });
            e.HasOne<AppUser>().WithMany().HasForeignKey(i => i.UserId);
            e.HasOne<ReceiptLine>().WithMany().HasForeignKey(i => i.ReceiptLineId);
        });
        builder.Entity<ConsumptionEvent>(e =>
        {
            e.HasIndex(c => new { c.UserId, c.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(c => c.UserId);
            e.HasOne<InventoryItem>().WithMany().HasForeignKey(c => c.InventoryItemId);
            e.HasOne<Product>().WithMany().HasForeignKey(c => c.ProductId);
        });
        builder.Entity<ProductRating>(e =>
        {
            e.HasKey(r => new { r.UserId, r.ProductId });
            e.HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId);
            e.HasOne<Product>().WithMany().HasForeignKey(r => r.ProductId);
        });
        builder.Entity<Recipe>().HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId);
        builder.Entity<ReceiptLine>().Property(l => l.LineTotal).HasPrecision(10, 2);
    }
}

using Microsoft.AspNetCore.Identity;
using Microsoft.AspNetCore.Identity.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Auth;
using Pantry.Api.Common;
using Pantry.Api.Inventory;
using Pantry.Api.Products;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;
using Pantry.Api.Tracking;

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
    public DbSet<Recipe> Recipes => Set<Recipe>();
    public DbSet<Profile> Profiles => Set<Profile>();
    public DbSet<TargetsSet> TargetsSets => Set<TargetsSet>();
    public DbSet<TrainingDay> TrainingDays => Set<TrainingDay>();
    public DbSet<DayTarget> DayTargets => Set<DayTarget>();
    public DbSet<BodyMetric> BodyMetrics => Set<BodyMetric>();
    public DbSet<FoodEntry> FoodEntries => Set<FoodEntry>();
    public DbSet<MealTemplate> MealTemplates => Set<MealTemplate>();
    public DbSet<Meal> Meals => Set<Meal>();
    public DbSet<Invite> Invites => Set<Invite>();
    public DbSet<Pantry.Api.Feedback.FeedbackNote> Feedback => Set<Pantry.Api.Feedback.FeedbackNote>();
    public DbSet<Claude.ClaudeUsage> ClaudeUsage => Set<Claude.ClaudeUsage>();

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
            e.HasIndex(a => new { a.Store, a.RawFolded }).IsUnique();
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
        builder.Entity<Profile>(e =>
        {
            e.HasKey(p => p.UserId);
            e.HasOne<AppUser>().WithMany().HasForeignKey(p => p.UserId);
        });
        builder.Entity<TrainingDay>(e =>
        {
            e.HasKey(t => new { t.UserId, t.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId);
        });
        builder.Entity<DayTarget>(e =>
        {
            e.HasKey(t => new { t.UserId, t.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId);
        });
        builder.Entity<TargetsSet>(e =>
        {
            e.ComplexProperty(t => t.TrainingDay);
            e.ComplexProperty(t => t.RestDay);
            e.HasIndex(t => new { t.UserId, t.ValidFrom }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId);
        });
        builder.Entity<BodyMetric>(e =>
        {
            e.HasIndex(b => new { b.UserId, b.LocalDate }).IsUnique();
            e.HasOne<AppUser>().WithMany().HasForeignKey(b => b.UserId);
        });
        builder.Entity<FoodEntry>(e =>
        {
            e.ComplexProperty(f => f.Macros, m =>
            {
                m.Property(x => x.Kcal).HasPrecision(8, 1);
                m.Property(x => x.ProteinG).HasPrecision(8, 1);
                m.Property(x => x.CarbsG).HasPrecision(8, 1);
                m.Property(x => x.FatG).HasPrecision(8, 1);
            });
            e.HasIndex(f => new { f.UserId, f.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(f => f.UserId);
            // Undoing "Ate it" removes the event, and the entry goes with it.
            e.HasOne<ConsumptionEvent>().WithMany().HasForeignKey(f => f.ConsumptionEventId).OnDelete(DeleteBehavior.Cascade);
            // Deleting a shared meal keeps what people already logged.
            e.HasOne<Meal>().WithMany().HasForeignKey(f => f.MealId).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<MealTemplate>(e =>
        {
            e.HasOne<AppUser>().WithMany().HasForeignKey(t => t.UserId);
            e.Property(t => t.Items).HasColumnType("jsonb").HasConversion(
                items => System.Text.Json.JsonSerializer.Serialize(items, System.Text.Json.JsonSerializerOptions.Web),
                json => System.Text.Json.JsonSerializer.Deserialize<List<TemplateItem>>(json, System.Text.Json.JsonSerializerOptions.Web)!,
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<TemplateItem>>(
                    (a, b) => a!.SequenceEqual(b!), l => l.Count, l => l.ToList()));
            // Unfavoriting is the only thing that removes a favorite of a shared meal, apart from deleting the meal.
            e.HasOne<Meal>().WithMany().HasForeignKey(t => t.MealId).OnDelete(DeleteBehavior.Cascade);
        });
        builder.Entity<Meal>(e =>
        {
            e.Property(m => m.Name).HasMaxLength(100);
            e.Property(m => m.Place).HasMaxLength(100);
            e.Property(m => m.EnglishName).HasMaxLength(100);
            e.Property(m => m.Ingredients).HasColumnType("jsonb").HasConversion(
                items => System.Text.Json.JsonSerializer.Serialize(items, System.Text.Json.JsonSerializerOptions.Web),
                json => System.Text.Json.JsonSerializer.Deserialize<List<MealIngredient>>(json, System.Text.Json.JsonSerializerOptions.Web)!,
                new Microsoft.EntityFrameworkCore.ChangeTracking.ValueComparer<List<MealIngredient>>(
                    (a, b) => a!.SequenceEqual(b!), l => l.Count, l => l.ToList()));
            e.ComplexProperty(m => m.Macros, m =>
            {
                m.Property(x => x.Kcal).HasPrecision(8, 1);
                m.Property(x => x.ProteinG).HasPrecision(8, 1);
                m.Property(x => x.CarbsG).HasPrecision(8, 1);
                m.Property(x => x.FatG).HasPrecision(8, 1);
            });
            e.HasOne<AppUser>().WithMany().HasForeignKey(m => m.CreatedBy);
            e.HasOne<AppUser>().WithMany().HasForeignKey(m => m.EditedBy).OnDelete(DeleteBehavior.SetNull);
        });
        builder.Entity<Invite>().HasKey(i => i.Email);
        builder.Entity<Pantry.Api.Feedback.FeedbackNote>(e =>
        {
            e.ToTable("Feedback");
            e.Property(f => f.Text).HasMaxLength(Pantry.Api.Feedback.FeedbackEndpoints.MaxLength);
            e.Property(f => f.Page).HasMaxLength(200);
            e.HasIndex(f => f.SentAt);
            e.HasOne<AppUser>().WithMany().HasForeignKey(f => f.UserId);
        });
        builder.Entity<Claude.ClaudeUsage>(e =>
        {
            e.ToTable("ClaudeUsage");
            e.HasKey(u => new { u.UserId, u.LocalDate });
            e.HasOne<AppUser>().WithMany().HasForeignKey(u => u.UserId);
        });
        builder.Entity<Recipe>().HasOne<AppUser>().WithMany().HasForeignKey(r => r.UserId);
        builder.Entity<ReceiptLine>().Property(l => l.LineTotal).HasPrecision(10, 2);
    }
}

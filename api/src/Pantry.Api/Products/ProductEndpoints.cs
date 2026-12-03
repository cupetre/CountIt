using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Products;

public record ProductResponse(
    Guid Id, string Name, string? LocalName, string? Brand, FoodCategory Category, Nutrition? Per100, char? NutriScore, int? Nova,
    NutritionSource Source, decimal? GramsPerPiece, decimal? ProteinPer100Kcal,
    decimal? PackAmount, Unit? PackUnit)
{
    public static ProductResponse From(Product p) =>
        new(p.Id, p.Name, p.LocalName, p.Brand, p.Category, p.Per100, p.NutriScore, p.Nova, p.Source, p.GramsPerPiece,
            ProteinPer100KcalOf(p.Per100), p.PackAmount, p.PackUnit);

    public static decimal? ProteinPer100KcalOf(Nutrition? n) =>
        n?.Kcal > 0 ? decimal.Round(n.ProteinG * 100 / n.Kcal, 1) : null;
}

public record RatingRequest(int Rating);

public static class ProductEndpoints
{
    public static void AddProducts(this WebApplicationBuilder builder)
    {
        builder.Services.Configure<OpenFoodFactsOptions>(builder.Configuration.GetSection("Off"));
        builder.Services.AddSingleton<OpenFoodFactsThrottle>();
        builder.Services.AddHttpClient<IOpenFoodFactsClient, OpenFoodFactsClient>(c =>
        {
            c.BaseAddress = new Uri("https://world.openfoodfacts.org");
            c.Timeout = TimeSpan.FromSeconds(15);
        });
        builder.Services.AddHttpClient<IUsdaClient, UsdaClient>(c =>
        {
            c.BaseAddress = new Uri("https://api.nal.usda.gov");
            c.Timeout = TimeSpan.FromSeconds(15);
        });
        builder.Services.AddScoped<CatalogueImporter>();
        builder.Services.AddScoped<IProductResolver, ProductResolver>();
    }

    /// <summary>Products this user may see: the shared ones and their own.</summary>
    public static IQueryable<Product> VisibleTo(this IQueryable<Product> products, Guid userId) =>
        products.Where(p => p.UserId == null || p.UserId == userId);

    public static void MapProducts(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/products").WithTags("Products").RequireAuthorization();

        group.MapGet("/{id:guid}", async Task<Results<Ok<ProductResponse>, NotFound>>
            (Guid id, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
            await db.Products.VisibleTo(user.Id).SingleOrDefaultAsync(p => p.Id == id, ct) is { } product
                ? TypedResults.Ok(ProductResponse.From(product))
                : TypedResults.NotFound());

        group.MapGet("/search", Search);
        group.MapGet("/barcode/{barcode}", FindByBarcode);

        group.MapPut("/{id:guid}/rating", async Task<Results<NoContent, NotFound, ValidationProblem>>
            (Guid id, RatingRequest request, CurrentUser user, PantryDbContext db, CancellationToken ct) =>
        {
            if (request.Rating is < 1 or > 5)
                return TypedResults.ValidationProblem(new Dictionary<string, string[]> { ["rating"] = ["Must be 1 to 5."] });
            if (!await db.Products.VisibleTo(user.Id).AnyAsync(p => p.Id == id, ct)) return TypedResults.NotFound();

            var rating = await db.ProductRatings.FindAsync([user.Id, id], ct)
                         ?? db.ProductRatings.Add(new ProductRating { UserId = user.Id, ProductId = id }).Entity;
            rating.Rating = request.Rating;
            await db.SaveChangesAsync(ct);
            return TypedResults.NoContent();
        });
    }

    /// <summary>Your own products first, then shorter names. Goes online only when asked to and nothing is known.</summary>
    private static async Task<Ok<List<ProductResponse>>> Search(
        string q, FoodCategory? category, bool? online, CurrentUser user, PantryDbContext db, IOpenFoodFactsClient off,
        CancellationToken ct)
    {
        if (q.Trim().Length < 2) return TypedResults.Ok(new List<ProductResponse>());

        var found = await db.Products.VisibleTo(user.Id).Matching(q)
            .OrderBy(p => p.UserId == null)
            .ThenBy(p => !db.InventoryItems.Any(i => i.UserId == user.Id && i.ProductId == p.Id))
            .ThenBy(p => p.LocalName == null) // plain foods before the many brands
            .ThenBy(p => p.Name.Length).ThenBy(p => p.Id)
            .Take(10).ToListAsync(ct);
        if (found.Count == 0 && online == true)
        {
            foreach (var hit in (await off.SearchAsync(q.Trim(), ct)).DistinctBy(h => h.Code))
                found.Add(await db.SharedProductAsync(hit, category ?? FoodCategory.Other, ct));
            await db.SaveChangesAsync(ct);
        }
        return TypedResults.Ok(found.ConvertAll(ProductResponse.From));
    }

    /// <summary>Your own product with this barcode, then the catalogue, then Open Food Facts online.</summary>
    private static async Task<Results<Ok<ProductResponse>, NotFound>> FindByBarcode(
        string barcode, CurrentUser user, PantryDbContext db, IOpenFoodFactsClient off, CancellationToken ct)
    {
        if (Barcodes.Normalize(barcode) is not { } code) return TypedResults.NotFound();

        var product = await db.Products.VisibleTo(user.Id).Where(p => p.Barcode == code)
            .OrderBy(p => p.UserId == null).ThenByDescending(p => p.Id).FirstOrDefaultAsync(ct);
        if (product is null && await off.FindByBarcodeAsync(code, ct) is { } hit)
        {
            product = await db.SharedProductAsync(hit, FoodCategory.Other, ct);
            await db.SaveChangesAsync(ct);
        }
        return product is null ? TypedResults.NotFound() : TypedResults.Ok(ProductResponse.From(product));
    }
}

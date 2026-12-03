using Microsoft.AspNetCore.Http.HttpResults;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;

namespace Pantry.Api.Products;

public record ProductResponse(
    Guid Id, string Name, string? Brand, FoodCategory Category, Nutrition Per100, char? NutriScore, int? Nova,
    NutritionSource Source, decimal? GramsPerPiece, decimal? ProteinPer100Kcal)
{
    public static ProductResponse From(Product p) =>
        new(p.Id, p.Name, p.Brand, p.Category, p.Per100, p.NutriScore, p.Nova, p.Source, p.GramsPerPiece,
            ProteinPer100KcalOf(p.Per100));

    public static decimal? ProteinPer100KcalOf(Nutrition n) =>
        n.Kcal > 0 ? decimal.Round(n.ProteinG * 100 / n.Kcal, 1) : null;
}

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
    }
}

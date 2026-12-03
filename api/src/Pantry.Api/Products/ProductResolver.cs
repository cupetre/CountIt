using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Receipts;

namespace Pantry.Api.Products;

public enum MatchSource { Alias, OpenFoodFacts, Usda, Estimate }

public record ProductMatch(Guid ProductId, MatchSource Source, bool AutoAccept);

public interface IProductResolver
{
    Task<ProductMatch> ResolveAsync(Guid userId, string store, ParsedLine line, CancellationToken ct);
}

public class ProductResolver(PantryDbContext db, IOpenFoodFactsClient off, IUsdaClient usda) : IProductResolver
{
    public const double AutoAcceptConfidence = 0.8;

    public async Task<ProductMatch> ResolveAsync(Guid userId, string store, ParsedLine line, CancellationToken ct)
    {
        var folded = TextNormalizer.Fold(line.RawText);
        var alias = await db.ProductAliases
            .SingleOrDefaultAsync(a => a.UserId == userId && a.Store == store && a.RawFolded == folded, ct);
        if (alias is not null) return new(alias.ProductId, MatchSource.Alias, true);

        var isLoose = line.Category is FoodCategory.Meat or FoodCategory.Poultry or FoodCategory.Fish
            or FoodCategory.Fruit or FoodCategory.LeafyVeg or FoodCategory.OtherVeg;
        var product = isLoose
            ? await FromUsda(line, ct) ?? await FromOpenFoodFacts(line, ct)
            : await FromOpenFoodFacts(line, ct) ?? await FromUsda(line, ct);

        if (product is null)
        {
            var estimate = await EstimateFor(userId, line, ct);
            await db.SaveChangesAsync(ct);
            return new(estimate.Id, MatchSource.Estimate, false);
        }

        product.GramsPerPiece ??= line.GramsPerPiece;
        await db.SaveChangesAsync(ct);
        return new(product.Id,
            product.Source == NutritionSource.Usda ? MatchSource.Usda : MatchSource.OpenFoodFacts,
            line.Confidence >= AutoAcceptConfidence);
    }

    private async Task<Product?> FromOpenFoodFacts(ParsedLine line, CancellationToken ct) =>
        (await off.SearchAsync(line.GuessNameLocal, ct))
        .FirstOrDefault(h => FoodNames.ShareAWord(line.GuessNameLocal, $"{h.Name} {h.Brand}")) is { } hit
            ? await db.SharedProductAsync(hit, line.Category, ct)
            : null;

    private async Task<Product?> FromUsda(ParsedLine line, CancellationToken ct)
    {
        var hit = (await usda.SearchGenericAsync(line.GuessNameEn, ct))
            .FirstOrDefault(h => FoodNames.SameFood(line.GuessNameEn, h.Name));
        if (hit is null) return null;
        return await db.SharedProductAsync(NutritionSource.Usda, hit.FdcId, () => new Product
        {
            Name = hit.Name, Category = line.Category, Per100 = hit.Per100,
            Source = NutritionSource.Usda, ExternalId = hit.FdcId,
        }, ct);
    }

    private async Task<Product> EstimateFor(Guid userId, ParsedLine line, CancellationToken ct)
    {
        // Reading the same receipt again must not pile up copies.
        var existing = await db.Products.FirstOrDefaultAsync(p =>
            p.UserId == userId && p.Source == NutritionSource.Estimate && p.Name == line.GuessNameLocal, ct);
        if (existing is not null) return existing;

        var product = new Product
        {
            UserId = userId, Name = line.GuessNameLocal, Category = line.Category, Source = NutritionSource.Estimate,
            Per100 = line.EstPer100 ?? new Nutrition(0, 0, 0, 0, null, null, null), GramsPerPiece = line.GramsPerPiece,
        };
        db.Products.Add(product);
        return product;
    }
}

public static class SharedProducts
{
    public static Task<Product> SharedProductAsync(
        this PantryDbContext db, OffProduct hit, FoodCategory category, CancellationToken ct) =>
        db.SharedProductAsync(NutritionSource.OpenFoodFacts, hit.Code, () => new Product
        {
            Name = hit.Name, Brand = hit.Brand, Barcode = hit.Code, Category = category, Per100 = hit.Per100,
            NutriScore = hit.NutriScore, Nova = hit.Nova, Source = NutritionSource.OpenFoodFacts, ExternalId = hit.Code,
        }, ct);

    /// <summary>Finds the shared product with this external id, or adds it. The caller saves.</summary>
    public static async Task<Product> SharedProductAsync(
        this PantryDbContext db, NutritionSource source, string externalId, Func<Product> create, CancellationToken ct)
    {
        var existing = await db.Products.SingleOrDefaultAsync(
            p => p.UserId == null && p.Source == source && p.ExternalId == externalId, ct);
        return existing ?? db.Products.Add(create()).Entity;
    }
}

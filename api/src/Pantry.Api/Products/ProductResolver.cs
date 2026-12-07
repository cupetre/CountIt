using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Receipts;
using Pantry.Api.Recipes;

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

        // Read without AI: there's only the shop's own abbreviation to go by.
        if (line.GuessNameEn.Length == 0) return await FromAbbreviationAsync(userId, line, ct);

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

    private async Task<ProductMatch> FromAbbreviationAsync(Guid userId, ParsedLine line, CancellationToken ct)
    {
        var plain = (await db.Products
                .Where(p => p.UserId == null && p.LocalName != null && p.Category == line.Category).ToListAsync(ct))
            .Where(p => Ingredient.Mentions(line.RawText, Ingredient.Words(p.LocalName!)))
            .MaxBy(p => p.LocalName!.Length);
        if (plain is not null) return new(plain.Id, MatchSource.Usda, line.Confidence >= AutoAcceptConfidence);

        // A catalogue hit or a new product of your own. Both are only suggestions, so they always ask.
        var product = await FromCatalogue(line, ct);
        var source = product is null ? MatchSource.Estimate : MatchSource.OpenFoodFacts;
        product ??= await EstimateFor(userId, line, ct);
        await db.SaveChangesAsync(ct);
        return new(product.Id, source, false);
    }

    private async Task<Product?> FromOpenFoodFacts(ParsedLine line, CancellationToken ct) =>
        await FromCatalogue(line, ct) ?? await FromOpenFoodFactsOnline(line, ct);

    /// <summary>Our own copy first: no waiting, and the kind of food has to fit too.</summary>
    private async Task<Product?> FromCatalogue(ParsedLine line, CancellationToken ct)
    {
        var words = string.Join(' ', FoodNames.Words(line.GuessNameLocal));
        if (words.Length == 0) return null;
        var product = (await db.Products
                .Where(p => p.UserId == null && p.Source == NutritionSource.OpenFoodFacts 
                            && (p.Category == line.Category || p.Category == FoodCategory.Other))
                .Matching(words).OrderBy(p => p.Category == FoodCategory.Other).ThenBy(p => p.Name.Length).ThenBy(p => p.Id).Take(5).ToListAsync(ct))
            .FirstOrDefault(p => p.Per100 is not null);
        // Half the catalogue has no category. The receipt knows it, and it decides how long the food keeps.
        if (product?.Category == FoodCategory.Other) product.Category = line.Category;
        return product;
    }

    private async Task<Product?> FromOpenFoodFactsOnline(ParsedLine line, CancellationToken ct) =>
        (await off.SearchAsync(line.GuessNameLocal, ct))
        .FirstOrDefault(h => FoodNames.ShareAWord(line.GuessNameLocal, $"{h.Name} {h.Brand}")) is { } hit
            ? await db.SharedProductAsync(hit, line.Category, ct)
            : null;

    private async Task<Product?> FromUsda(ParsedLine line, CancellationToken ct) =>
        await FromPlainFoods(line, ct) ?? await FromUsdaOnline(line, ct);

    /// <summary>The English guess must fit, or the plain food's Slovenian name must appear in the local name.</summary>
    private async Task<Product?> FromPlainFoods(ParsedLine line, CancellationToken ct) =>
        (await db.Products
            .Where(p => p.UserId == null && p.Source == NutritionSource.Usda && p.LocalName != null).ToListAsync(ct))
        .Where(p => SameKind(p.Category, line.Category)
                    && (FoodNames.Fits(p.Name, line.GuessNameEn) || Ingredient.Mentions(line.GuessNameLocal, Ingredient.Words(p.LocalName!))))
        .MaxBy(p => p.Name.Length);

    // Claude and our list don't always agree whether cabbage is a leafy vegetable.
    private static bool SameKind(FoodCategory a, FoodCategory b) =>
        a == b || (a is FoodCategory.LeafyVeg or FoodCategory.OtherVeg && b is FoodCategory.LeafyVeg or FoodCategory.OtherVeg);

    private async Task<Product?> FromUsdaOnline(ParsedLine line, CancellationToken ct)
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
            Per100 = line.EstPer100, GramsPerPiece = line.GramsPerPiece,
        };
        db.Products.Add(product);
        return product;
    }
}

public static class SharedProducts
{
    public static Product Create(OffProduct hit, FoodCategory fallback)
    {
        var product = new Product
        {
            Name = hit.Name, Barcode = hit.Code, Category = fallback, Source = NutritionSource.OpenFoodFacts, ExternalId = hit.Code,
        };
        product.UpdateFrom(hit);
        return product;
    }

    public static void UpdateFrom(this Product product, OffProduct hit)
    {
        (product.Name, product.Brand, product.NutriScore, product.Nova) = (hit.Name, hit.Brand, hit.NutriScore, hit.Nova);
        (product.PackAmount, product.PackUnit) = (hit.PackAmount, hit.PackUnit);
        product.Per100 = hit.Per100 ?? product.Per100;
        if (hit.Category is { } category and not FoodCategory.Other) product.Category = category;
    }

    public static Task<Product> SharedProductAsync(
        this PantryDbContext db, OffProduct hit, FoodCategory category, CancellationToken ct) =>
        db.SharedProductAsync(NutritionSource.OpenFoodFacts, hit.Code, () => Create(hit, category), ct);

    /// <summary>Finds the shared product with this external id, or adds it. The caller saves.</summary>
    public static async Task<Product> SharedProductAsync(
        this PantryDbContext db, NutritionSource source, string externalId, Func<Product> create, CancellationToken ct)
    {
        var existing = await db.Products.SingleOrDefaultAsync(
            p => p.UserId == null && p.Source == source && p.ExternalId == externalId, ct);
        return existing ?? db.Products.Add(create()).Entity;
    }

    /// <summary>Products where every word starts a word of the name or brand.</summary>
    public static IQueryable<Product> Matching(this IQueryable<Product> products, string text)
    {
        foreach (var word in TextNormalizer.Fold(text).ToLowerInvariant().Split(' ', StringSplitOptions.RemoveEmptyEntries))
            products = products.Where(p => p.SearchText.Contains(" " + word));
        return products;
    }
}

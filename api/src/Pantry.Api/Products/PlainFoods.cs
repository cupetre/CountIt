using System.Globalization;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Data;

namespace Pantry.Api.Products;

/// <summary>
/// Common foods without a brand, such as bananas and rice. Values come from USDA FoodData Central (SR Legacy,
/// public domain) and live in plain-foods.tsv, so they work without a key and without internet.
/// </summary>
public static class PlainFoods
{
    public static async Task SeedAsync(PantryDbContext db, CancellationToken ct)
    {
        var rows = Read();
        var ids = rows.ConvertAll(r => r[0]);
        var known = await db.Products
            .Where(p => p.UserId == null && p.Source == NutritionSource.Usda && ids.Contains(p.ExternalId!))
            .ToDictionaryAsync(p => p.ExternalId!, ct);

        foreach (var row in rows)
        {
            // Someone fixed it in the app. Their numbers win.
            if (known.TryGetValue(row[0], out var food) && food.EditedAt is not null) continue;
            if (food is null)
                db.Products.Add(food = new Product { Name = row[1], Source = NutritionSource.Usda, ExternalId = row[0] });
            food.Name = row[1];
            food.LocalName = row[2];
            food.Category = Enum.Parse<FoodCategory>(row[3]);
            food.GramsPerPiece ??= Number(row[4]);
            food.Per100 = new Nutrition(Number(row[5])!.Value, Number(row[6])!.Value, Number(row[7])!.Value, Number(row[8])!.Value,
                Number(row[9]), Number(row[10]), Number(row[11]));
        }
        await db.SaveChangesAsync(ct);
    }

    private static decimal? Number(string cell) => cell.Length == 0 ? null : decimal.Parse(cell, CultureInfo.InvariantCulture);

    private static List<string[]> Read()
    {
        using var stream = typeof(PlainFoods).Assembly.GetManifestResourceStream("plain-foods.tsv")!;
        using var reader = new StreamReader(stream);
        return reader.ReadToEnd().Split('\n', StringSplitOptions.RemoveEmptyEntries).Skip(1)
            .Select(line => line.TrimEnd('\r').Split('\t')).ToList();
    }
}

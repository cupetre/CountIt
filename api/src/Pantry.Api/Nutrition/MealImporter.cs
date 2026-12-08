using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Pantry.Api.Common;
using Pantry.Api.Data;
using Pantry.Api.Products;

namespace Pantry.Api.Tracking;

/// <summary>
/// Dishes from restaurants we eat at, cut down to a handful of main ingredients for one portion, guessed from the menu.
/// They are added as the owner's meals and marked as listed. Run it again after changing the file: listed dishes are updated,
/// unless someone corrected them in the app. Someone's own meal that happens to have a dish's name is never touched.
/// </summary>
public class MealImporter(PantryDbContext db, IClock clock)
{
    public const string Resource = "restaurant-meals.json";

    public record DishFile(List<MadeFood> Foods, List<DishPlace> Places);

    /// <summary>A food that isn't a plain food, such as pizza dough or fries. Values per 100 g, estimated.</summary>
    public record MadeFood(string Name, string LocalName, FoodCategory Category, decimal Kcal, decimal ProteinG, decimal CarbsG, decimal FatG);

    /// <summary>Dishes from one restaurant. Without a place they are everyday dishes, such as pad thai or burek.</summary>
    public record DishPlace(string? Place, List<Dish> Dishes);
    /// <summary>OldName: what the dish was called before, so a renamed dish is updated instead of added again.</summary>
    public record Dish(string Name, List<DishPart> Ingredients, string? En = null, string? OldName = null);
    public record DishPart(string Food, decimal G);

    public record Result(int Added, int Updated, int Unchanged);

    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new System.Text.Json.Serialization.JsonStringEnumConverter() },
    };

    public static DishFile ReadFile(string? path = null)
    {
        using var stream = path is null ? typeof(MealImporter).Assembly.GetManifestResourceStream(Resource)! : File.OpenRead(path);
        return JsonSerializer.Deserialize<DishFile>(stream, Json)!;
    }

    public async Task<Result> ImportAsync(DishFile file, CancellationToken ct)
    {
        var owner = await db.Users.Where(u => u.IsOwner).Select(u => (Guid?)u.Id).FirstOrDefaultAsync(ct)
                    ?? throw new InvalidOperationException("Sign up as the owner first. The dishes are added in their name.");
        await SaveFoodsAsync(file.Foods, ct);

        // English or Slovenian name, like a typed ingredient.
        var foods = new Dictionary<string, Product>();
        foreach (var p in await db.Products.AsNoTracking().Where(p => p.UserId == null && p.LocalName != null).ToListAsync(ct))
        {
            foods.TryAdd(p.Name.ToLowerInvariant(), p);
            foods.TryAdd(p.LocalName!.ToLowerInvariant(), p);
        }
        var places = file.Places.Select(p => p.Place).OfType<string>().ToList();
        var existing = await db.Meals.Where(m => m.Place == null || places.Contains(m.Place)).ToListAsync(ct);

        int added = 0, updated = 0, unchanged = 0;
        foreach (var place in file.Places)
        foreach (var dish in place.Dishes)
        {
            var ingredients = dish.Ingredients.ConvertAll(part =>
            {
                var food = foods.GetValueOrDefault(part.Food.ToLowerInvariant())
                           ?? throw new InvalidOperationException($"{place.Place ?? "Everyday"}, {dish.Name}: \"{part.Food}\" isn't a plain food or one of the file's foods.");
                return new MealIngredient(food.Id, food.Name, part.G, Unit.G, MacroMath.For(food.Per100, part.G, Unit.G, food.GramsPerPiece));
            });

            var meal = existing.Find(m => m.Place == place.Place && (Same(m.Name, dish.Name) || Same(m.Name, dish.OldName)));
            if (meal is null)
            {
                meal = new Meal { Name = dish.Name, Ingredients = [], Macros = MacroTotals.Zero, CreatedBy = owner, CreatedAt = clock.UtcNow, Listed = true };
                db.Meals.Add(meal);
                added++;
            }
            else
            {
                // Lists from before dishes were marked: a restaurant's dish is ours, and so is an everyday dish with exactly our
                // ingredients. Any other everyday meal of that name is someone's own.
                if (!meal.Listed && (place.Place is not null || meal.Ingredients.SequenceEqual(ingredients))) meal.Listed = true;
                if (!meal.Listed || meal.EditedBy is not null
                    || (meal.Name == dish.Name && meal.EnglishName == dish.En && meal.Ingredients.SequenceEqual(ingredients)))
                {
                    unchanged++;
                    continue;
                }
                updated++;
            }
            meal.Fill(dish.Name, dish.En, place.Place, ingredients);
        }
        await db.SaveChangesAsync(ct);
        return new(added, updated, unchanged);
    }

    private static bool Same(string a, string? b) => string.Equals(a, b, StringComparison.OrdinalIgnoreCase);

    /// <summary>Adds the file's foods to the shared food list, so the dishes can use them and anyone can log them.</summary>
    private async Task SaveFoodsAsync(List<MadeFood> foods, CancellationToken ct)
    {
        var ids = foods.ConvertAll(f => ExternalId(f.Name));
        var known = await db.Products
            .Where(p => p.UserId == null && p.Source == NutritionSource.Estimate && ids.Contains(p.ExternalId!))
            .ToDictionaryAsync(p => p.ExternalId!, ct);
        foreach (var f in foods)
        {
            if (known.TryGetValue(ExternalId(f.Name), out var food) && food.EditedAt is not null) continue;
            if (food is null)
                db.Products.Add(food = new Product { Name = f.Name, Source = NutritionSource.Estimate, ExternalId = ExternalId(f.Name) });
            food.Name = f.Name;
            food.LocalName = f.LocalName;
            food.Category = f.Category;
            food.Per100 = new Nutrition(f.Kcal, f.ProteinG, f.CarbsG, f.FatG, null, null, null);
        }
        await db.SaveChangesAsync(ct);
    }

    private static string ExternalId(string name) => "dish-food:" + name.ToLowerInvariant();
}

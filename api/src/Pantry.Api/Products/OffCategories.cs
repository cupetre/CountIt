namespace Pantry.Api.Products;

/// <summary>Turns Open Food Facts category tags into our kinds of food.</summary>
public static class OffCategories
{
    // First match wins. How it is kept (frozen, canned) decides shelf life more than what it is.
    private static readonly (string Tag, FoodCategory Category)[] Rules =
    [
        ("en:frozen-foods", FoodCategory.FrozenFood), ("en:canned-foods", FoodCategory.Canned),
        ("en:poultries", FoodCategory.Poultry), ("en:chickens", FoodCategory.Poultry), ("en:turkeys", FoodCategory.Poultry),
        ("en:fishes", FoodCategory.Fish), ("en:seafood", FoodCategory.Fish), ("en:meats", FoodCategory.Meat),
        ("en:cheeses", FoodCategory.Cheese), ("en:eggs", FoodCategory.Eggs), ("en:dairies", FoodCategory.Dairy),
        ("en:breads", FoodCategory.Bread), ("en:condiments", FoodCategory.Condiments), ("en:sauces", FoodCategory.Condiments),
        ("en:spreads", FoodCategory.Condiments), ("en:snacks", FoodCategory.Snacks), ("en:beverages", FoodCategory.Drinks),
        ("en:cereals-and-potatoes", FoodCategory.DryGoods), ("en:pastas", FoodCategory.DryGoods), ("en:rices", FoodCategory.DryGoods),
        ("en:flours", FoodCategory.DryGoods), ("en:legumes", FoodCategory.DryGoods), ("en:breakfast-cereals", FoodCategory.DryGoods),
        ("en:fresh-fruits", FoodCategory.Fruit), ("en:leaf-vegetables", FoodCategory.LeafyVeg),
        ("en:fresh-vegetables", FoodCategory.OtherVeg),
    ];

    public static FoodCategory Map(IEnumerable<string> tags)
    {
        var set = tags.ToHashSet();
        foreach (var (tag, category) in Rules)
            if (set.Contains(tag)) return category;
        return FoodCategory.Other;
    }
}

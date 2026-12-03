using Pantry.Api.Products;
using static Pantry.Api.Inventory.StorageLocation;
using static Pantry.Api.Products.FoodCategory;

namespace Pantry.Api.Inventory;

public enum StorageLocation { Fridge, Freezer, Pantry }

/// <summary>Conservative shelf-life estimates, used until a label date is known.</summary>
public static class ShelfLife
{
    // Days unopened / opened. A missing location falls back to the fridge value.
    private static readonly Dictionary<(FoodCategory, StorageLocation), (int Unopened, int Opened)> Rules = new()
    {
        [(Meat, Fridge)] = (3, 2), [(Meat, Freezer)] = (120, 120),
        [(Poultry, Fridge)] = (2, 1), [(Poultry, Freezer)] = (120, 120),
        [(Fish, Fridge)] = (2, 1), [(Fish, Freezer)] = (90, 90),
        [(Dairy, Fridge)] = (10, 4), [(Dairy, Freezer)] = (60, 60),
        [(Cheese, Fridge)] = (30, 14), [(Cheese, Freezer)] = (90, 90),
        [(Eggs, Fridge)] = (28, 28), [(Eggs, StorageLocation.Pantry)] = (14, 14),
        [(Bread, Fridge)] = (7, 5), [(Bread, Freezer)] = (90, 90), [(Bread, StorageLocation.Pantry)] = (4, 3),
        [(Fruit, Fridge)] = (10, 3), [(Fruit, Freezer)] = (240, 240), [(Fruit, StorageLocation.Pantry)] = (5, 2),
        [(LeafyVeg, Fridge)] = (5, 3), [(LeafyVeg, Freezer)] = (240, 240),
        [(OtherVeg, Fridge)] = (14, 5), [(OtherVeg, Freezer)] = (240, 240), [(OtherVeg, StorageLocation.Pantry)] = (10, 4),
        [(DryGoods, Fridge)] = (365, 180), [(DryGoods, Freezer)] = (365, 365), [(DryGoods, StorageLocation.Pantry)] = (365, 180),
        [(Canned, Fridge)] = (730, 4), [(Canned, StorageLocation.Pantry)] = (730, 4),
        [(FrozenFood, Fridge)] = (2, 1), [(FrozenFood, Freezer)] = (180, 180),
        [(Snacks, Fridge)] = (90, 30), [(Snacks, StorageLocation.Pantry)] = (90, 30),
        [(Drinks, Fridge)] = (30, 5), [(Drinks, StorageLocation.Pantry)] = (180, 5),
        [(Condiments, Fridge)] = (180, 60), [(Condiments, StorageLocation.Pantry)] = (365, 30),
        [(Leftovers, Fridge)] = (3, 3), [(Leftovers, Freezer)] = (90, 90),
        [(Other, Fridge)] = (7, 3), [(Other, Freezer)] = (90, 90), [(Other, StorageLocation.Pantry)] = (30, 7),
    };

    public static int Days(FoodCategory c, StorageLocation l, bool opened)
    {
        var rule = Rules.TryGetValue((c, l), out var r) ? r : Rules[(c, Fridge)];
        return opened ? rule.Opened : rule.Unopened;
    }

    public static StorageLocation DefaultLocation(FoodCategory c) => c switch
    {
        FrozenFood => Freezer,
        Bread or Fruit or DryGoods or Canned or Snacks or Drinks or Condiments or Other => StorageLocation.Pantry,
        _ => Fridge,
    };

    public static DateOnly ExpiresOn(DateOnly from, FoodCategory c, StorageLocation l, bool opened) =>
        from.AddDays(Days(c, l, opened));
}

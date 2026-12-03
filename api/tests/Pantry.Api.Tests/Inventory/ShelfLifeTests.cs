using Pantry.Api.Inventory;
using Pantry.Api.Products;

namespace Pantry.Api.Tests.Inventory;

public class ShelfLifeTests
{
    [Theory]
    [InlineData(FoodCategory.Poultry, StorageLocation.Fridge, false, 2)]
    [InlineData(FoodCategory.Poultry, StorageLocation.Freezer, false, 120)]
    [InlineData(FoodCategory.Dairy, StorageLocation.Fridge, true, 4)]
    [InlineData(FoodCategory.Meat, StorageLocation.Pantry, false, 3)] // falls back to fridge
    [InlineData(FoodCategory.Canned, StorageLocation.Pantry, true, 4)]
    [InlineData(FoodCategory.Bread, StorageLocation.Pantry, false, 4)]
    public void Days_follow_table(FoodCategory c, StorageLocation l, bool opened, int days) =>
        Assert.Equal(days, ShelfLife.Days(c, l, opened));

    [Fact]
    public void Every_category_has_a_rule_for_every_location()
    {
        foreach (var c in Enum.GetValues<FoodCategory>())
        foreach (var l in Enum.GetValues<StorageLocation>())
            Assert.True(ShelfLife.Days(c, l, opened: true) <= ShelfLife.Days(c, l, opened: false));
    }

    [Fact]
    public void ExpiresOn_adds_days() =>
        Assert.Equal(new DateOnly(2026, 12, 4),
            ShelfLife.ExpiresOn(new(2026, 12, 2), FoodCategory.Poultry, StorageLocation.Fridge, false));
}

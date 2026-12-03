using Pantry.Api.Products;

namespace Pantry.Api.Tests.Products;

public class FoodNamesTests
{
    [Theory]
    [InlineData("chicken breast raw", "Chicken, breast, boneless, skinless, raw", true)]
    [InlineData("eggs raw", "Egg, whole, raw, fresh", true)]
    [InlineData("berries mixed", "Berry mix", true)]
    [InlineData("skyr plain", "Croutons, plain", false)]
    [InlineData("milk whole", "Cheese, mozzarella, whole milk", false)]
    [InlineData("milk whole", "Milk, whole, 3.25% milkfat", true)]
    [InlineData("salmon raw", "Fish, salmon, Atlantic, raw", true)]
    [InlineData("rice white", "Rich white sauce", false)]
    public void Main_word_must_appear(string guess, string found, bool same) =>
        Assert.Equal(same, FoodNames.SameFood(guess, found));
}

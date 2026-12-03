using Pantry.Api.Products;

namespace Pantry.Api.Tests.Products;

public class FoodNamesTests
{
    [Theory]
    [InlineData("chicken breast raw", "Chicken, breast, boneless, skinless, raw", true)]
    [InlineData("eggs raw", "Egg, whole, raw, fresh", true)]
    [InlineData("berries mixed", "Berry mix", true)]
    [InlineData("skyr plain", "Croutons, plain", false)]
    [InlineData("rice white", "Rich white sauce", false)]
    public void Main_word_must_appear(string guess, string found, bool same) =>
        Assert.Equal(same, FoodNames.SameFood(guess, found));
}

using Pantry.Api.Common;
using Pantry.Api.Recipes;

namespace Pantry.Api.Tests.Recipes;

public class IngredientTests
{
    [Theory]
    [InlineData("500 g moke", 500, Unit.G, "moke")]
    [InlineData("10 dag moke", 100, Unit.G, "moke")]
    [InlineData("1 l mleka", 1000, Unit.Ml, "mleka")]
    [InlineData("2 dl mleka", 200, Unit.Ml, "mleka")]
    [InlineData("1 žlica olivnega olja", 15, Unit.Ml, "olivnega olja")]
    [InlineData("0.5 žličke mletega cimeta", 2.5, Unit.Ml, "mletega cimeta")]
    [InlineData("4 jajca", 4, Unit.Pcs, "jajca")]
    [InlineData("300g penne", 300, Unit.G, "penne")]
    [InlineData("- 600g Chicken Breast (raw weight)", 600, Unit.G, "Chicken Breast")]
    [InlineData("1 1/2 cups milk", 360, Unit.Ml, "milk")]
    [InlineData("¼ tsp chilli flakes", 1.2, Unit.Ml, "chilli flakes")]
    [InlineData("1,5 kg krompirja", 1500, Unit.G, "krompirja")]
    [InlineData("2 x 400g cans chopped tomatoes", 800, Unit.G, "chopped tomatoes")]
    [InlineData("2-3 carrots", 2, Unit.Pcs, "carrots")]
    public void Reads_amount_and_name(string line, double quantity, Unit unit, string name) =>
        Assert.Equal(((decimal?)(decimal)quantity, (Unit?)unit, name), Split(line));

    [Theory]
    [InlineData("0 olje za peko palačink", "olje")]
    [InlineData("Salt to taste", "Salt")]
    [InlineData("1 ščepec soli", "soli")]
    public void Some_ingredients_have_no_real_amount(string line, string name) =>
        Assert.Equal((null, null, name), Split(line));

    private static (decimal?, Unit?, string) Split(string line)
    {
        var i = Ingredient.Parse(line);
        return (i.Quantity, i.Unit, i.Name);
    }

    [Theory]
    [InlineData("Jajca", "2 veliki jajci", true)]
    [InlineData("Moka", "500 g moke", true)]
    [InlineData("Grški jogurt", "250 g grškega jogurta", true)]
    [InlineData("Olivno olje", "1 žlica olivnega olja", true)]
    [InlineData("Jabolko", "2 srednje veliki jabolki", true)]
    [InlineData("Chicken breast", "4 skinless chicken breasts, sliced into strips", true)]
    [InlineData("Onion", "1 onion finely chopped", true)]
    [InlineData("Pasta", "300g penne", true)]
    [InlineData("Garlic", "2 garlic cloves crushed", true)]
    [InlineData("Česen", "2 stroka česna", true)]
    [InlineData("Mozzarella cheese", "50g grated mozzarella", true)]
    [InlineData("Parmesan cheese", "35g Parmesan Cheese", true)]
    [InlineData("Cream", "100 g cream cheese", false)]
    [InlineData("Cream cheese", "100 g cream cheese", true)]
    [InlineData("Sugar", "1 tsp caster sugar", true)]
    [InlineData("Pear", "100 g peas", false)]
    [InlineData("Rice", "1 tbsp rice vinegar", false)]
    [InlineData("Butter", "1 butter lettuce", false)]
    [InlineData("Milk", "400 ml coconut milk", false)]
    [InlineData("Red pepper", "1 tsp pepper", false)]
    public void Recognises_a_food_in_both_languages(string food, string line, bool same) =>
        Assert.Equal(same, Ingredient.Parse(line).Is(food));
}

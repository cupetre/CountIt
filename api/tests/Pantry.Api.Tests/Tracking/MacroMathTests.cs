using Pantry.Api.Common;
using Pantry.Api.Products;
using Pantry.Api.Tracking;

namespace Pantry.Api.Tests.Tracking;

public class MacroMathTests
{
    private static readonly Nutrition Per100 = new(100, 20, 1, 2, null, null, null);

    [Fact]
    public void MacroMath_200g_of_chicken_100kcal_per100_is_200kcal() =>
        Assert.Equal(new MacroTotals(200, 40, 2, 4), MacroMath.For(Per100, 200, Unit.G, null));

    [Fact]
    public void MacroMath_pieces_use_their_weight() =>
        Assert.Equal(110, MacroMath.For(Per100, 2, Unit.Pcs, 55).Kcal);

    [Fact]
    public void MacroMath_pcs_without_weight_is_unknown() =>
        Assert.Equal(MacroTotals.Unknown, MacroMath.For(Per100, 2, Unit.Pcs, null));

    [Fact]
    public void MacroMath_without_nutrition_is_unknown() =>
        Assert.Equal(MacroTotals.Unknown, MacroMath.For(null, 200, Unit.G, null));

    [Fact]
    public void Adding_something_unknown_marks_the_sum_incomplete()
    {
        Assert.True((new MacroTotals(1, 1, 1, 1) + MacroTotals.Unknown).Incomplete);
        Assert.NotEqual(MacroTotals.Zero, MacroTotals.Unknown);
    }
}
